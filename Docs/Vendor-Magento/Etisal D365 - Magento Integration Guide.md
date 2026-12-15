# Etisal Dynamics 365 ↔ Magento: Integration Guide

For the Magento development team. Version 1.1, 15 December 2026. Environment: **UAT**.

This pack contains:

| File | Purpose |
|---|---|
| `Etisal D365 - Magento Integration Guide.md` | This guide |
| `Etisal D365 UAT - Magento Integration.postman_collection.json` | All requests: token, customers, sales orders, courier results, and a sample of the "order picked" call Magento must accept |
| `Etisal D365 UAT - Magento Integration.postman_environment.json` | Environment with placeholders (no secrets) |

---

## 1. Overview

```
Magento                                   Dynamics 365 (company erc)
  │  1. Find or create customer  ───────────►  returns CustomerAccount
  │  2. Create sales order       ───────────►  returns SalesId
  │                                            ... warehouse picks and packs,
  │                                            packing slip is posted ...
  │  3. "Order picked" notification ◄────────  D365 calls Magento's endpoint
  ▼
  hand shipment to courier
  │
  │  4. Courier result (delivered /  ────────►  delivered: invoices the packing slip
  │     not delivered)                         not delivered: cancels packing slip
  │                                            and order, stock comes back
```

| # | Direction | What | Built by |
|---|---|---|---|
| 1 | Magento → D365 | Customer find-or-create API | Etisal (ready) |
| 2 | Magento → D365 | Sales order create API | Etisal (ready) |
| 3 | D365 → Magento | "Order picked" notification | **Magento builds the endpoint**; D365 calls it |
| 4 | Magento → D365 | Shipment status API (courier result) | Etisal (ready) |

### Deployment status in UAT (as of 15 December 2026)

| Feature | In UAT |
|---|---|
| Customer find-or-create (basic) | **Yes**, available now |
| Customer duplicate guard (`MagentoCustomerId`, `RequestId`) | Not yet: next UAT deployment |
| Sales order create API | Not yet: next UAT deployment |
| Sales order duplicate guard, `MagentoOrderNumber`, courier, shipping address | Not yet: next UAT deployment |
| API request log | Not yet: next UAT deployment |
| "Order picked" notification | Not yet: next UAT deployment, and needs Magento's URL and credentials |
| Shipment status API (courier result) | Not yet: next UAT deployment |

The contracts below are final for the first release and are what the next UAT deployment will contain, so the Magento team can start building now. Etisal will confirm when UAT is updated. Until then the sales order requests in Postman return HTTP 404 or 500 in UAT.

---

## 2. Environment and authentication

| Item | Value |
|---|---|
| D365 URL (UAT) | `https://etisalerc-uat.sandbox.operations.eu.dynamics.com` |
| Token endpoint | `POST https://login.microsoftonline.com/{tenant_id}/oauth2/v2.0/token` |
| Scope | `https://etisalerc-uat.sandbox.operations.eu.dynamics.com/.default` |
| Company | `erc` |
| Tenant ID, Client ID, Client secret | Sent by Etisal over a secure channel. Never put them in source code, tickets or email. |

Production URL and credentials will be provided before go-live; only the URL, scope and credentials change.

D365 uses Microsoft Entra ID (Azure AD), OAuth 2.0 client credentials. All D365 APIs use the same token.

**Get a token**

```
POST https://login.microsoftonline.com/{tenant_id}/oauth2/v2.0/token
Content-Type: application/x-www-form-urlencoded

grant_type=client_credentials
&client_id={client_id}
&client_secret={client_secret}
&scope=https://etisalerc-uat.sandbox.operations.eu.dynamics.com/.default
```

Response: `{ "token_type": "Bearer", "expires_in": 3599, "access_token": "eyJ0eXAiOi..." }`

**Call the API** with `Authorization: Bearer {access_token}` and `Content-Type: application/json`.

- Tokens last about 60 minutes. Cache and reuse the token; do not request one per call.
- The scope is the D365 URL **without** a trailing slash, followed by `/.default`.
- HTTP 401 with a fresh token usually means a wrong scope or that the app is not yet authorised in D365: contact Etisal.

