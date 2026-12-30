# ETA tax integration (e-receipt / e-invoice) – framework

Model `ETIS_Customizations`, menu **Etisal integrations > Tax integration**. Documents are sent to the
**tax provider's API** in the provider's JSON format (sample: `formatted receipt.json`); the provider signs
them and forwards them to the Egyptian Tax Authority.

## Payload per document type
- **E-receipt** (`ETISTaxReceiptBuilder`, posted to *Base URL + E-receipt path*): full sample, including
  `posSerialNumber`, `customer.nationalId` and `customer.phoneNumber`.
- **E-invoice / credit note** (`ETISTaxInvoiceBuilder`, posted to *Base URL + E-invoice path*): same array and field
  order, but **without** `posSerialNumber`, `customer.nationalId` and `customer.phoneNumber` (left out, not sent empty),
  per the provider's e-invoice request sample. The exact key lists of both are checked by `ETISTaxIntegrationTest`.

## Provider codes (from the provider, configurable in the parameters' *Document codes* tab)
| Field | Code | Used for |
|---|---|---|
| `documentType` | **I** | invoice / e-receipt (sale) |
| `documentType` | **C** | credit note / return receipt (invoice amount < 0) |
| `customer.type` | **B** | business: e-invoice documents |
| `customer.type` | **P** | person: e-receipt documents |
| `customer.type` | **F** | foreign: any document whose customer address country is not Egypt (ISO ≠ EG) |

Customer address = invoice postal address, else delivery address, else the customer's primary address
(an address without a country counts as Egyptian).

**Validation before sending:** when `customer.type` is B and the customer has no VAT number (`taxNumberId`), the
document is **not sent**: the row becomes *Rejected* (HTTP status 0, no request built) with the error
"Customer …: the customer tax registration number is required for business customers". Enter the VAT number
on the customer, then use **Resend**. (On dev, no CUST-B2B customer in erc has a VAT number yet.)


## Which invoices D365 sends (decided at posting, 29 Dec 2026)
Evaluated in `ETISTaxSendRule` when the invoice is posted and its document type is enabled. An invoice D365 does not
send gets a log row with status **Skipped** and the reason; the batch never picks Skipped rows.
1. **Credit note** whose original invoice is found (return line → `InventTransIdReturn`): sent when D365 queued the
   original (any status except Skipped / Cancelled), whatever the warehouse and dates. Original Skipped or not queued
   by D365 → Skipped "Original invoice … was not sent by D365". No original found → rules 2–4 on its own lines.
2. **Send invoices from date** (parameters, General): invoice date before it → Skipped. Empty = no limit.
3. **Warehouse of the invoice** = warehouses of the invoice lines that have one (lines without, e.g. charges, are
   ignored); no line has one → warehouse of the sales order; none at all → Skipped.
4. **Tax warehouses** (Etisal integrations > Tax integration > Setup, table `ETISTaxWarehouse`: warehouse, Active,
   Send from date, description). Empty list (no active row) → nothing is sent. All warehouses listed and active →
   sent, if the invoice date is not before the latest *Send from date* of those warehouses. Mixed listed / unlisted,
   or unlisted / inactive → Skipped (other warehouses send through Zazome or Remedy).

**Send anyway** (Tax document log, Skipped rows only, with a confirmation) sets the row to Pending and marks it
*Sent anyway*; the warehouse/date rules are not checked again, the checks before sending still are.
Invoices posted before the integration was switched on are never queued (no row at all).

## Checks before sending (row → Rejected, HTTP status 0, nothing sent; fix the data, then Resend)
- Business customer (B) without VAT number.
- **Item without ETA item code** on the item and on its item group: "Item … has no ETA item code (set it on the item or
  its item group)", all such items listed. There is no fallback to the Etisal item number any more.
  Invoice lines without an item (procurement category / charge lines) are not checked and are sent with an empty
  `internalCode`, as before.

## WhatsApp invoice message (sales_invoice_receipt)
Waits (status *Waiting for tax*) until the tax document is Submitted/Valid with a UUID; the PDF then shows the UUID
and the provider's QR. Tax document **Skipped** → the message is sent without the tax authority part (no UUID/QR).
Rejected / Failed / Pending keep it waiting. No tax row at all (tax sending switched off, document type None, or
posted before switch-on) → still waits, as before.

