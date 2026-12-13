# Customer find-or-create API (ETIS_Customizations)

## Endpoint

```
POST https://<environment-url>/api/services/ETISCustomerServices/ETISCustomerService/findOrCreateCustomer
Content-Type: application/json
Authorization: Bearer <Entra access token>
```

Dev box: `https://usnconeboxax1aos.cloud.onebox.dynamics.com/api/services/ETISCustomerServices/ETISCustomerService/findOrCreateCustomer`

The body wraps the request in `_request` (the parameter name of the service method).

## What it does

1. Normalises the phone to the national number (digits only, `+20` / `0020` / leading zeros removed), so `+20 100 000 0001`, `00201000000001` and `01000000001` are the same number.
2. Looks for customers in the company whose party has a Phone contact (`LogisticsElectronicAddress`, Type = Phone) with that number. Exact match first, then a match on numbers stored with spaces or dashes.
3. Found: returns the customer (`Status = Found`, `IsNewCustomer = false`). If several customers share the number, the lowest account is returned and `MatchedAccounts` lists all of them.
4. Not found: creates the customer through the standard **CustCustomerV3Entity** (same defaulting, number sequence and validation as the Customers V3 entity) and returns it (`Status = Created`, `IsNewCustomer = true`).
5. Errors come back as HTTP 200 with `Success = false`, `Status = Error` and the reason in `Message`.

## Request fields

| Field | Required | Default / notes |
|---|---|---|
| Phone | Yes | Any format. Stored on new customers as `0` + national number (e.g. `01097376323`), the format existing customers use; flagged as mobile when it is an Egyptian mobile number or `IsMobilePhone` is true. |
| Company | No | Caller's default company (Admin: `erc`). |
| Name | Yes for organisations | Organisation name. |
| PartyType | No | `Organization` (as all existing customers), or `Person` when only FirstName/LastName are sent. |
| FirstName, MiddleName, LastName | Yes for persons | |
| SearchName | No | Search name (NameAlias). |
| Email | No | Primary email. |
| CustomerGroup | No | `CUST-B2C`. |
| Currency | No | Company accounting currency (`EGP`). |
| LanguageId | No | Company language. |
| Street, City, State, ZipCode, CountryRegionId | No | Primary address, only created if any field is sent. Country defaults to the company's country (`EGY`). |
| SalesTaxGroup | No | `SVAT-14%`. |
| (not a field) | | Prices include sales tax is always set to Yes on new customers. |
| PaymentTerms | No | |
| IsMobilePhone | No | false. |

Only `Phone` is used when the customer already exists; the other fields are ignored.

## Samples (real output from the dev box, company erc)

### Existing customer

Request:
```json
{ "_request": { "Phone": "+20 100 000 0001", "Company": "erc", "Name": "Should not be created" } }
```
Response:
```json
{"Success":true,"Status":"Found","IsNewCustomer":false,"Message":"Customer found by phone number.",
 "Company":"erc","CustomerAccount":"B2C-04101","PartyNumber":"000004299","PartyType":"Organization",
 "Name":"Amgd 0","CustomerGroup":"CUST-B2C","Currency":"EGP","Phone":"01000000001","Email":"",
 "Address":"EGY","Blocked":"No","CreditLimit":0.0,"MatchCount":1,"MatchedAccounts":["B2C-04101"]}
```

### New customer

Request:
```json
{ "_request": { "Phone": "01097376323", "Company": "erc", "Name": "API Test Customer",
                "Email": "api.test@example.com", "Street": "10 Tahrir Street", "City": "Cairo" } }
```
Response:
```json
{"Success":true,"Status":"Created","IsNewCustomer":true,"Message":"Customer created.",
 "Company":"erc","CustomerAccount":"B2C-86136","PartyNumber":"000060801","PartyType":"Organization",
 "Name":"API Test Customer","CustomerGroup":"CUST-B2C","Currency":"EGP","Phone":"01097376323",
 "Email":"api.test@example.com","Address":"10 Tahrir Street\nCairo \nEGY","Blocked":"No",
 "CreditLimit":0.0,"MatchCount":0,"MatchedAccounts":[]}
```

### Error

```json
{"Success":false,"Status":"Error","Message":"Customer group NO-SUCH-GR does not exist in company erc.", "CustomerAccount":"", ...}
```

## Calling it from outside D365

1. Azure portal > Microsoft Entra ID > App registrations > New registration. Create a client secret (or certificate).
2. In D365: System administration > Setup > Microsoft Entra applications. Add the app's Client ID and map it to a D365 user (a dedicated integration user is better than Admin).
3. Give that user a role containing privilege **ETISCustomerFindOrCreateService** ("Find or create customers by phone (API)") plus customer maintenance rights (for example the Accounts receivable clerk role or a custom duty).
4. Get a token (client credentials):

```
POST https://login.microsoftonline.com/<tenant-id>/oauth2/v2.0/token
grant_type=client_credentials
client_id=<app id>
client_secret=<secret>
scope=https://<environment-url>/.default
```

5. Call the endpoint with `Authorization: Bearer <access_token>`.

PowerShell example:
```powershell
$tok = Invoke-RestMethod -Method Post -Uri "https://login.microsoftonline.com/<tenant-id>/oauth2/v2.0/token" -Body @{ grant_type='client_credentials'; client_id='<app id>'; client_secret='<secret>'; scope='https://usnconeboxax1aos.cloud.onebox.dynamics.com/.default' }
$body = @{ _request = @{ Phone = '01097376323'; Name = 'API Test Customer' } } | ConvertTo-Json
Invoke-RestMethod -Method Post -Uri "https://usnconeboxax1aos.cloud.onebox.dynamics.com/api/services/ETISCustomerServices/ETISCustomerService/findOrCreateCustomer" -Headers @{ Authorization = "Bearer $($tok.access_token)" } -ContentType 'application/json' -Body $body
```

A GET on `/api/services/ETISCustomerServices/ETISCustomerService/findOrCreateCustomer` with the same token returns the operation's input/output schema.

## Objects added

ETIS_Customizations model (refs added: ContactPerson, Currency, Dimensions, Ledger):
- Classes `ETISCustomerService`, `ETISCustomerFindOrCreateRequest`, `ETISCustomerFindOrCreateResponse`
- Service `ETISCustomerService`, service group `ETISCustomerServices` (AutoDeploy)
- Privilege `ETISCustomerFindOrCreateService`

Test model `ETIS_CustomizationsTest` (dev only, do not deploy): `ETISCustomerServiceTest`, `ETISCustomerServiceErrorTest`, 7 tests, all passing.

## Known limits

- Matching is per company and only on phones attached to the customer's own party (not contact persons).
- Two simultaneous calls with the same new number can both create a customer; serialise calls per number on the caller side if that matters.
- The default group (`CUST-B2C`) and the country calling code (`20`) are constants in `ETISCustomerService`.

## Request log and duplicates (added 2026-12-12)

- New optional request fields: `MagentoCustomerId`, `RequestId`, `CorrelationId`. New response fields: `RequestId`, `IsDuplicate`.
- A `MagentoCustomerId` (or `RequestId`) already answered in the company returns the same customer again, with `IsDuplicate` = `true`, even if the phone has changed. Otherwise the phone search works as before.
- Every call is logged in Etisal integrations > Inquiries > API request log (status Success = customer created, Existing = existing customer returned, Error = failed).

