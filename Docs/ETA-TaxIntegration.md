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

## Flow
1. A sales invoice or credit note is posted → CoC `SalesInvoiceJournalPostETIS_Extension.endPost` calls
   `ETISTaxDocumentEnqueue::enqueue` inside the posting transaction → one **Pending** row in `ETISTaxDocumentLog`.
   - Document type = customer group mapping (`ETISTaxCustGroupMapping`); unmapped groups → **E-invoice**; `None` → not sent.
   - Queued only when that type is enabled in **Tax integration parameters**. Credit notes (negative amount) are flagged *Return*.
2. Batch **Send tax documents** (`ETISTaxDocumentSendController`, recommended every 5–15 min) picks Pending/Failed rows
   that are due and have attempts left, builds the JSON (`ETISTaxIPayloadBuilder`: `ETISTaxReceiptBuilder` /
   `ETISTaxInvoiceBuilder`), posts it (`ETISTaxHttpClient`: none / API key header / OAuth client credentials with
   cached token) and reads the answer (`ETISTaxResponseParser`: ETA-style accepted/rejectedDocuments or flat uuid/status/message).
3. Status: Pending → Submitted / Valid / Invalid / Rejected / Failed (retried with doubling delay) / Cancelled.
   Every attempt is also in the API request log (operation *Tax document submission*).
4. **Tax document log** inquiry: Resend (not for Submitted/Valid), Mark cancelled (D365 only), View request/response.
   Also opened from *Customer invoice journal > Invoice > Tax integration > Tax document log* (filtered to the invoice).
5. **Clean up tax document log**: by default only empties the JSON of rows older than 90 days (errors 180), keeping UUIDs.

## Setup
- Parameters: enable flags, environment, base URL + receipt/invoice paths, auth, issuer RIN, branch, activity code,
  POS serial / OS version, documentType codes (default I / C / I / C), customer type codes (P / B / F), retries.
- Mappings: customer groups (erc seeded: CUST-B2C → E-receipt), units → ETA unit codes, sales tax codes → ETA taxType/subType (e.g. SVAT-14% → T1 / V009).
- Released product > Sales > *Egyptian Tax Authority*: ETA item type (EGS/GS1) and ETA item code.
- Security: duty *Maintain tax integration* in role *ETISIntegrationAdmin*.

## Open points (TODO markers in code)
Provider URL, auth and response format; net vs gross amounts and discount
semantics; buyer national ID; multiple tax types per line; status polling (Valid/Invalid) and real cancellation at ETA.