---

## 3. General rules (all D365 APIs)

- Methods are `POST` with a JSON body. The fields are wrapped in one object: `_request` for customers, `_contract` for sales orders and shipment status. This wrapper is required by D365.
- Field names are **case-sensitive**. Send only documented fields; unknown fields can make D365 reject the request.
- **Business result = HTTP 200.** Always read `Success` and `Status`, not only the HTTP code. `Success = false` means nothing was saved; the reason is in `Message`.
- `Status` values:

| Status | Success | Meaning | Magento action |
|---|---|---|---|
| `Found` | true | Customer already existed | Success |
| `Created` | true | Customer or order created | Success |
| `Invoiced` / `Cancelled` | true | Courier result processed (API 4) | Success |
| `Existing` | true | Repeat of a request already processed (`IsDuplicate = true`); the original result is returned | **Treat as success**, store the returned ID |
| `Error` | false | Business error, nothing saved | Do not retry unchanged; log and alert |

- Technical errors:

| HTTP | Meaning | Action |
|---|---|---|
| 400 / 500 with a deserialisation message | Malformed JSON, missing wrapper, unknown field | Fix the request |
| 401 | Missing, expired or wrong-scope token | Get a new token, retry once |
| 403 | App not authorised for the service | Contact Etisal |
| 404 | Wrong URL, or the service is not deployed yet | Check the URL |
| 429 | Throttled | Wait for `Retry-After`, then retry |
| 500 / 502 / 503 / 504, timeout | D365 temporarily unavailable | Retry with backoff (5 s, 30 s, 2 min, …) |

- Recommended timeout: 60 seconds for customers, 120 seconds for sales orders and shipment status.
- **Retries are safe** when you send the idempotency keys (`MagentoCustomerId` for customers, `MagentoOrderNumber` for orders, `MagentoOrderNumber` + `PackingSlipId` for courier results): a repeat returns the original result instead of processing it twice.
- Optional `CorrelationId` (all APIs): any string, for example the Magento checkout or quote ID. It is stored in D365's API request log so both teams can trace one checkout across calls.
- Every call is logged in D365 (request, response, status, timings). When reporting a problem, send the time (UTC), the `MagentoOrderNumber` / phone and the full response body.

---

## 4. API 1: Customer find-or-create

```
POST {D365 URL}/api/services/ETISCustomerServices/ETISCustomerService/findOrCreateCustomer
```

D365 normalises the phone number and searches company `erc` for a customer with that phone.

- **Found**: returns the existing customer (`Status = Found`). Existing data is not changed.
- **Not found**: creates a customer (group `CUST-B2C`, currency `EGP`) and returns it (`Status = Created`).

Store the returned `CustomerAccount` on the Magento customer and send it on every order.

### Request

```json
{
  "_request": {
    "Company": "erc",
    "MagentoCustomerId": "M-552301",
    "Phone": "01097376323",
    "Name": "Ahmed Hassan",
    "Email": "ahmed.hassan@example.com",
    "Street": "10 Tahrir Street",
    "City": "Cairo",
    "CountryRegionId": "EGY"
  }
}
```

| Field | Required | Description |
|---|---|---|
| Phone | **Yes** | Customer phone, used to find the customer. See formats below. |
| Name | **Yes** | Full name. Used only when a customer is created. |
| Company | No | Send `erc`. |
| MagentoCustomerId | No, recommended | Magento customer ID. A repeat returns the customer already returned for this ID (`Status = Existing`, `IsDuplicate = true`). *Next UAT deployment.* |
| RequestId | No | Your own unique request key. A repeat returns the same result. *Next UAT deployment.* |
| CorrelationId | No | Trace reference, stored in the log only. *Next UAT deployment.* |
| Email | No | Primary email (new customers only). |
| Street, City, State, ZipCode | No | Primary address (new customers only). |
| CountryRegionId | No | Default `EGY`. |
| SearchName | No | Short search name. |
| IsMobilePhone | No | `true`/`false`. Egyptian mobiles are detected automatically. |
| CustomerGroup, Currency | No | Defaults `CUST-B2C` and `EGP`. Do not send unless Etisal asks. |

