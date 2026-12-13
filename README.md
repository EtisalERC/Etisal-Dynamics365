# Etisal Dynamics 365 F&O customizations

Source of Etisal's custom X++ models for Dynamics 365 Finance & Operations.

| Folder | Contents |
| --- | --- |
| `Metadata/ETIS_Customizations` | Main model (publisher Etisal, layer usr): customer and sales order APIs, API request log, store/payment/courier mappings, Magento "order picked" outbound, item name and product model fields |
| `Metadata/ETIS_CustomizationsTest` | SysTest classes for the model (dev only, not deployed) |
| `Projects/ETIS_Customizations` | Visual Studio solution and project |
| `Docs` | Integration guides and Postman collections (no secrets) |
| `Scripts` | `Sync-FromPackages.ps1`: copies the latest source from the dev VM into this repo |

## Updating from the dev VM

The models live in `C:\AOSService\PackagesLocalDirectory` on the dev VM. To sync:

```powershell
.\Scripts\Sync-FromPackages.ps1
git add -A
git commit -m "Describe the change"
git push
```

Build output and deployable packages are not stored here. Secrets (client secrets, Magento tokens) are never committed: the Magento secret is kept encrypted in the database.
