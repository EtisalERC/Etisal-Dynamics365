# Etisal D365 and Magento integration guide

Version 1.7 (draft) · Dec 28, 2026 · For the Magento development team

## 1. Overview

Five calls connect Magento and Etisal's Dynamics 365, from the customer's checkout to the invoice or the return.

The diagram shows calls 1 to 4, for an order that goes to the courier. Call 5 cancels an order that is not picked or invoiced yet.

*Diagram: Magento makes three calls to D365 and receives one (The order cycle between Magento and Dynamics 365)*

Magento\
Dynamics 365\
1\. Find or create the customer\
returns CustomerAccount\
2\. Create the sales order\
returns SalesId\
Warehouse picks and packs\
3\. Order picked, with packingSlipId\
Magento builds this endpoint\
Courier delivers or returns\
4\. Send the courier result\
Delivered: invoice the order · Not delivered: wait until the store confirms\
returns the invoice number or the return status

| Call | Direction | Built by | In UAT on 16 December 2026 |
| --- | --- | --- | --- |
| 1. Find or create a customer | Magento to D365 | Etisal | Basic version available now; duplicate keys in the next deployment |
| 2. Create a sales order | Magento to D365 | Etisal | Next deployment |
| 3. Order picked notification | D365 to Magento | **Magento** | Next deployment, and needs Magento's URL and credentials |
| 4. Send the courier result | Magento to D365 | Etisal | Next deployment |
| 5. Cancel a sales order | Magento to D365 | Etisal | Next deployment |

The Magento team can start building now from the formats in this guide. Etisal will confirm when UAT is updated. Until then, calls 2, 4 and 5 return HTTP 404 or 500 in UAT.

## 2. What the Magento team builds

Magento makes four calls to Dynamics 365 (D365) and receives one call from it.

1. **Customer:** at registration or checkout, call API 1 with `Phone`, `Name` and `MagentoCustomerId`. Save the returned `CustomerAccount` on the Magento customer.
2. **Order:** after the order is placed or paid, call API 2 with `CustomerAccount`, `MagentoOrderNumber`, `StoreCode` and the lines. Pickup orders are sent when the customer has the products. After the next deployment, also send the channel, order type and store codes (section 5). Add the courier, shipping address and payment when you have them. Save the returned `SalesId`.
3. **Order picked:** build an endpoint that accepts the D365 notification. Match it by `magentoOrderNumber`, save `packingSlipId`, create the shipment with the courier and return 2xx.
4. **Courier result:** when the courier reports the final result, call API 4 with `MagentoOrderNumber`, `PackingSlipId` and `Status`, plus the reason when the order was not delivered.
5. **Cancellation:** when the customer cancels before the order is picked, call API 5 with `MagentoOrderNumber`, plus the reason when there is one. Cancel the order in Magento only after D365 answers with success.

For every call to D365, Magento also needs to:

- cache the access token and renew it after about 60 minutes;
- treat `Existing` as success;
- put a call that returns `Error` in an alert queue, log `Message`, and not resend it unchanged;
- retry timeouts, 429 and 5xx with increasing waits.

## 3. Connection and general rules

### Environment

| Item | UAT value |
| --- | --- |
| D365 URL | `https://etisalerc-uat.sandbox.operations.eu.dynamics.com` |
| Token endpoint | `https://login.microsoftonline.com/{tenant_id}/oauth2/v2.0/token` |
| Scope | `https://etisalerc-uat.sandbox.operations.eu.dynamics.com/.default` |
| Company | `erc` |
| Tenant ID, client ID, client secret | Sent by Etisal over a secure channel. Never put them in source code, tickets or email. |

Etisal provides the production URL and credentials before go-live. Only the URL, scope and credentials change.

### Get an access token

D365 uses Microsoft Entra ID with OAuth 2.0 client credentials. One token works for all four D365 APIs.

```http
POST https://login.microsoftonline.com/{tenant_id}/oauth2/v2.0/token
Content-Type: application/x-www-form-urlencoded

grant_type=client_credentials
&client_id={client_id}
&client_secret={client_secret}
&scope=https://etisalerc-uat.sandbox.operations.eu.dynamics.com/.default
```

```json
{ "token_type": "Bearer", "expires_in": 3599, "access_token": "eyJ0eXAiOi..." }
```