When the customer already exists, only `Phone` is used; other fields are ignored.

Until the next UAT deployment, leave `MagentoCustomerId`, `RequestId` and `CorrelationId` out when calling UAT, because the current UAT version does not know these fields yet.

**Phone formats.** The number is reduced to the Egyptian national number before matching (spaces, dashes, brackets, `+20`, `0020` and leading zeros are removed). `01097376323`, `+201097376323`, `+20 109 737 6323`, `00201097376323` and `1097376323` are all the same customer. New customers are stored as `01097376323`. Recommended: send `+201097376323` or `01097376323`.

### Response

```json
{
  "Success": true,
  "Status": "Created",
  "IsNewCustomer": true,
  "IsDuplicate": false,
  "Message": "Customer created.",
  "RequestId": "6f1c2c0e-...",
  "Company": "erc",
  "CustomerAccount": "B2C-86136",
  "PartyNumber": "000060801",
  "PartyType": "Organization",
  "Name": "Ahmed Hassan",
  "CustomerGroup": "CUST-B2C",
  "Currency": "EGP",
  "Phone": "01097376323",
  "Email": "ahmed.hassan@example.com",
  "Address": "10 Tahrir Street\nCairo \nEGY",
  "Blocked": "No",
  "CreditLimit": 0.0,
  "MatchCount": 0,
  "MatchedAccounts": []
}
```

| Field | Description |
|---|---|
| Success, Status, Message | See section 3. Status is `Found`, `Created`, `Existing` or `Error`. |
| IsNewCustomer | `true` when this call created the customer. |
| IsDuplicate | `true` when the request repeated a `MagentoCustomerId`/`RequestId` already processed. |
| RequestId | Your key, or one generated by D365. |
| **CustomerAccount** | **D365 customer account. Store it in Magento.** Empty on error. |
| PartyNumber, PartyType | D365 global address book reference. |
| Name, Email, Phone, Address | As stored in D365 (phone in `01xxxxxxxxx` format). |
| Blocked | `No` or the block reason (`All`, `Invoice`, …). Magento may stop orders for blocked customers. |
| CreditLimit | Credit limit. |
| MatchCount, MatchedAccounts | Customers sharing this phone. If several, the lowest account is returned. |

Error example: `{ "Success": false, "Status": "Error", "Message": "Phone is required.", "CustomerAccount": "" }`

Do not send two calls **at the same time** for the same new phone (for example a double-click at checkout); send `MagentoCustomerId` and call one after another.

---

## 5. API 2: Sales order create

> *Next UAT deployment.* Not callable in UAT yet.

```
POST {D365 URL}/api/services/ETISSalesOrderServices/ETISSalesOrderService/createSalesOrder
```

Creates one sales order in company `erc` with its lines and, optionally, records the customer's payment. The whole request is one transaction: if anything fails, nothing is saved.

### Request

```json
{
  "_contract": {
    "Company": "erc",
    "CustomerAccount": "B2C-86136",
    "MagentoOrderNumber": "100001234",
    "CorrelationId": "quote-778812",
    "StoreCode": "E-Comm",
    "DeliveryDate": "2026-12-15",
    "CustomerReference": "100001234",
    "CourierCode": "ARAMEX",
    "ShippingAddress": {
      "RecipientName": "Ahmed Ali",
      "RecipientPhone": "01011112222",
      "Street": "15 Abbas El Akkad St",
      "BuildingNumber": "15",
      "District": "Nasr City",
      "City": "Cairo",
      "CountryRegionId": "EGY",
      "Description": "Home"
    },
    "Lines": [
      { "ItemId": "5301AMUX", "Quantity": 2, "SalesPrice": 150 },
      { "ItemId": "5301AQDK", "Quantity": 1, "SalesPrice": 250, "LineDiscount": 10 }
    ],
    "Payment": {
      "PaymentMethod": "CASH",
      "Amount": 540,
      "PaymentReference": "PAY-889911"
    }
  }
}
```

#### Order header

