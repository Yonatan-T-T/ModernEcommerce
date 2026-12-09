# Deploying the API to Azure App Service (Free F1)

Test setup: **frontend on Vercel**, **API + SQLite database on one Azure App Service (Windows, Free F1)**.

The database is a single SQLite file stored in `D:\home\data\luminabeauty.db` on the App Service.
That folder is persistent storage and is not touched by deployments, so data survives restarts and redeploys.

## 1. Create the App Service (Azure portal)

1. Sign in at <https://portal.azure.com> (a card is required to sign up, even for free resources).
2. **Create a resource → Web App**, then fill in:
   - **Resource group:** new, e.g. `lumina-test`
   - **Name:** e.g. `lumina-api-test`. The final address is shown afterwards on **Overview → Default domain**; newer apps get a random suffix and the region in it.
   - **Publish:** Code
   - **Runtime stack:** any .NET version offered (the package carries its own runtime, so this choice doesn't matter)
   - **Operating System:** **Windows**
   - **Region:** close to your users (e.g. West Europe or South Africa North)
   - **Pricing plan:** create a new plan and select **Free F1**
3. **Review + create → Create**, then **Go to resource**.
4. **Settings → Configuration → General settings:** set **Platform = 32 Bit** and **HTTPS Only = On**, then **Save**.
   The package is built 32-bit by default. If the app runs 64-bit, the API fails with
   *HTTP Error 500.32 - ANCM Failed to Load dll*. (Alternatively keep 64 Bit and build with `-Runtime win-x64`.)

## 2. Add the app settings

Go to **Settings → Environment variables → App settings** and add each row (**+ Add**), then **Apply**:

| Name | Value |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__DefaultConnection` | `Data Source=D:\home\data\luminabeauty.db` |
| `JwtSettings__Secret` | a long random string (see below) |
| `Cors__AllowedOrigins__0` | your Vercel address, e.g. `https://lumina.vercel.app`, with **no trailing slash** |
| `AiSettings__ApiKey` | your Gemini API key |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | `true` |
| `Seed__DemoData` | `true` (demo catalog + demo accounts), or leave it out (see below) |

Generate the JWT secret in PowerShell:

```powershell
$b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)
```

Notes:
- **More frontend addresses** (e.g. a custom domain): add `Cors__AllowedOrigins__1`, `__2`, and so on. Vercel *preview* deployments have their own addresses and will be blocked unless you add them too.
- **`ASPNETCORE_FORWARDEDHEADERS_ENABLED`** makes the API see each visitor's real IP address. Without it, the login and request limits could treat all visitors as one.
- **Demo data vs. your own admin:**
  - `Seed__DemoData=true` creates the sample products and the demo accounts listed in the main README. Anyone who knows those passwords can sign in, including as admin. Use this only while testing with people you trust, and change the demo passwords if the repo is public.
  - Instead, you can leave `Seed__DemoData` out and set `Seed__BootstrapAdminEmail` and `Seed__BootstrapAdminPassword`. That creates one admin on first start with an empty catalog. Delete the password setting after the first start.

## 3. Build and upload the API

1. On your PC, from the repository root:
   ```powershell
   powershell -ExecutionPolicy Bypass -File deploy\azure\publish-backend.ps1
   ```
   This creates `deploy\out\backend.zip` (about 45 MB).
2. Find your app's address: in the portal, **Overview → Default domain**. Newer apps get a unique address
   with a random part and the region, e.g. `lumina-api-test-audcembaa9cjd8gs.westus3-01.azurewebsites.net`,
   not just `<name>.azurewebsites.net`. Use that exact address everywhere below as `<domain>`.
3. Open the deployment tools: **Development Tools → Advanced Tools → Go**. This opens Kudu in a new tab at
   the right address, `https://<app part>.scm.<region part>.azurewebsites.net`.
   Add `/ZipDeployUI` to the end of that tab's address and press Enter.
4. Drag `backend.zip` onto the file list and wait until the upload and extraction finish.
5. Open `https://<domain>/api/health`. The first request can take 20–60 seconds while the app starts, then you should see `{"status":"ok",...}`.
6. To check the data, open `https://<domain>/api/products?pageSize=3`.

Alternative to steps 3 and 4, using the Azure CLI (the resource group name is shown on **Overview**):

```powershell
az webapp deploy --resource-group <resource group> --name <name> --src-path deploy\out\backend.zip --type zip
```

## 4. Point the Vercel frontend at the API

1. In Vercel, open **Project → Settings → Environment Variables** and add
   `VITE_API_BASE_URL` = `https://<domain>` (the Default domain from Overview; no trailing slash, no `/api`)
   for **Production** (and Preview if you use it).
2. Check that **Settings → Build and Deployment → Root Directory** is `frontend`, so `frontend/vercel.json` is used. That file makes page refreshes on routes like `/admin/products` work.
3. Push the frontend changes and **redeploy**. Vite bakes environment variables in at build time, so an existing deployment won't pick up the new variable.
4. Open the site and check that products load, you can sign in, and the admin pages work.

## Updating the API later

Run the publish script again and upload the new `backend.zip` the same way. The database in `D:\home\data` is kept.

## Backing up the database

In the portal, open **Development Tools → Advanced Tools → Go** → **Debug console → CMD** → `D:\home\data`, then download `luminabeauty.db`.
For a consistent copy, first **Stop** the app in the portal, download, then **Start** it again.
The Free plan has no automatic backups.

## Free F1 limits

- 60 CPU minutes per day, 1 GB of storage and 1 GB of memory, and the app is 32-bit only.
- The app sleeps after about 20 minutes without traffic. The next request wakes it, which takes a while, and the frontend may show a timeout once. Retrying works.
- No custom domain with HTTPS. Fine for testing, but move to a paid plan or a VPS for a real store.

## Troubleshooting

| Symptom | Likely cause |
|---|---|
| `HTTP Error 500.32 - ANCM Failed to Load dll` | 32/64-bit mismatch: set **Configuration → General settings → Platform = 32 Bit**, or rebuild with `-Runtime win-x64`. |
| `No route registered for '/api/...'` | You opened the `.scm.` (deployment tools) address. Use the app's Default domain instead. |
| `HTTP Error 500.30` / app won't start | A missing or short `JwtSettings__Secret`: outside Development the API refuses to start without one. Check **Monitoring → Log stream**. |
| Browser console: *blocked by CORS policy* | `Cors__AllowedOrigins__0` doesn't exactly match the site address (`https`, no trailing slash). |
| Frontend still calls `/api` on Vercel | `VITE_API_BASE_URL` wasn't set before the last build. Redeploy. |
| "Request timed out" on first visit | The app was asleep and is starting. Open `/api/health` first or retry. |
| AI description / assistant says unavailable | `AiSettings__ApiKey` missing or invalid. |
