# Sales order API (ETISSalesOrderService)

`POST https://usnconeboxax1aos.cloud.onebox.dynamics.com/api/services/ETISSalesOrderServices/ETISSalesOrderService/createSalesOrder`

Header `Authorization: Bearer <token>` (Microsoft Entra client credentials, scope `<D365 URL>/.default`, the same app as the customer API) and `Content-Type: application/json`.

The answer is HTTP 200 with `Success` true or false. On false nothing is saved and `Message` says why; HTTP 401 means the token is missing or wrong.

Postman: import `Etisal D365 dev - Sales Order API.postman_collection.json` from this folder plus `Etisal D365 dev - Sales Order API.postman_environment.json`, then set `tenant_id`, `client_id` and `client_secret` in that environment. The customer API environment works too.

## Request

Everything is inside `_contract`. Only `CustomerAccount` and `Lines` (with `ItemId` and `Quantity`) are required.

| Field | Meaning |
|---|---|
| Company | Default `erc` |
| CurrencyCode | Default `EGP` |
| CustomerAccount | Required |
| DeliveryDate | `yyyy-MM-dd` |
| PostingOption | `Open` (default) or `Invoice` |
| StoreCode | Code in the store mapping, e.g. `E-Comm`: gives site, warehouse, location and dimensions |
| OrderChannel | `Online` or `POS`. OrderChannel, OrderType and SourceStoreCode are sent together, or none of the new fields is sent |
| OrderType | `HomeDelivery`, `PickupSameStore` or `PickupOtherStore` |
| SourceStoreCode | Store code of the store that captured the order. Gives the financial dimensions (Branch, Channel); its stock does not change |
| FulfillmentStoreCode | Store code of the store that picks the stock. Gives site, warehouse and location. Required, except for `PickupSameStore`, where it is the source store. Must differ from the source store for `PickupOtherStore` |
| CreatedByUser | Optional. Magento or POS user name, text up to 100 characters |
| Site, Warehouse | Optional; on the order or on a line. Default site `Etisal` |
| CustomerReference, PurchaseOrder, SalesPoolId | Optional |
| MagentoOrderNumber | Optional, recommended. Saved on the order header (field Magento order number, read-only, shown on the General tab of the sales order and as a column in All sales orders). An order number already used returns the existing order instead of creating a second one |
| RequestId | Optional request key. A key already processed returns the order created then. Generated when not sent |
| CorrelationId | Optional; only stored in the API request log |
| CourierCode | Optional. Must be set up and active in Etisal integrations > Setup > Couriers, otherwise the request fails. Shown on the order header (Courier), editable |
| ShippingAddress | Optional delivery address. Not sent: the customer's default delivery address, as before |
| ShippingAddress.Street, City | Required when ShippingAddress is sent |
| ShippingAddress.RecipientName | Saved as the order's delivery name |
| ShippingAddress.BuildingNumber, District, State, ZipCode | Optional. District is saved in the native District field; State must exist for the country |
| ShippingAddress.CountryRegionId | Default `EGY` |
| ShippingAddress.RecipientPhone | Optional; saved as contact information of the address |
| ShippingAddress.Description | Optional name of the address, e.g. Home |
| Lines[].ItemId, Quantity | Required |
| Lines[].SalesPrice | Unit price **including VAT**. Send it: erc has no prices set up |
| Lines[].LineDiscount | Amount per unit, including VAT like the price |
| Lines[].SerialNumbers | Optional list. Required for `Invoice` on serial-tracked items |
| Payment.PaymentMethod, Amount | Method = the Magento code in Payment method mapping |
| Payment.PaymentReference, PaymentDate, CurrencyCode | Optional |
| Payment.JournalName, OffsetBankAccount | Optional; override the mapping |
| Payment.Post | `true` posts the payment; otherwise the journal stays unposted |

### Open order

```json
{
  "_contract": {
    "CustomerAccount": "B2C-86136",
    "StoreCode": "E-Comm",
    "DeliveryDate": "2026-12-12",
    "CustomerReference": "WEB-1001",
    "MagentoOrderNumber": "100001234",
    "CourierCode": "ARAMEX",
    "ShippingAddress": {
      "RecipientName": "Ahmed Ali", "Street": "15 Abbas El Akkad St", "BuildingNumber": "15",
      "District": "Nasr City", "City": "Cairo", "RecipientPhone": "01011112222", "Description": "Home"
    },
    "Lines": [
      { "ItemId": "5301AMUX", "Quantity": 2, "SalesPrice": 150 },
      { "ItemId": "5301AQDK", "Quantity": 1, "SalesPrice": 250 }
    ],
    "Payment": { "PaymentMethod": "CASH", "Amount": 550, "PaymentReference": "POS-10001" }
  }
}
```