| Field | Required | Description |
|---|---|---|
| CustomerAccount | **Yes** | From API 1. |
| MagentoOrderNumber | **Yes for Magento** (technically optional) | Magento order increment ID. Saved on the D365 order and used as the **duplicate guard** (see below) and to match the "order picked" notification. |
| Lines | **Yes** | At least one line. |
| StoreCode | Recommended | Store code agreed with Etisal (UAT: `E-Comm`). Gives the warehouse, location and financial dimensions. |
| Company | No | Default `erc`. |
| CurrencyCode | No | Default `EGP`. |
| DeliveryDate | No | `yyyy-MM-dd`. Requested delivery date. |
| CustomerReference | No | Free text shown on the order (for example the Magento order number). |
| PurchaseOrder | No | Free text. |
| CourierCode | No | Courier chosen in Magento. Must exist and be active in D365's courier setup, otherwise the call fails with `Status = Error`. The code list will be agreed with Etisal (UAT demo codes: `ARAMEX`, `BOSTA`). |
| ShippingAddress | No | Delivery address for this order. Not sent: the customer's default address is used. |
| PostingOption | No | `Open` (default). Leave it as `Open` unless Etisal asks for `Invoice` (invoices immediately and cannot be undone). |
| RequestId | No | Alternative idempotency key (see below). Generated when not sent. |
| CorrelationId | No | Trace reference, stored in the log only. |
| Site, Warehouse, SalesPoolId | No | Do not send; they come from `StoreCode`. |

#### ShippingAddress

| Field | Required | Description |
|---|---|---|
| Street | **Yes** (if ShippingAddress sent) | Street and house details. |
| City | **Yes** (if ShippingAddress sent) | City. |
| RecipientName | No | Name the courier delivers to (order delivery name). |
| RecipientPhone | No | Recipient phone, saved with the address. |
| BuildingNumber | No | Building number. |
| District | No | District / area. |
| State | No | Governorate code; must exist in D365 for the country. Leave empty if unsure. |
| ZipCode | No | Postal code. |
| CountryRegionId | No | Default `EGY`. |
| Description | No | Address label, for example `Home`, `Work`. |

The address is saved on the D365 customer (reused if the same address was sent before) and set as the order's delivery address. It does not change the customer's default address.

#### Lines

| Field | Required | Description |
|---|---|---|
| ItemId | **Yes** | D365 item number (SKU mapping agreed with Etisal). |
| Quantity | **Yes** | Quantity in the item's sales unit. |
| SalesPrice | **Yes** | Unit price **including VAT** (14%), in EGP. |
| LineDiscount | No | Discount **per unit**, including VAT. |
| SerialNumbers | No | Do not send: D365 assigns serial numbers in the warehouse and returns them in the "order picked" notification. |

#### Payment (optional)

Send when the customer has already paid in Magento (card, wallet, …). D365 records a customer payment against the order.

| Field | Required | Description |
|---|---|---|
| PaymentMethod | **Yes** (if Payment sent) | Magento payment method code, exactly as Magento names it (for example `checkmo`, `cashondelivery`, `paymob_card`). Etisal maps each code to a D365 journal and bank account. **Send Etisal the list of codes** you will use. UAT demo code: `CASH`. An unmapped code fails the order. |
| Amount | **Yes** (if Payment sent) | Amount paid, EGP. |
| PaymentReference | No | Gateway transaction ID. |
| PaymentDate | No | `yyyy-MM-dd`, default today. |
| CurrencyCode | No | Default `EGP`. |
| JournalName, OffsetBankAccount, Post | No | Do not send; controlled by the D365 mapping. |

For cash on delivery, either leave `Payment` out or agree a COD code with Etisal.

#### Duplicate orders (idempotency)

- If an order with the same `MagentoOrderNumber` already exists in the company, D365 does **not** create a new one. It returns the existing order with `Success = true`, `Status = Existing`, `IsDuplicate = true` and its `SalesId`. **Magento must treat this as success.**
- The same applies to a repeated `RequestId`.
- If a second call arrives while the first one with the same number is still running (within 2 minutes), it gets `Status = Error` asking to retry. Retry after a short wait; the retry returns `Existing`.
- Without `MagentoOrderNumber` or `RequestId` there is no duplicate guard. Always send `MagentoOrderNumber`.

