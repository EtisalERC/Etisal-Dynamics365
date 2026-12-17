# Etisal Store Portal

A Razor Pages web app where store staff sign in with a user name and password kept in D365,
see their warehouses, create and ship transfer orders with scanned serial numbers,
receive incoming transfers in full (or report missing serial numbers), and look up stock
and serial numbers. D365 Finance and Operations (company `erc`) is the only data store.

```
Browser ──> Store Portal (IIS, .NET 10) ──HTTPS + Entra token──> D365 service group ETISStorePortalServices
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
4. Create a folder for the cookie keys, for example `C:\inetpub\StorePortalKeys`, and give the app
   pool identity (`IIS AppPool\StorePortal`) modify rights on it.
5. Give the settings to the app. Keep the secret out of `appsettings.json`: set it as environment
   variables of the site in IIS Configuration Editor
   (`system.webServer/aspNetCore` > `environmentVariables`), which IIS writes into `web.config`:

   | Variable | Value |
   |---|---|
   | `D365__BaseUrl` | `https://<environment>.operations.dynamics.com` |
   | `D365__TenantId` | Entra tenant ID |
   | `D365__ClientId` | app registration client ID |
   | `D365__ClientSecret` | app registration secret |
   | `D365__Company` | `erc` |
   | `Portal__DataProtectionKeysPath` | `C:\inetpub\StorePortalKeys` |

6. Browse to the site and sign in with a portal user.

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

## 4. Develop

Open `Apps/StorePortal/StorePortal.sln` in Visual Studio (its own solution, separate from the D365 one)
and press F5. Put the D365 connection in user secrets (right-click the project > Manage User Secrets):

```json
{ "D365": { "BaseUrl": "https://<environment>", "TenantId": "...", "ClientId": "...", "ClientSecret": "..." } }
```

The app targets .NET 10 (LTS) for production. Visual Studio 2022 ships only the .NET 9 SDK, so with that
SDK the project builds for .NET 9 automatically (fine for development; .NET 9 is out of support, so do not
deploy that build). Publish for IIS with the .NET 10 SDK (or Visual Studio 2026), which builds for .NET 10.
To force a target: `dotnet build -p:PortalTargetFramework=net10.0`.

The D365 side is tested by `ETISStorePortalTest` in the `ETIS_CustomizationsTest` model
(sign-in, lockout, password change, stock and serials, create + ship with serials,
partial receipt with a missing serial, full receipt that resolves it, logout).
