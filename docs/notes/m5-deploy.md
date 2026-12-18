# M5: Deploy and pipeline

**Goal:** live on Azure, and a push to GitHub deploys automatically.
**Finished:** December 17, 2026

## What I did

1. Added a CI workflow that builds and tests the .NET solution and lints and builds the dashboard on every push and pull request (#65).
2. Created an Azure account with a $10 monthly budget alert (#58).
3. Created the Azure SQL database, ran the existing EF Core migrations against it from my PC, and turned on EF Core's retry for brief connection drops (#60).
4. Deployed the API to App Service on Linux, with its secrets in App Service settings (#62).
5. Deployed the dashboard to Static Web Apps, and added a CORS rule so the API answers it (#63).
6. Added a deploy workflow: every merge to `main` tests and deploys both, signing in to Azure without a stored password (#67).
7. Pointed the bridge on my PC at the live API (#69).
8. Added the live demo link and a screenshot to the README (#71).

## How it works now

```
My PC (the "office server")               Azure, resource group rg-erpsync
  Stand-in ERP (Docker SQL)
  Bridge --- signed HTTPS POST --------->  API: App Service, Linux, Free F1 (West US 3)
                                             |  EF Core, retry on transient errors
                                             v
                                           Azure SQL: Basic 5 DTU (Central US)
                                             ^
Visitor's browser                            |
  Dashboard page  <--- Static Web Apps ------+  page calls the API directly; the API allows it with CORS
                       Free plan

GitHub Actions
  ci.yml      every push and PR: dotnet build + test, npm lint + build
  deploy.yml  every merge to main: test, publish, deploy API; build, deploy dashboard
```

## What it costs

About $5 a month, all of it the database. The API (F1), the dashboard (Static Web Apps Free) and GitHub Actions (public repo) are free. I picked Basic SQL over the free serverless offer because the bridge talks to the API every 15 seconds, which would keep a serverless database awake and use up its free monthly allowance in two or three days.

## The files, and what each one is for

- **`.github/workflows/ci.yml`**: two jobs side by side on fresh Ubuntu machines. One restores, builds and tests `erp-sync.slnx` with the SDK from `global.json`. The other installs the dashboard with `npm ci`, then lints and builds it. A newer push to the same branch cancels the older run.
- **`.github/workflows/deploy.yml`**: runs on pushes to `main`. The API job runs the tests, `dotnet publish`, zips the output and runs `az webapp deploy --clean true`. The dashboard job lints and builds, then uploads `dashboard/dist` with the Static Web Apps action. Deploys never run at the same time.
- **`src/ErpSync.Api/Program.cs`**: `EnableRetryOnFailure()` on the SQL Server provider, so a brief drop in Azure SQL is retried instead of failing the request. A CORS policy reads `Cors:AllowedOrigins` from config and allows those addresses to make `GET` requests. Locally the list is empty.
- **`dashboard/src/api/client.ts`**: every call goes to `VITE_API_BASE_URL` + `/api/...`. Locally that's empty, so the Vite proxy still handles it.
- **`dashboard/.env.production`**: the API's public address, read only by `npm run build`. Not a secret: everything in a built page is public anyway.

## Where the settings live

| Setting | Where |
|---|---|
| `ConnectionStrings__Cloud`, `Signing__Secret`, `Cors__AllowedOrigins__0` | App Service environment variables (the `__` stands for `:`) |
| Azure sign-in for deploys | An app registration with a federated credential that trusts only this repo's `main` branch, and permission to deploy to the one web app |
| `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `AZURE_STATIC_WEB_APPS_API_TOKEN` | GitHub Actions secrets |
| The bridge's API address, production signing secret, state file | .NET user secrets on my PC |

The production signing secret is different from my local one.

## Proof it works

- **CI:** both jobs passed on Linux on the first run, so the tests don't depend on Windows.
- **Database:** `__EFMigrationsHistory` in Azure SQL lists both migrations.
- **API:** `/health` answers `Healthy`, which means it started with both secrets and reached the database.
- **Dashboard:** loads from Static Web Apps and reads from the API with no CORS errors.
- **Pipeline:** merging #67 ran the Deploy workflow, and both jobs deployed with no commands from me.
- **End to end:** with the bridge and simulator running on my PC, changes show up on the public dashboard within a sync cycle.

## Problems I hit

- **The Azure portal defaults cost money.** The SQL page defaulted to serverless General Purpose (2 vCores), then offered the free serverless offer; the web app page preselected Basic B1 ($13/month) and turned on Application Insights. Reading the cost summary on every page before clicking Create caught all of it.
- **Free F1 quota was 0 in Central US** on a new subscription. West US 3 worked. The API and the database are in different regions, which adds a few milliseconds per request.
- **Getting a connection string into PowerShell without saving it.** `Read-Host` with pasting got an empty value, and the clipboard got overwritten when I copied the next command. Saving the string to a file outside the repo, reading it into a variable, and deleting the file afterwards worked.
- **`Compress-Archive` makes zips Linux can't use.** Windows PowerShell 5.1 writes `\` in the paths inside the zip, and App Service rejected it, then left stray files behind. `tar.exe -a -c -f` makes a proper zip, and `--clean true` cleared out the leftovers.
- **New tools and VS Code's terminal.** After installing the Azure CLI, VS Code's terminals still couldn't find `az` until I reloaded PATH or restarted VS Code completely.
- **Example values copied literally.** I used a placeholder server name and dashboard address from the guide instead of my real ones, and saved `$tenantid` and `$subid` as GitHub secrets instead of their values. The error messages said exactly which value was wrong each time.

## What I learned

- **Configuration is layered.** The same API reads user secrets on my PC and environment variables in Azure without any code change. `__` in a variable name maps to `:` in config.
- **CORS is the browser asking the API for permission,** not a server-side lock. The API answered 200 the whole time; the browser just hid the answer until the API listed the dashboard's address.
- **Deploying without stored passwords is possible.** With OIDC, GitHub issues a short-lived token for each run, and Azure trusts it only for this repo's `main` branch. New repos put the owner and repo IDs in that token's subject.
- **A pipeline is the manual steps written down.** The deploy workflow runs the same publish, zip and `az webapp deploy` I first ran by hand.
- **Linux in CI is a free compatibility check.** The cloud runs Linux and my PC runs Windows; CI on Ubuntu showed early that the code doesn't care.