This makes it safe to retry after a timeout or a 5xx.

### Response

```json
{
  "Success": true,
  "Status": "Created",
  "IsDuplicate": false,
  "Message": "Sales order created.",
  "RequestId": "2b9e4a8c-...",
  "MagentoOrderNumber": "100001234",
  "SalesId": "SO-000070",
  "Company": "erc",
  "CustomerAccount": "B2C-86136",
  "CustomerName": "Ahmed Hassan",
  "CurrencyCode": "EGP",
  "SalesStatus": "Backorder",
  "DocumentStatus": "None",
  "DeliveryDate": "2026-12-15",
  "Site": "Etisal",
  "Warehouse": "E-Commerce",
  "StoreCode": "E-Comm",
  "CustomerReference": "100001234",
  "PurchaseOrder": "",
  "CourierCode": "ARAMEX",
  "DeliveryName": "Ahmed Ali",
  "DeliveryAddress": "15 Abbas El Akkad St\nNasr City\nCairo\nEGY",
  "DeliveryPostalAddressRecId": 5637170001,
  "FinancialDimensions": "Channel=E Commerce; Branch=E Commerce; Customer=B2C-86136",
  "LinesAmount": 540.0,
  "DiscountAmount": 10.0,
  "TaxAmount": 66.32,
  "OrderTotal": 540.0,
  "PricesIncludeTax": true,
  "LineCount": 2,
  "Lines": [
    {
      "LineNum": 1.0, "ItemId": "5301AMUX", "ProductName": "Pad X9a 11.5 inch LTE 8GB+128GB Gray",
      "Quantity": 2.0, "Unit": "Pcs", "SalesPrice": 150.0, "LineDiscount": 0.0, "LineAmount": 300.0,
      "Site": "Etisal", "Warehouse": "E-Commerce", "Location": "E-Commerce",
      "SerialNumbers": [], "InventTransId": "ERC-008265",
      "FinancialDimensions": "Category=Mobile; Channel=E Commerce; Brand=Honor; Branch=E Commerce; Customer=B2C-86136"
    }
  ],
  "Invoice": null,
  "Payment": {
    "JournalNum": "ERC-000090", "JournalName": "CPHO", "Voucher": "CP-000005", "PaymentDate": "2026-12-13",
    "Amount": 540.0, "CurrencyCode": "EGP", "BankAccount": "MISR-POS", "MethodOfPayment": "",
    "PaymentReference": "PAY-889911", "Posted": false, "Settled": false
  }
}
```

(Values are illustrative; the second line is left out.)

| Field | Description |
|---|---|
| Success, Status, Message | `Created`, `Existing` (duplicate) or `Error`. |
| IsDuplicate | `true` when the order already existed for this `MagentoOrderNumber`/`RequestId`. |
| **SalesId** | **D365 sales order number. Store it in Magento.** |
| MagentoOrderNumber, RequestId | Echoed back. |
| SalesStatus, DocumentStatus | `Backorder` / `None` for a new open order. |
| CourierCode, DeliveryName, DeliveryAddress | As saved on the order. |
| LinesAmount, DiscountAmount, TaxAmount, OrderTotal | Totals; `TaxAmount` is the VAT included in the prices. |
| PricesIncludeTax | `true`: prices include VAT. |
| Lines[] | One per line. `InventTransId` is the unique D365 line ID and is repeated in the "order picked" notification. |
| Invoice | `null` for open orders. |
| Payment | `null` when no payment was sent; otherwise the D365 payment journal. |

Error example (nothing saved):

```json
{ "Success": false, "Status": "Error", "SalesId": "", "Lines": [], "Invoice": null, "Payment": null,
  "Message": "Customer NO-SUCH does not exist in company erc." }
```

Typical business errors: unknown customer, unknown item, unknown `StoreCode`, unknown or inactive `CourierCode`, unmapped `PaymentMethod`, missing `Street`/`City` in `ShippingAddress`.

---

## 6. Notification 3: "Order picked" (D365 → Magento)