Send `Authorization: Bearer {access_token}` and `Content-Type: application/json` on every call. Reuse the token until it expires; do not request one per call.

### Request rules

- All calls are `POST` with a JSON body.
- The fields are wrapped in one object: `_request` for customers, `_contract` for all other calls.
- Field names are case-sensitive. Send only the fields in this guide; an unknown field can make D365 reject the request.
- Use a timeout of 60 seconds for customers and 120 seconds for all other calls.
- `CorrelationId` is optional on all APIs. D365 stores it in its request log, so both teams can trace one checkout across calls.

### Read the result

A business result always returns HTTP 200. Read `Success` and `Status`, not only the HTTP code.

| Status | Success | Meaning | What Magento does |
| --- | --- | --- | --- |
| `Found` | true | The customer already existed | Continue |
| `Created` | true | The customer or order was created | Continue |
| `Invoiced`, `WaitingForReturn` | true | The courier result was processed | Continue |
| Cancelled | true | The order was cancelled | Continue |
| `Existing` | true | Repeat of a request already processed; the original result is returned | Treat as success |
| `Error` | false | Business error, nothing saved; the reason is in `Message` | Alert; do not resend unchanged |

| HTTP code | Meaning | What Magento does |
| --- | --- | --- |
| 400, or 500 with a deserialisation message | Malformed JSON, missing wrapper or unknown field | Fix the request |
| 401 | Token missing, expired or for the wrong scope | Get a new token and retry once |
| 403 | The app is not authorised for the service | Contact Etisal |
| 404 | Wrong URL, or the service is not deployed yet | Check the URL |
| 429 | Too many requests | Wait for `Retry-After`, then retry |
| 500, 502, 503, 504 or timeout | D365 is temporarily unavailable | Retry after 5 s, 30 s, 2 min and so on |

### Retries are safe

A repeated call returns the original result instead of processing twice, as long as Magento sends these keys:

| API | Key |
| --- | --- |
| Customer | `MagentoCustomerId` |
| Sales order | `MagentoOrderNumber` |
| Courier result | `MagentoOrderNumber` and `PackingSlipId` |
| Order cancellation | MagentoOrderNumber |

## 4. API 1: Find or create a customer

```http
POST {D365 URL}/api/services/ETISCustomerServices/ETISCustomerService/findOrCreateCustomer
```

D365 searches for a customer with the phone number. If one exists, D365 returns it unchanged (`Found`). If not, D365 creates the customer (`Created`). Save `CustomerAccount` and send it on every order.

### Request

```json
{
  "_request": {
    "Company": "erc",
    "MagentoCustomerId": "M-552301",
    "Phone": "01000000000",
    "Name": "Ahmed Hassan",
    "Email": "ahmed.hassan@example.com",
    "Street": "10 Tahrir Street",
    "City": "Cairo",
    "CountryRegionId": "EGY"
  }
}
```

| Field | Required | Description |
| --- | --- | --- |
| Phone | Yes | Used to find the customer |
| Name | Yes | Full name; used only when a customer is created |
| Company | No | Send `erc` |
| MagentoCustomerId | Recommended | Magento customer ID; a repeat returns the same customer with `Existing` |
| RequestId | No | Your own unique request key; a repeat returns the same result |
| CorrelationId | No | Trace reference, stored in the log only |
| Email | No | Primary email, new customers only |
| Street, City, State, ZipCode | No | Primary address, new customers only |
| CountryRegionId | No | Default `EGY` |
| SearchName | No | Short search name |
| IsMobilePhone | No | `true` or `false`; Egyptian mobiles are detected automatically |
| CustomerGroup, Currency | No | Defaults `CUST-B2C` and `EGP`; do not send unless Etisal asks |

Until the next UAT deployment, leave out `MagentoCustomerId`, `RequestId` and `CorrelationId` when calling UAT. The version there now does not know these fields.

**Phone formats:** D365 treats `01000000000`, `+201000000000`, `+20 100 000 0000` and `00201000000000` as the same customer. Send `01000000000` or `+201000000000`.