### Home delivery from another store

```json
{
  "_contract": {
    "CustomerAccount": "B2C-86136",
    "MagentoOrderNumber": "100001235",
    "OrderChannel": "Online", "OrderType": "HomeDelivery",
    "SourceStoreCode": "E-Comm", "FulfillmentStoreCode": "<store code>", "CreatedByUser": "web.user",
    "PostingOption": "Open", "CourierCode": "ARAMEX",
    "Lines": [ { "ItemId": "5301AQDK", "Quantity": 1, "SalesPrice": 250 } ]
  }
}
```

### Invoiced order

```json
{
  "_contract": {
    "CustomerAccount": "B2C-86136",
    "StoreCode": "E-Comm",
    "PostingOption": "Invoice",
    "Lines": [
      { "ItemId": "5301AMUX", "Quantity": 2, "SalesPrice": 150, "SerialNumbers": ["866045070601040", "866045070601081"] }
    ]
  }
}
```

## Sample response: open order (second line left out)

```json
{
  "Success": true, "Status": "Created", "Message": "Sales order created.",
  "SalesId": "SO-000057", "Company": "erc", "CustomerAccount": "B2C-86136", "CustomerName": "API Test Customer",
  "CurrencyCode": "EGP", "SalesStatus": "Backorder", "DocumentStatus": "None", "DeliveryDate": "2026-12-12",
  "Site": "Etisal", "Warehouse": "E-Commerce", "StoreCode": "E-Comm", "CustomerReference": "API-TEST-1", "PurchaseOrder": "",
  "FinancialDimensions": "Channel=E Commerce; Branch=E Commerce; Customer=B2C-86136",
  "LinesAmount": 550.0, "DiscountAmount": 0.0, "TaxAmount": 67.54, "OrderTotal": 550.0, "PricesIncludeTax": true, "LineCount": 2,
  "Lines": [ { "LineNum": 1.0, "ItemId": "5301AMUX", "ProductName": "Pad X9a 11.5 inch LTE 8GB+128GB Gray", "Quantity": 2.0,
    "Unit": "Pcs", "SalesPrice": 150.0, "LineDiscount": 0.0, "LineAmount": 300.0, "Site": "Etisal", "Warehouse": "E-Commerce",
    "Location": "E-Commerce", "SerialNumbers": [], "InventTransId": "ERC-008265",
    "FinancialDimensions": "Category=Mobile; Channel=E Commerce; Brand=Honor; Branch=E Commerce; Customer=B2C-86136" } ],
  "Invoice": null,
  "Payment": { "JournalNum": "ERC-000086", "JournalName": "CPHO", "Voucher": "CP-000001", "PaymentDate": "2026-12-10",
    "Amount": 550.0, "CurrencyCode": "EGP", "BankAccount": "MISR-POS", "MethodOfPayment": "", "PaymentReference": "POS-10001",
    "Posted": false, "Settled": false }
}
```


The samples come from running the service code in erc on 2026-12-10, not from HTTP calls.

### Error

```json
{ "Success": false, "Status": "Error", "Company": "ERC", "SalesId": "", "Lines": [], "Invoice": null, "Payment": null,
  "Message": "Customer NO-SUCH does not exist in company erc." }
```

The other fields are present but empty.

## Response fields

| Field | Meaning |
|---|---|
| Success, Status, Message | `true` / `Created`, `true` / `Existing` for a duplicate, or `false` / `Error` with the reason |
| IsDuplicate | `true` when no order was created because the MagentoOrderNumber or RequestId was already used; SalesId is the existing order |
| RequestId, MagentoOrderNumber | The request key (sent or generated) and the Magento order number on the order |
| CourierCode | The courier on the order |
| DeliveryName, DeliveryAddress, DeliveryPostalAddressRecId | The delivery address on the order |
| SalesId | Sales order number (SO-...) |
| Company, CustomerAccount, CustomerName, CurrencyCode | As saved on the order |
| SalesStatus, DocumentStatus | e.g. `Backorder` / `None` when open, `Invoiced` / `Invoice` when invoiced |
| DeliveryDate, Site, Warehouse, StoreCode, CustomerReference, PurchaseOrder | As saved on the order |
| OrderChannel, OrderType, SourceStoreCode, FulfillmentStoreCode, CreatedByUser | As saved on the order; empty when not sent |
| FinancialDimensions | `Name=Value` pairs separated by `; ` |
| LinesAmount, DiscountAmount, TaxAmount, OrderTotal | Order totals |
| PricesIncludeTax | Whether prices include VAT, from the customer: `true` for customers made by the customer API |
| LineCount, Lines[] | One entry per line, below |
| Invoice | `null` unless invoiced |
| Payment | `null` unless a payment was sent |