> **Magento builds this endpoint.** D365 calls it. *Next UAT deployment*; D365 sending is switched on once Magento provides the URL and credentials.

### When it is sent

D365 sends one notification each time a **packing slip is posted** for an order created through API 2 (an order with a `MagentoOrderNumber`). If an order ships in parts, each packing slip gets its own notification with `partial: true`; the last one has `partial: false`.

On receipt, Magento can mark the order as picked/ready and hand the shipment to the courier.

### Transport

- `POST {Magento URL}`, `Content-Type: application/json`.
- Authentication, one of (Magento chooses):
  - Bearer token (fixed integration token), or
  - Basic (user/password), or
  - Magento admin token: D365 first calls Magento's token URL with a user and password, then sends the token as Bearer.
- Respond with any **2xx** to confirm receipt. A short JSON body such as `{"success": true}` is appreciated (D365 stores it in its log).
- **Retries:** any non-2xx response, a timeout or no connection makes D365 try again: first after 10 minutes, then the wait doubles each time (up to one day), for at most 5 attempts. Both values can be changed if Magento prefers others.
- **Idempotency:** the same notification can arrive more than once. Treat a repeat of `magentoOrderNumber` + `packingSlipId` as success (return 2xx) without processing it twice.
- Do not return 2xx before the notification is safely stored on the Magento side.

### Payload

```json
{
  "magentoOrderNumber": "100001234",
  "salesOrderId": "SO-000070",
  "event": "picked",
  "pickedDateTime": "2026-12-13T08:10:00Z",
  "company": "erc",
  "site": "Etisal",
  "warehouse": "E-Commerce",
  "packingSlipId": "ERC-000007",
  "deliveryDate": "2026-12-13",
  "partial": false,
  "lines": [
    {
      "lineNumber": 1,
      "inventTransId": "ERC-008265",
      "itemId": "5301AMUX",
      "productName": "Pad X9a 11.5 inch LTE 8GB+128GB Gray",
      "orderedQuantity": 2,
      "pickedQuantity": 2,
      "unit": "Pcs",
      "serialNumbers": ["SN0001", "SN0002"]
    }
  ]
}
```

| Field | Type | Meaning |
|---|---|---|
| magentoOrderNumber | string | The `MagentoOrderNumber` sent in API 2 |
| salesOrderId | string | D365 sales order (`SalesId` from API 2) |
| event | string | Always `picked` |
| pickedDateTime | string | When the packing slip was posted, UTC ISO 8601 |
| company, site, warehouse | string | Where it was picked |
| packingSlipId | string | D365 packing slip number, unique per notification |
| deliveryDate | string | Packing slip date, `yyyy-MM-dd` |
| partial | boolean | `true` if quantities on the order still wait to be delivered |
| lines[].lineNumber | number | Line number on the order |
| lines[].inventTransId | string | Unique D365 line ID (same as in the API 2 response) |
| lines[].itemId, productName, unit | string | The item |
| lines[].orderedQuantity | number | Quantity on the order line |
| lines[].pickedQuantity | number | Quantity on **this** packing slip |
| lines[].serialNumbers | string[] | Serial numbers shipped; empty for non-serial items |

Courier and delivery-address fields will be added to the payload in a later version. Magento should ignore unknown fields so that additions do not break the endpoint.

### Still needed from the Magento team

1. Endpoint URL for UAT (later production).
2. Authentication method and UAT credentials (sent securely).
3. Confirmation that the retry schedule (10 min, doubling, 5 attempts) is acceptable.
4. Expected response body, if Magento wants D365 to check more than the HTTP status.

The Postman collection contains a sample of this call (folder **3**) so you can test your endpoint with the exact payload.

---

## 7. API 4: Shipment status (courier result)

> *Next UAT deployment.* Not callable in UAT yet.

```
POST {D365 URL}/api/services/ETISSalesOrderServices/ETISShipmentStatusService/updateShipmentStatus
```

Call it once per packing slip, when the courier reports the **final** result. Do not call it for intermediate statuses (out for delivery, second attempt, …).