**Same phone at the same time:** do not send two calls at once for the same new phone, for example on a double-click at checkout.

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
  "Phone": "01000000000",
  "Email": "ahmed.hassan@example.com",
  "Address": "10 Tahrir Street\nCairo \nEGY",
  "Blocked": "No",
  "CreditLimit": 0.0,
  "MatchCount": 0,
  "MatchedAccounts": []
}
```

| Field | Description |
| --- | --- |
| **CustomerAccount** | D365 customer account. **Save it in Magento.** Empty on error. |
| IsNewCustomer | `true` when this call created the customer |
| IsDuplicate | `true` when the `MagentoCustomerId` or `RequestId` was already processed |
| Name, Email, Phone, Address | As stored in D365 |
| Blocked | `No`, or the block reason such as `All` or `Invoice` |
| MatchCount, MatchedAccounts | Customers that share this phone; if several, the lowest account is returned |
| PartyNumber, PartyType, CreditLimit | D365 reference data |

Error example:

```json
{ "Success": false, "Status": "Error", "Message": "Phone is required.", "CustomerAccount": "" }
```

## 5. API 2: Create a sales order

```http
POST {D365 URL}/api/services/ETISSalesOrderServices/ETISSalesOrderService/createSalesOrder
```

Creates one sales order with its lines and, optionally, the customer's payment. If anything fails, nothing is saved. Save `SalesId`.

### Request

```json
{
  "_contract": {
    "Company": "erc",
    "CustomerAccount": "B2C-86136",
    "MagentoOrderNumber": "100001234",
    "CorrelationId": "quote-778812",
    "StoreCode": "E-Comm",
    "DeliveryDate": "2026-12-20",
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

### Order header

| Field | Required | Description |
| --- | --- | --- |
| CustomerAccount | Yes | From API 1 |
| MagentoOrderNumber | Yes | Magento order increment ID. Prevents duplicate orders and links the later calls to this order. |
| Lines | Yes | At least one line |
| StoreCode | Recommended | Store code agreed with Etisal (UAT: `E-Comm`). Sets the warehouse and financial dimensions. |
| Company | No | Default `erc` |
| CurrencyCode | No | Default `EGP` |
| DeliveryDate | No | Requested delivery date, `yyyy-MM-dd` |
| CustomerReference, PurchaseOrder | No | Free text shown on the order |
| CourierCode | No | Courier chosen in Magento. Must exist and be active in D365, otherwise the call returns `Error`. UAT demo codes: `ARAMEX`, `BOSTA`. |
| ShippingAddress | No | Delivery address of this order; if not sent, the customer's default address is used |
| Payment | No | Send it when the customer has already paid |
| PostingOption | No | Depends on the order type, see below. Default is an open order; `Invoice` invoices the order immediately and cannot be undone |
| RequestId, CorrelationId | No | Alternative duplicate key, and trace reference |
| WhatsAppConsent, WhatsAppLanguage | No | Whether the customer agreed to WhatsApp messages, and their language. See below. |
| Site, Warehouse, SalesPoolId | No | Do not send; they come from the store codes or `StoreCode` |

### Channel, order type and stores

These fields tell D365 where the order was made, which store picks the stock and how the customer gets it. They arrive with the next UAT deployment: do not send them until Etisal confirms it, because D365 can reject unknown fields.

| Field | Required | Description |
| --- | --- | --- |
| OrderChannel | Yes | `Online` for the website, `POS` for Magento POS |
| OrderType | Yes | `HomeDelivery`, `PickupSameStore` or `PickupOtherStore` |
| SourceStoreCode | Yes | Store that captured the order. Sets the financial dimensions; its stock does not change unless it is also the fulfillment store. |
| FulfillmentStoreCode | Except for `PickupSameStore` | Store that picks the stock. Sets the warehouse. Must be another store than the source for `PickupOtherStore`. |
| CreatedByUser | No | Magento or POS user who created the order, at most 100 characters |

OrderChannel, OrderType and SourceStoreCode must be sent together. Both store codes come from the list agreed with Etisal. When these fields are sent, D365 does not use `StoreCode`.

| Order type | When Magento sends the order | PostingOption | SerialNumbers |
| --- | --- | --- | --- |
| `HomeDelivery` | When the order is placed or paid | `Open` | Do not send |
| `PickupSameStore` | When the customer has taken the products | `Invoice` | Required for items with serial numbers |
| `PickupOtherStore` | When the customer has collected the products from the fulfillment store | `Invoice` | Required for items with serial numbers |

Pickup orders are invoiced immediately, so they get no order picked notification and need no courier result. Their serial numbers must be in stock in the fulfillment store. Send `Payment` when the customer has paid.

Home delivery picked by another store:

```json
"OrderChannel": "Online",
"OrderType": "HomeDelivery",
"SourceStoreCode": "E-Comm",
"FulfillmentStoreCode": "{store code}",
"CreatedByUser": "web.user",
"PostingOption": "Open"
```

Pickup from another store, after the customer collected:

```json
"OrderChannel": "POS",
"OrderType": "PickupOtherStore",
"SourceStoreCode": "{store A}",
"FulfillmentStoreCode": "{store B}",
"CreatedByUser": "pos.user1",
"PostingOption": "Invoice",
"Lines": [
  { "ItemId": "5301AMUX", "Quantity": 1, "SalesPrice": 150, "SerialNumbers": ["SN0001"] }
]
```

### WhatsApp consent and language

D365 can send the customer two WhatsApp messages, each with a PDF: one when it receives the open order, and one with the receipt after the order is invoiced and the tax authority has accepted the invoice. Both fields are optional: orders without them are created as before.

These fields are not in UAT yet. Do not send them until Etisal confirms it, because D365 can reject unknown fields.

| Field | Required | Allowed values |
| --- | --- | --- |
| WhatsAppConsent | No | `"true"` when the customer agreed to WhatsApp messages about this order, `"false"` when the customer refused. Leave it out when the customer was not asked. Send it as text. |
| WhatsAppLanguage | No | `"ar"` for Arabic or `"en"` for English. If it is not sent or has another value, D365 uses Etisal's default, which is Arabic. |

Put both fields directly inside `_contract`, next to `MagentoOrderNumber`, not inside `ShippingAddress` or `Payment`:

```json
{
  "_contract": {
    "CustomerAccount": "B2C-86136",
    "MagentoOrderNumber": "100001234",
    "WhatsAppConsent": "true",
    "WhatsAppLanguage": "ar",
    "Lines": [
      { "ItemId": "5301AMUX", "Quantity": 1, "SalesPrice": 150 }
    ]
  }
}
```

- **Without `WhatsAppConsent`, a setting at Etisal decides.** If the field is missing or empty, D365 sends the messages only when Etisal has switched on sending without it. Etisal does that only if customers already agreed in another way, for example in its terms.
- **`"false"` always means no WhatsApp message.** So does any value other than `"true"`. D365 still creates the order. Do not send `"false"` as a default for customers who were not asked.
- Send `"true"` only when the customer really agreed, for example with a checkbox at checkout.
- The consent and language of the first successful call count. Sending the same `MagentoOrderNumber` again changes nothing and sends no second message.
- The messages go to the customer's mobile number in D365, from API 1, not to `RecipientPhone`. It must be an Egyptian mobile number (010, 011, 012 or 015).
- Pickup orders get only the receipt, because they are invoiced immediately.

**Stop sending `order_placed`:** when these messages go live, Magento must stop sending its own `order_placed` WhatsApp message. Otherwise the customer gets two messages for the same order. Keep sending it until Etisal confirms the go-live.

### Shipping address

| Field | Required | Description |
| --- | --- | --- |
| Street | Yes | Street and house details |
| City | Yes | City |
| RecipientName | No | Name the courier delivers to |
| RecipientPhone | No | Recipient phone |
| BuildingNumber, District, ZipCode | No | Address details |
| State | No | Governorate code; must exist in D365, so leave it out if unsure |
| CountryRegionId | No | Default `EGY` |
| Description | No | Address label, for example `Home` |

Street and City are required only when `ShippingAddress` is sent. The customer's default address does not change.

### Lines

| Field | Required | Description |
| --- | --- | --- |
| ItemId | Yes | D365 item number |
| Quantity | Yes | Greater than zero, in the item's sales unit |
| SalesPrice | Yes | Unit price in EGP, **including 14% VAT** |
| LineDiscount | No | Discount **per unit**, including VAT |
| SerialNumbers | No | Only for pickup orders. For home delivery, D365 returns them in the order picked notification. |

### Payment

| Field | Required | Description |
| --- | --- | --- |
| PaymentMethod | Yes | Magento payment method code, for example `paymob_card`. Etisal maps each code, and an unmapped code fails the order. UAT demo code: `CASH`. |
| Amount | Yes | Amount paid, greater than zero |
| PaymentReference | No | Gateway transaction ID |
| PaymentDate | No | `yyyy-MM-dd`, default today |
| CurrencyCode | No | Default `EGP` |
| JournalName, OffsetBankAccount, Post | No | Do not send; set by Etisal's mapping |

For cash on delivery, leave `Payment` out or agree a code with Etisal.

### Duplicate orders

- If the `MagentoOrderNumber` already exists, D365 returns that order with `Status = Existing` and its `SalesId`. Treat this as success.
- If the first call is still running, the second one returns `Error` and asks to retry. Wait a little and retry; it then returns `Existing`.

### Response

Values are examples, and the second line is left out.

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
  "DeliveryDate": "2026-12-20",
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
      "LineNum": 1.0,
      "ItemId": "5301AMUX",
      "ProductName": "Pad X9a 11.5 inch LTE 8GB+128GB Gray",
      "Quantity": 2.0,
      "Unit": "Pcs",
      "SalesPrice": 150.0,
      "LineDiscount": 0.0,
      "LineAmount": 300.0,
      "Site": "Etisal",
      "Warehouse": "E-Commerce",
      "Location": "E-Commerce",
      "SerialNumbers": [],
      "InventTransId": "ERC-008265",
      "FinancialDimensions": "Category=Mobile; Channel=E Commerce; Brand=Honor; Branch=E Commerce; Customer=B2C-86136"
    }
  ],
  "Invoice": null,
  "Payment": {
    "JournalNum": "ERC-000090",
    "JournalName": "CPHO",
    "Voucher": "CP-000005",
    "PaymentDate": "2026-12-16",
    "Amount": 540.0,
    "CurrencyCode": "EGP",
    "BankAccount": "MISR-POS",
    "MethodOfPayment": "",
    "PaymentReference": "PAY-889911",
    "Posted": false,
    "Settled": false
  }
}
```

| Field | Description |
| --- | --- |
| **SalesId** | D365 sales order number. **Save it in Magento.** |
| IsDuplicate | `true` when the order already existed |
| SalesStatus, DocumentStatus | `Backorder` and `None` for a new order |
| LinesAmount, DiscountAmount, TaxAmount, OrderTotal | Order totals; `TaxAmount` is the VAT included in the prices |
| Lines | One entry per line; `InventTransId` is the D365 line ID and returns in the order picked notification |
| Invoice | `null` for a new order |
| Payment | `null` when no payment was sent |

Common errors: unknown customer, item or `StoreCode`; unknown or inactive `CourierCode`; unmapped `PaymentMethod`; missing `Street` or `City`.

## 6. Notification 3: Order picked

**Magento builds this endpoint and D365 calls it.** D365 sends the notification when the warehouse posts the packing slip of an order that has a `MagentoOrderNumber`. Magento can then hand the shipment to the courier.

Orders currently ship complete on one packing slip, so expect one notification per order with `partial = false`. If an order ever ships in parts, each packing slip sends its own notification.

Pickup orders sent with `PostingOption` = `Invoice` get no packing slip, so D365 sends no notification for them.

### Endpoint requirements

- Accept `POST` with `Content-Type: application/json`.
- Use one of these authentication methods: a fixed bearer token, basic authentication, or a Magento admin token that D365 requests first from Magento's token URL.
- Return any 2xx code, but only after the notification is safely stored.
- Accept repeats. When the same `magentoOrderNumber` and `packingSlipId` arrive again, return 2xx and do not process them twice.
- Ignore unknown fields, because courier and address fields will be added later.

If D365 gets another code, a timeout or no connection, it retries after 10 minutes. The wait then doubles each time, for at most 5 attempts. Etisal can change both values.

### Payload

```json
{
  "magentoOrderNumber": "100001234",
  "salesOrderId": "SO-000070",
  "event": "picked",
  "pickedDateTime": "2026-12-16T08:10:00Z",
  "company": "erc",
  "site": "Etisal",
  "warehouse": "E-Commerce",
  "packingSlipId": "ERC-000007",
  "deliveryDate": "2026-12-16",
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
| --- | --- | --- |
| magentoOrderNumber | string | The `MagentoOrderNumber` from API 2 |
| salesOrderId | string | The `SalesId` from API 2 |
| event | string | Always `picked` |
| pickedDateTime | string | When the packing slip was posted, UTC |
| company, site, warehouse | string | Where the order was picked |
| **packingSlipId** | string | D365 packing slip number. **Save it; API 4 needs it.** |
| deliveryDate | string | Packing slip date, `yyyy-MM-dd` |
| partial | boolean | `true` when the order still has quantities to ship |
| lines.lineNumber | number | Line number on the order |
| lines.inventTransId | string | D365 line ID, as in the API 2 response |
| lines.itemId, productName, unit | string | The item |
| lines.orderedQuantity | number | Quantity on the order line |
| lines.pickedQuantity | number | Quantity on this packing slip |
| lines.serialNumbers | string array | Serial numbers shipped; empty for items without serial numbers |

## 7. API 4: Send the courier result

```http
POST {D365 URL}/api/services/ETISSalesOrderServices/ETISShipmentStatusService/updateShipmentStatus
```

Call it once per packing slip, when the courier reports the **final** result. Do not send intermediate statuses such as out for delivery or a second attempt.

Use it for home delivery only. Pickup orders are already invoiced when they are created.

| Status sent | What D365 does |
| --- | --- |
| `Delivered` | Invoices the packing slip and returns the invoice number |
| `NotDelivered` | Saves the reason and marks the order as waiting for return. The stock comes back and the sales order is cancelled only after the store confirms that it has the items. |

D365 processes the call immediately, so the response confirms that the invoice is posted or the return is registered. If anything fails, nothing is saved.

### Request when delivered

```json
{
  "_contract": {
    "Company": "erc",
    "MagentoOrderNumber": "100001234",
    "PackingSlipId": "ERC-000007",
    "Status": "Delivered",
    "StatusDateTime": "2026-12-18T14:05:00+02:00"
  }
}
```

### Request when not delivered

```json
{
  "_contract": {
    "Company": "erc",
    "MagentoOrderNumber": "100001234",
    "PackingSlipId": "ERC-000007",
    "Status": "NotDelivered",
    "StatusDateTime": "2026-12-18T14:05:00+02:00",
    "ReasonCode": "REFUSED",
    "ReasonText": "Customer changed their mind"
  }
}
```

| Field | Required | Description |
| --- | --- | --- |
| MagentoOrderNumber | Yes | The number sent in API 2 |
| PackingSlipId | Recommended | `packingSlipId` from the order picked notification |
| Status | Yes | `Delivered` or `NotDelivered` |
| ReasonCode | With `NotDelivered` | Code from the list agreed with Etisal; an unknown code fails the call. Send the code, the text or both. |
| ReasonText | With `NotDelivered` | Free text from the courier, at most 255 characters |
| StatusDateTime | No | When the courier reported the result, ISO 8601. Without an offset it is read as UTC. Default: now. |
| Company | No | Default `erc` |
| SalesId | No | D365 order number, as an extra check |
| RequestId, CorrelationId | No | Trace references, stored in the log only |

The reason codes are not final. Test with these demo codes: `REFUSED`, `NO_ANSWER`, `WRONG_ADDRESS`, `CUSTOMER_CANCELLED`, `DAMAGED`. Keep the codes configurable in Magento.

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
  "Invoice": {
    "InvoiceId": "ERC-000042",
    "InvoiceDate": "2026-12-18",
    "InvoiceAmount": 540.0,
    "TaxAmount": 66.32,
    "Voucher": "ERC-10000041"
  }
}
```

| Field | Description |
| --- | --- |
| Status | `Invoiced`, `WaitingForReturn`, `Existing` or `Error` |
| SalesStatus | Order status after the call: `Invoiced` when delivered, `Canceled` only after the store confirms a return |
| Invoice | Invoice details when delivered, otherwise `null` |

### When the order is not delivered

The response has `Status` = `WaitingForReturn` and a field `ReturnStatus`. Do not make the items available for sale in Magento yet.

| ReturnStatus | Meaning | What Magento does |
| --- | --- | --- |
| `WaitingForReturn` | The store has not confirmed the items yet | Keep the items unavailable |
| `Confirmed` | The store has the items and the packing slip is cancelled. A damaged item can be blocked from sale or moved to another warehouse. | Close the order as returned |
| `ClosedWithoutReturn` | Etisal invoiced the packing slip after all, so nothing came back | Treat the order as delivered |

D365 does not notify Magento when the store confirms. To check, send the same `NotDelivered` request again: it returns `Existing` with the current `ReturnStatus` and changes nothing. Once a day is enough.

If Etisal had already cancelled the order by hand, `Status` is `Cancelled` and `ReturnStatus` is empty.

### Rules

- **The first result is final.** An invoiced packing slip cannot become `NotDelivered`, and one reported as not delivered cannot become `Delivered`. Both return `Error`, and Etisal handles these cases by hand.
- **One result covers the whole packing slip.** If a customer accepts only some of the items, contact Etisal.
- **Refunds are separate.** This call does not refund an order that was already paid.

Common errors: unknown order, no posted packing slip yet, missing reason, unknown `ReasonCode`, unknown `Status`.

## 8. API 5: Cancel a sales order

```http
POST {D365 URL}/api/services/ETISSalesOrderServices/ETISSalesOrderCancelService/cancelSalesOrder
```

Cancels a whole order that is still open. D365 refuses the call when any item of the order is already picked or invoiced, and then changes nothing. This call arrives with the next UAT deployment.

### Request

```json
{
  "_contract": {
    "Company": "erc",
    "MagentoOrderNumber": "100001234",
    "CancellationReason": "Customer changed their mind"
  }
}
```

| Field | Required | Description |
| --- | --- | --- |
| MagentoOrderNumber | Yes | The number sent in API 2 |
| CancellationReason | No | Free text, saved on the order. D365 keeps the first 255 characters. Leave it out or send it empty when there is no reason. |
| Company | No | Default `erc` |
| SalesId | No | D365 order number, as an extra check |
| RequestId, CorrelationId | No | Trace references, stored in the log only |

### Response

```json
{
  "Success": true,
  "Status": "Cancelled",
  "IsDuplicate": false,
  "Message": "Sales order SO-000070 is cancelled.",
  "RequestId": "DC07B132-...",
  "Company": "erc",
  "MagentoOrderNumber": "100001234",
  "SalesId": "SO-000070",
  "SalesStatus": "Canceled",
  "CancellationReason": "Customer changed their mind"
}
```

When D365 refuses the call:

```json
{
  "Success": false,
  "Status": "Error",
  "Message": "Order SO-000070 is already picked with packing slip ERC-000007, so it cannot be cancelled.",
  "MagentoOrderNumber": "100001234"
}
```

### Which orders can be cancelled

| Order in D365 | Result |
| --- | --- |
| Open, nothing picked. Stock may be reserved. | `Cancelled`, and reserved stock is available again |
| Already cancelled | `Existing`, nothing changes and the first reason stays |
| Picking has started in the store | `Error` |
| Picked, waiting for the courier result or for a return | `Error` |
| Invoiced, including pickup orders | `Error` |

### Rules

- **Cancel the order in Magento only when `Success` is `true`.** The store can start picking before Magento receives the order picked notification.
- **After picking, use the courier result.** When the customer refuses the delivery, send `NotDelivered` with API 4.
- **The whole order is cancelled.** Single lines or quantities cannot be cancelled with this call.
- **Refunds are separate.** D365 does not refund or reverse a payment sent with the order. `Message` then names the payment journal.
- **A cancelled order cannot be opened again.** Its `MagentoOrderNumber` stays used, so send a new order with a new number.

Common errors: unknown order, order already picked, order already invoiced.

## 9. Test with Postman

Two files come with this guide: a Postman collection with every request, and a Postman environment without secrets.

1. Import both files and select the environment **Etisal D365 UAT - Magento Integration**.
2. Fill `tenant_id`, `client_id` and `client_secret` from Etisal.
3. For folder 3, fill `magento_picked_url` and `magento_auth_token` with your own endpoint. The samples use a bearer token, so change the authorization if your endpoint uses another method.
4. Send the requests one at a time, in order. The token is fetched automatically.

Never share an exported environment that contains secrets.

| Request | Expected result | Works in UAT now |
| --- | --- | --- |
| 0. Get access token | HTTP 200 | Yes |
| 1.1 Create customer | `Created` | Yes |
| 1.2 Find the same customer, +20 format | `Found`, same account | Yes |
| 1.3 Create customer with MagentoCustomerId | `Created` | Next deployment |
| 1.4 Repeat 1.3 | `Existing`, same account | Next deployment |
| 1.5 Missing phone | `Error` | Yes |
| 2.1 Create a full order | `Created` with `SalesId` | Next deployment |
| 2.2 Repeat 2.1 | `Existing`, same `SalesId` | Next deployment |
| 2.3 Create a minimal order | `Created` | Next deployment |
| 2.4 Unknown courier | `Error` | Next deployment |
| 2.5 Unknown customer | `Error` | Next deployment |
| 2.6 Shipping address without city | `Error` | Next deployment |
| 2.7 No token | HTTP 401 | Yes |
| 2.8 Home delivery with channel and stores | Created, with the same values | Next deployment |
| 2.9 POS pickup from another store | Created and invoiced | Next deployment |
| 2.10 Order type missing | Error | Next deployment |
| 2.11 Home delivery with WhatsApp consent | Created | Not yet, Etisal will confirm |
| 3.1 Order picked | 2xx from your endpoint | When your endpoint is ready |
| 3.2 Repeat 3.1 | 2xx, not processed twice | When your endpoint is ready |
| 3.3 Order picked, partial shipment | 2xx | When your endpoint is ready |
| 4.1 Delivered | `Invoiced` with the invoice number | Next deployment |
| 4.2 Repeat 4.1 | `Existing`, same invoice | Next deployment |
| 4.3 Not delivered | `WaitingForReturn` | Next deployment |
| 4.4 Not delivered without a reason | `Error` | Next deployment |
| 5.1 Create an order to cancel | Created | Next deployment |
| 5.2 Cancel with a reason | Cancelled | Next deployment |
| 5.3 Repeat 5.2 without a reason | Existing, the first reason stays | Next deployment |
| 5.4 Unknown order | Error | Next deployment |
| 5.5 Order already picked or invoiced | Error | Next deployment |

Requests 1.1, 1.3, 2.1, 2.3, 2.8, 2.9, 2.11 and 5.1 create real UAT records, so do not run them in a loop.

Request 2.9 posts an invoice, which cannot be undone. Fill `pickup_store_code` and `serial_number_1` with values from Etisal first.

Folder 4 needs two orders whose packing slips Etisal has posted, because 4.1 and 4.3 cannot be undone. Fill these environment variables first:

| Requests | Variables |
| --- | --- |
| 4.1, 4.2 | `magento_order_number_delivered`, `packing_slip_id_delivered` |
| 4.3, 4.4 | `magento_order_number_returned`, `packing_slip_id_returned` |

Send 4.4 before 4.3, while the second order is still open.

Folder 5 creates its own order, so it needs no preparation. Only 5.5 uses `magento_order_number_delivered` from folder 4.

## 10. What we need from the Magento team

- [ ] URL of the order picked endpoint for UAT, and later for production
- [ ] Authentication method of that endpoint, with UAT credentials sent over a secure channel
- [ ] Confirmation of the retry schedule: 10 minutes, doubling, 5 attempts
- [ ] List of Magento payment method codes
- [ ] List of courier codes used in Magento
- [ ] List of non-delivery reasons the courier reports
- [ ] Confirmation that Magento SKUs equal the D365 item numbers, or a mapping list
- [ ] Confirmation that prices are sent per unit and include 14% VAT
- [ ] Confirmation of how Magento asks the customer for WhatsApp consent, and where it keeps the customer's language
- [ ] Confirmation that Magento can stop the `order_placed` WhatsApp message when Etisal asks
- [ ] List of the Magento and POS stores, to agree a store code for each

Etisal provides the UAT credentials, the store codes, the posted packing slips for testing, and the production URL and credentials before go-live.

## 11. Support

Contact the Etisal D365 team for credentials, access problems or unexpected errors. Include the request time in UTC, the `MagentoOrderNumber` or phone, and the full response body.