| Line field | Meaning |
|---|---|
| LineNum, ItemId, ProductName, Quantity, Unit | The line |
| SalesPrice, LineDiscount, LineAmount | Amounts |
| Site, Warehouse, Location | Where it ships from |
| SerialNumbers | The serial numbers picked; empty when none were sent |
| InventTransId | Lot ID, the unique id of the line |
| FinancialDimensions | The product's dimensions plus those of the order |

| Invoice / Payment field | Meaning |
|---|---|
| Invoice: InvoiceId, InvoiceDate, InvoiceAmount, TaxAmount, Voucher | The posted invoice |
| Payment: JournalNum, JournalName, Voucher | The payment journal |
| Payment: PaymentDate, Amount, CurrencyCode, BankAccount, MethodOfPayment, PaymentReference | The payment line |
| Payment: Posted | Whether the journal is posted |
| Payment: Settled | Whether it is settled against the invoice |

## Rules

- SalesPrice includes VAT: a 550 EGP order is invoiced at 550, of which 67.54 is VAT (14%). This comes from the customer setting Prices include sales tax, which the customer API sets to Yes.
- Any failure rolls back the whole request: order, invoice and payment.
- Dimensions: the order takes the store mapping's, then the customer's. A line takes the released product's, then the order's.
- Channel, order type and stores (2026-12-24): shown read-only on the sales order (General > Order source) and as columns in All sales orders. When they are sent, StoreCode is not used, and a Site or Warehouse that is not the fulfillment store's is refused. Requests with only StoreCode work as before and leave the fields empty.
- Agreed use of PostingOption: `Open` for home delivery; `Invoice` for both pickup types, which Magento sends once the customer has the products. D365 does not check this. An `Invoice` order needs SerialNumbers for serial-tracked items, available in the fulfillment store. It gets no packing slip, so no order picked notification is sent.
- Every store used in SourceStoreCode or FulfillmentStoreCode needs an active row in Etisal integrations > Setup > Store mapping, with its warehouse, default location and dimensions.
- Serial numbers must be available in the line's warehouse. An open order without them waits for the storekeeper to enter them at picking or packing.
- Duplicates: a MagentoOrderNumber already on an order in the company (or a RequestId already processed) returns that order with Status `Existing` and IsDuplicate `true`; nothing new is created. A second call while the first is still running (under 2 minutes) gets an error asking to retry. Without MagentoOrderNumber or RequestId nothing blocks duplicates.
- Shipping address: saved natively as a postal address of the customer (Customers > Addresses). An address with the same street, building number, district, city, zip code and country is reused, not created again. It is added without purpose and not primary, so the customer's default addresses don't change. The order header and its lines get it as delivery address.
- Every call is logged in the API request log (Etisal integrations > Inquiries > API request log): request and response JSON, status, order created, error text, times. Failed calls are logged even though the order is rolled back. Clean up old rows with Etisal integrations > Periodic tasks > Clean up API request log (defaults: 90 days, failed calls 180 days).
- Invoices need Branch, Channel, Brand, Category and Customer dimensions (account rules of erc): send a StoreCode, and give each product a Brand and Category. Government and Region are optional.

## Set up the payment mapping

1. In company erc open Etisal integrations > Setup > Payment method mapping. Direct link: `https://usnconeboxax1aos.cloud.onebox.dynamics.com/?cmp=erc&mi=ETISPaymentMethodMapping`
2. Select New and enter the Magento payment method exactly as it is sent in `PaymentMethod`.
3. Optional: a store code, to use this row for one store only. Leave it empty for all stores.
4. Choose the payment journal name (erc has only CPHO), the bank account and, optionally, the method of payment.
5. Turn on Active. Turn on Auto-post only if payments should post without review.

`CASH` is there as a demo, with CPHO and MISR-POS.

## Security

| Object | Name |
|---|---|
| Privilege to call the service | `ETISSalesOrderCreateService` (in no duty or role yet; a system administrator can call it) |
| Privilege to edit / view the mapping | `ETISPaymentMethodMappingMaintain`, `ETISPaymentMethodMappingView` |
| Duty | `ETISPaymentMethodMappingMaintain` |
| Role that has the duty | `CustInvoiceAccountsReceivableManager` (Accounts receivable manager) |