| Status sent | What D365 does |
|---|---|
| `Delivered` | Invoices the packing slip. The response contains the invoice number. |
| `NotDelivered` | Cancels the packing slip, so the items are back in stock, cancels the sales order and saves the reason on it. |

The call is processed immediately: the response tells whether the invoice or cancellation is posted. If anything fails, nothing is saved.

### Request

Delivered:

```json
{
  "_contract": {
    "Company": "erc",
    "MagentoOrderNumber": "100001234",
    "PackingSlipId": "ERC-000007",
    "Status": "Delivered",
    "StatusDateTime": "2026-12-15T14:05:00+02:00"
  }
}
```

Not delivered:

```json
{
  "_contract": {
    "Company": "erc",
    "MagentoOrderNumber": "100001234",
    "PackingSlipId": "ERC-000007",
    "Status": "NotDelivered",
    "StatusDateTime": "2026-12-15T14:05:00+02:00",
    "ReasonCode": "REFUSED",
    "ReasonText": "Customer changed their mind"
  }
}
```

| Field | Required | Description |
|---|---|---|
| MagentoOrderNumber | **Yes** | The number sent in API 2. |
| PackingSlipId | Recommended | `packingSlipId` from the "order picked" notification. Can only be left out when the order has one packing slip waiting for a result. |
| Status | **Yes** | `Delivered` or `NotDelivered`. |
| ReasonCode | For `NotDelivered`: code, text or both | Code from the list agreed with Etisal. An unknown code fails the call. Demo codes: `REFUSED`, `NO_ANSWER`, `WRONG_ADDRESS`, `CUSTOMER_CANCELLED`, `DAMAGED`. |
| ReasonText | See ReasonCode | Free text from the courier, at most 255 characters. |
| StatusDateTime | No | When the courier reported the result, ISO 8601. Without an offset it is read as UTC. Default: now. The invoice and the cancellation are always dated the day of the call. |
| Company | No | Default `erc`. |
| SalesId | No | D365 order number, as an extra check. |
| RequestId, CorrelationId | No | Trace references, stored in the log only. |

### Response

```json
{
  "Success": true,
  "Status": "Invoiced",
  "IsDuplicate": false,
  "Message": "Packing slip ERC-000007 is invoiced with invoice ERC-000042.",
  "RequestId": "B9F53FA8-...",
  "Company": "erc",
  "MagentoOrderNumber": "100001234",
  "SalesId": "SO-000070",
  "PackingSlipId": "ERC-000007",
  "DeliveryStatus": "Delivered",
  "SalesStatus": "Invoiced",
  "ReasonCode": "",
  "ReasonText": "",
  "Invoice": { "InvoiceId": "ERC-000042", "InvoiceDate": "2026-12-15", "InvoiceAmount": 1000.0, "TaxAmount": 122.81, "Voucher": "ERC-10000041" }
}
```

| Field | Description |
|---|---|
| Status | `Invoiced`, `Cancelled`, `Existing` (repeat) or `Error`. |
| SalesStatus | Order status afterwards: `Invoiced`, `Canceled`, or `Backorder` / `Delivered` when the order has other open quantities. |
| Invoice | The invoice for `Delivered`; `null` otherwise. |

### Rules

- **Repeats are safe.** The same result for the same packing slip answers `Success = true`, `Status = Existing`.
- **The first result is final.** A packing slip already invoiced cannot become `NotDelivered`, and a cancelled one cannot become `Delivered`; both answer `Error`. Etisal handles these by hand.
- **Orders shipped in parts:** send one result per packing slip. `NotDelivered` cancels only the quantities of that packing slip; the rest of the order stays as it is.
- One result covers the whole packing slip. A customer who accepts only some of the items cannot be reported with this API: contact Etisal.
- Refunds of orders already paid are not made by this call.

Typical business errors: unknown order, no posted packing slip yet, several packing slips waiting and no `PackingSlipId`, missing reason, unknown `ReasonCode`, unknown `Status`.

---

## 8. Recommended Magento flow