## Flow
1. A sales invoice or credit note is posted → CoC `SalesInvoiceJournalPostETIS_Extension.endPost` calls
   `ETISTaxDocumentEnqueue::enqueue` inside the posting transaction → one **Pending** row in `ETISTaxDocumentLog`.
   - Document type = customer group mapping (`ETISTaxCustGroupMapping`); unmapped groups → **E-invoice**; `None` → not sent.
   - Queued only when that type is enabled in **Tax integration parameters**. Credit notes (negative amount) are flagged *Return*.
2. Batch **Send tax documents** (`ETISTaxDocumentSendController`, recommended every 5–15 min) picks Pending/Failed rows
   that are due and have attempts left, builds the JSON (`ETISTaxIPayloadBuilder`: `ETISTaxReceiptBuilder` /
   `ETISTaxInvoiceBuilder`), posts it (`ETISTaxHttpClient`: none / API key header / OAuth client credentials / **username and password
   (token login)**, see below) and reads the answer (`ETISTaxResponseParser`: ETA-style accepted/rejectedDocuments, flat
   uuid/status/message, or the same names at any depth; `success: false` or a non-empty rejected list = Rejected).
   HTTP 2xx = Submitted, 4xx = Rejected, 0 / 401 / 403 / 408 / 429 / 5xx = Failed (retried). The raw answer is always kept.
3. Status: Pending → Submitted / Valid / Invalid / Rejected / Failed (retried with doubling delay) / Cancelled; Skipped is set at posting.
   Every attempt is also in the API request log (operation *Tax document submission*).
4. **Tax document log** inquiry: Resend (not for Submitted/Valid/Skipped), Send anyway (Skipped), Mark cancelled (D365 only), View request/response.
   Also opened from *Customer invoice journal > Invoice > Tax integration > Tax document log* (filtered to the invoice).
5. **Clean up tax document log**: by default only empties the JSON of rows older than 90 days (errors 180), keeping UUIDs.

## Login of the tax provider (token login, 30 Dec 2026)
The middleware has one login and two document URLs: `POST {base}/v1.1/api/Identity/login` with `{"username","password"}`
answers `{"token","expiration"}` (an ISO time with offset); then `POST {base}/v1.1/api/Invoice` (e-invoices and their credit notes)
and `POST {base}/v1.1/api/Receipt` (e-receipts and their returns) with `Authorization: Bearer <token>`.
- Parameters > Authentication: *Authentication* = Username and password (token login) (the default), *Login path*, *User name*,
  *Password* (stored encrypted with `editEncryptedField`, never shown). *Test connection* logs in and shows until when the token is used.
- Token cache: `ETISTaxAccessToken` (per company, key = hash of login URL + user, token encrypted, valid-until) plus
  `SysGlobalObjectCache` scope `ETISTaxLoginToken`, so all batch threads and servers share one login. A token is used until
  5 minutes before its expiration; without a readable expiration 11 hours. Saving the parameters clears the cache.
- HTTP 401 on a document: one new login and one retry. A failed login makes the document **Failed** (retried later) with
  "Tax provider login failed: <HTTP status: provider message>". The login body is not written to the API request log; the password
  is in no log or message.
- Tests (`ETISTaxIntegrationTest`, local mock on port 8769): paths and token reuse, expiry, 401, login failure + no password in logs,
  Test connection, expiration offset and generic answers.

## Setup
- Parameters: enable flags, environment, base URL + receipt/invoice paths, auth, issuer RIN, branch, activity code,
  POS serial / OS version, documentType codes (default I / C / I / C), customer type codes (P / B / F), retries.
- Mappings: customer groups (erc seeded: CUST-B2C → E-receipt), units → ETA unit codes, sales tax codes → ETA taxType/subType (e.g. SVAT-14% → T1 / V009).
- Released product > Sales > *Egyptian Tax Authority*: ETA item type (EGS/GS1) and ETA item code; or the ETA code on the item group (Inventory management > Setup > Inventory > Item groups). Required for every item.
- Send invoices from date (parameters, General) and Tax warehouses (Setup) with their send-from dates.
- Security: duty *Maintain tax integration* in role *ETISIntegrationAdmin*.

## Open points (TODO markers in code)
Production URL and the real answer format of the provider (generic parsing until then); net vs gross amounts and discount
semantics; buyer national ID; multiple tax types per line; status polling (Valid/Invalid) and real cancellation at ETA.
