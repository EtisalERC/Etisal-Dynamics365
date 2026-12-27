# Etisal Store Portal

A Razor Pages web app where store staff sign in with a user name and password kept in D365,
see their warehouses, create and ship transfer orders with scanned serial numbers,
receive incoming transfers in full (or report missing serial numbers), and look up stock
and serial numbers. D365 Finance and Operations (company `erc`) is the only data store.

```
Browser â”€â”€> Store Portal (IIS, .NET 10) â”€â”€HTTPS + Entra tokenâ”€â”€> D365 service group ETISStorePortalServices
```

The app signs in to D365 as itself (Entra app registration, client credentials).
The store user is identified by the session token D365 returns at sign-in; D365 checks the
password (PBKDF2, never stored in plain text), the warehouses the user is assigned to, and
locks the account after repeated wrong passwords. The browser only holds an encrypted cookie.

## 1. Set up D365 (once per environment)

1. Deploy the `ETIS_Customizations` package (store portal objects are in it) and run DB sync.
2. **Etisal integrations > Store portal > Store portal parameters**: check the transit warehouse
   (default `TRANSIT`), session minutes, lockout rules and minimum password length,
   then press **Set up transit warehouse**. It:
   - creates the transit warehouse and a location in it, set as its default location;
   - sets that transit warehouse on every warehouse that has none;
   - sets the default receipt and issue location on every warehouse that has exactly one location
     (D365 needs a location to ship and receive items whose storage group tracks locations).

   Warehouses with several locations need their default receipt and issue locations set by hand
   (Warehouse management > Setup > Warehouse > Warehouses).
3. **Etisal integrations > Store portal > Store portal users**: create a user per store person, set a first
   password (the user must change it at first sign-in) and assign one or more warehouses.
   **Unlock** clears a lockout.
4. **Etisal integrations > Store portal > Store portal transfer issues** lists serial numbers or quantities a
   store reported missing at receipt. They stay in transit; receiving them later resolves the
   issue automatically, or the D365 team resolves it here.

### App registration for the portal

1. In Microsoft Entra ID, register an app (for example `Etisal Store Portal`) and create a client secret.
2. In D365, **System administration > Setup > Microsoft Entra applications**: add the app's client ID,
   linked to a D365 user that has the role **Store portal API** (`ETISStorePortalIntegration`).
   That role can only call the store portal service.

## 2. Install on the IIS server

Requirements: Windows Server with IIS, and the **ASP.NET Core 10 Hosting Bundle**
(from https://dotnet.microsoft.com/download/dotnet/10.0). The server needs HTTPS access to the
D365 URL and to `login.microsoftonline.com`.

Build and publish on a machine with the .NET 10 SDK:

```powershell
dotnet publish Apps/StorePortal/StorePortal.csproj -c Release -o C:\Publish\StorePortal
```

On the IIS server:

1. Copy the publish folder to, for example, `C:\inetpub\StorePortal`.
2. Create an application pool **StorePortal** with *.NET CLR version = No Managed Code*.
3. Create a website (or an application under an existing site) pointing to that folder,
   using the pool, with an HTTPS binding and a certificate. Use HTTPS: passwords go through this site.
4. Give the app pool identity (`IIS AppPool\StorePortal`) **modify** rights on the site's `App_Data` folder
   (create it if missing), or set `Portal__DataPath` to another folder and give rights there.
   The portal keeps its administrator account, the D365 environments and its encryption keys there.
   Back this folder up: without its `keys`, saved secrets must be entered again.
5. Browse to `https://<site>/Admin`. The first time, the portal asks for a one-time **setup code**: open
   `App_Data\admin-setup-code.txt` on the server, enter the code, and choose the administrator user name
   and password. The code file is then deleted. (A new server gets a new code.)
6. On **Environments**, add each D365 environment (for example Dev, UAT, Production) with its address,
   company, tenant ID, client ID and client secret, press **Save and test connection**, then **Activate**
   the one this server should use. Tick *This is production* only for production.
7. Browse to the site and sign in with a portal user.

## Portal administration (`/Admin`)

- The administrator account belongs to the portal itself, not to D365, so it works with any environment and
  before D365 is connected. It is locked for 15 minutes after 5 wrong passwords.
- Client secrets are stored encrypted (ASP.NET Core data protection, keys protected with Windows DPAPI for
  this machine) and are never shown again; leave the secret empty when changing an environment to keep it.
- Only one environment is active at a time. Store users cannot see or change it. Every page shows a yellow
  **TEST ENVIRONMENT** bar unless the active environment is marked as production, and a red bar when the
  portal is not connected.
- Switching environment (or changing the active one's address or company) signs out every store user,
  so nobody keeps posting to the previous D365.
- **Test connection** checks the whole path: Microsoft sign-in accepts the app, and D365 answers the store
  portal service. Its message says what to fix (wrong secret, app not added in D365, missing role, package not deployed).
- The look follows the Etisal Brand Guidelines 2026: Dark Blue and Blue with Turquoise, Grey and Yellow accents,
  the logo and "e" icon in `wwwroot/img`, and the Archivo / Alexandria fonts loaded from Google Fonts (browsers without
  internet access fall back to Segoe UI).
- Without an active environment the portal falls back to the `D365` section of appsettings, environment
  variables (`D365__BaseUrl`, `D365__TenantId`, `D365__ClientId`, `D365__ClientSecret`, `D365__Company`)
  or user secrets.

Other settings (`appsettings.json`): `Portal:Title`, `Portal:SessionMinutes` (cookie lifetime;
D365 has its own session timeout in the parameters), `D365:TimeoutSeconds`.

## 3. Pages

| Page | What it does |
|---|---|
| Sign in / Change password | D365 checks the password; first sign-in forces a new password. |
| My warehouses | Per assigned warehouse: transfers to receive, to ship, sent and in transit, missing reports. |
| Incoming / Outgoing | Transfer orders to or from the user's warehouses, by status. |
| Transfer | Lines with shipped, in-transit and received serial numbers; **Ship** (scan the serials; the count is checked) and **Receive everything**, or receive only what arrived (tick serials by scanning, count other items) and report the rest missing with a note. |
| New transfer | From one of the user's warehouses to any warehouse; scan serials per line; ship now or later. Created and shipped in one D365 transaction, so nothing is saved if a serial is wrong. |
| Stock | On hand, reserved and available per item; serial numbers behind the quantity. |
| Sales manager | Only for portal users with *Sales manager reports* in D365. Sales, open orders, payment methods (collected and owed), cash with couriers, stock, transfers, returns and best sellers of the user's warehouses; each number opens its report, with an Excel download. D365 checks the permission and the warehouses on every call (`getManagerReport`). |

## 4. Develop

Open `Apps/StorePortal/StorePortal.sln` in Visual Studio (its own solution, separate from the D365 one)
and press F5, then open `/Admin` to create the administrator (setup code in `Apps/StorePortal/App_Data/admin-setup-code.txt`)
and add the D365 environments. `App_Data` is ignored by git and never published.

The app targets .NET 10 (LTS) for production. Visual Studio 2022 ships only the .NET 9 SDK, so with that
SDK the project builds for .NET 9 automatically (fine for development; .NET 9 is out of support, so do not
deploy that build). Publish for IIS with the .NET 10 SDK (or Visual Studio 2026), which builds for .NET 10.
To force a target: `dotnet build -p:PortalTargetFramework=net10.0`.

The D365 side is tested by `ETISStorePortalTest` in the `ETIS_CustomizationsTest` model
(sign-in, lockout, password change, stock and serials, create + ship with serials,
partial receipt with a missing serial, full receipt that resolves it, logout).