1. **Customer** (registration or checkout): call API 1 with `Phone`, `Name` and `MagentoCustomerId`. Save `CustomerAccount`.
2. **Order** (after the order is placed/paid): call API 2 with `CustomerAccount`, `MagentoOrderNumber`, `StoreCode`, lines, optional courier, shipping address and payment. Save `SalesId`.
   - `Created` or `Existing` → success.
   - `Error` → keep the order in a retry/alert queue and log `Message`; do not resend unchanged.
   - 401 → new token, retry once. 429/5xx/timeout → retry with backoff (safe thanks to `MagentoOrderNumber`).
3. **Picked**: accept D365's notification, match it by `magentoOrderNumber`, update the order, create the shipment with the courier, return 2xx. Save `packingSlipId`.
4. **Courier result**: when the courier reports the final result, call API 4 with `MagentoOrderNumber`, `PackingSlipId` and `Status` (plus the reason when not delivered). `Invoiced`, `Cancelled` and `Existing` are success; handle `Error` and technical errors as in step 2.

---

## 9. Data to agree before go-live

| Item | Owner | Notes |
|---|---|---|
| Magento store → D365 `StoreCode` | Etisal | UAT: `E-Comm` |
| SKU → D365 `ItemId` | Both | Magento SKU should equal D365 item number where possible |
| Payment method codes | Magento sends list, Etisal maps | Unmapped codes fail the order |
| Courier codes | Both | Must match D365 courier setup |
| Non-delivery reason codes | Both | Must match D365 non-delivery reasons setup |
| Prices | Magento | Unit prices including 14% VAT |
| "Order picked" URL + auth | Magento | See section 6 |
| Production URL and credentials | Etisal | Before go-live |

---

## 10. Postman

1. Import `Etisal D365 UAT - Magento Integration.postman_collection.json` and `Etisal D365 UAT - Magento Integration.postman_environment.json`.
2. Select the environment **Etisal D365 UAT - Magento Integration**.
3. Fill `tenant_id`, `client_id`, `client_secret` (from Etisal). For folder 3, fill `magento_picked_url` and `magento_auth_token` with your own endpoint. Keep secrets as secret values and never share an exported environment that contains them.
4. Send requests one at a time in order. A token is fetched automatically.

| Folder / request | Expected |
|---|---|
| 0. Get access token | HTTP 200 |
| 1.1 Create customer (new random phone) | `Created` (creates a real UAT customer) |
| 1.2 Same phone in +20 format | `Found`, same account |
| 1.3 Create customer with MagentoCustomerId | `Created` *(next deployment)* |
| 1.4 Repeat the same MagentoCustomerId | `Existing`, `IsDuplicate = true`, same account *(next deployment)* |
| 1.5 Error: missing phone | `Error` |
| 2.1 Create order: full (courier, address, payment) | `Created`, SalesId *(next deployment)* |
| 2.2 Repeat the same MagentoOrderNumber | `Existing`, `IsDuplicate = true`, same SalesId |
| 2.3 Create order: minimal | `Created` |
| 2.4 Error: unknown courier | `Error` |
| 2.5 Error: unknown customer | `Error` |
| 2.6 Error: shipping address without city | `Error` |
| 2.7 Error: no token | HTTP 401 |
| 3.1 Order picked (sample to Magento endpoint) | 2xx from **your** endpoint |
| 3.2 Order picked: repeat (retry) | 2xx, not processed twice |
| 3.3 Order picked: partial shipment | 2xx |
| 4.1 Delivered | `Invoiced` with the invoice number *(next deployment)* |
| 4.2 Repeat 4.1 | `Existing`, same invoice |
| 4.3 Not delivered | `Cancelled` |
| 4.4 Error: not delivered without a reason | `Error` |

Folder 2 creates real UAT orders: do not run it repeatedly as a loop.

Folder 4 needs an order whose packing slip Etisal has posted. Set `magento_order_number` and `packing_slip_id` (for 4.1) or `magento_order_number_returned` and `packing_slip_id_returned` (for 4.3) in the environment. 4.1 and 4.3 post for real and cannot be undone, so use two different orders.

---

## 11. Support

Contact the Etisal D365 team for credentials, access problems or unexpected errors. Include the request time (UTC), the `MagentoOrderNumber` or phone, and the full response body.
