# CODGuard: running locally and deploying to Azure

This guide takes CODGuard from a fresh clone to a public HTTPS site on Azure App Service with an
Azure SQL database. You create the Azure resources and sign in yourself; no password ever goes into
the code or into this file.

Portal labels change from time to time; if a button is named slightly differently, look for the
closest match on the same page.

---

## 1. What you need

| Item | Notes |
|---|---|
| Azure subscription | *Azure for Students* works (no credit card, includes credit). |
| .NET 10 SDK | `dotnet --version` should print 10.0.x. The repo pins it in `global.json`. |
| Visual Studio 2022 (17.14 or later) or 2026 | With the *ASP.NET and web development* workload. Only needed for the Visual Studio publish path (section 6A). |
| SQL Server LocalDB | Installed with Visual Studio; used for local runs and for `dotnet test`. |

---

## 2. Run locally

```powershell
dotnet tool restore
dotnet build
dotnet run --project src/CODGuard.Web --launch-profile https
```

Open https://localhost:7212. On first start the app creates the `CODGuard` LocalDB database, applies
the migrations and seeds the demo data (staff, areas, products and about 150 orders over the last 30 days).

Local settings live in `src/CODGuard.Web/appsettings.Development.json` (connection string and demo
passwords). That file is **never published**: the project file excludes it from publish output.

| Account | Role |
|---|---|
| admin@codguard.test | Admin (seller) |
| agent1@codguard.test, agent2@codguard.test | Agents |
| rider1@codguard.test (Usman), rider2@codguard.test (Hamza), rider3@codguard.test (Faisal, Karachi) | Riders |
| customer@codguard.test (Zainab Malik) | Customer |

Passwords: the `Seed` section of `appsettings.Development.json`.

**Reset the demo data** (deletes the local database, including anything you added). **Stop the app first** (Ctrl+C),
run this, then start the app again: it creates and seeds the database only when it starts.

```powershell
dotnet ef database drop --force --project src/CODGuard.Infrastructure --startup-project src/CODGuard.Web
```

**Tests:** `dotnet test` (the database tests create and delete their own temporary LocalDB databases).

---

## 3. Create the Azure SQL database

1. Portal → **Create a resource** → **SQL Database**.
2. **Resource group:** *Create new* → `codguard-rg`.
3. **Database name:** `codguard`.
4. **Server:** *Create new*
   - Server name: something unique, e.g. `codguard-<yourname>` (becomes `codguard-<yourname>.database.windows.net`).
   - Location: a region near Pakistan, e.g. **Central India** or **UAE North**. Use the same region for the Web App.
   - Authentication: **Use SQL authentication**. Choose an admin login (e.g. `codguardadmin`) and a strong password.
     **Store that password in your password manager.** You will type it once, in step 5.
5. If the page offers the **free Azure SQL Database offer**, apply it (serverless, auto-pause when idle).
   Otherwise choose *Serverless* or *Basic* for the lowest cost.
6. **Networking** tab:
   - Connectivity method: **Public endpoint**.
   - **Allow Azure services and resources to access this server: Yes** (lets the Web App connect).
   - Add current client IP address: optional (only needed to use SQL tools from your own PC).
7. **Review + create** → **Create**. Wait for "Your deployment is complete".

You do **not** need to create tables: the app applies its migrations itself on first start.

---

## 4. Create the Web App

1. Portal → **Create a resource** → **Web App**.
2. Resource group: `codguard-rg`.
3. **Name:** unique, e.g. `codguard-<yourname>` → the site becomes `https://codguard-<yourname>.azurewebsites.net`.
4. **Publish:** Code. **Runtime stack:** **.NET 10 (LTS)**. **Operating system: Windows**.
5. **Region:** the same as the database.
6. **Pricing plan:** **Free F1** is enough for the demo; **Basic B1** if you want *Always On* (see section 9).
7. **Review + create** → **Create**.
8. Open the new Web App → **Settings → Configuration** (General settings):
   - **HTTPS Only: On**.
   - Minimum TLS version: 1.2 (default).

---

## 5. Connection string and app settings

### Connection string
1. Open the SQL database → **Connection strings** → copy the **ADO.NET (SQL authentication)** string. It looks like:
   ```
   Server=tcp:codguard-<yourname>.database.windows.net,1433;Initial Catalog=codguard;Persist Security Info=False;User ID=codguardadmin;Password={your_password};MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=False;Connection Timeout=30;
   ```
2. Replace `{your_password}` with your SQL admin password **yourself**, and change `Connection Timeout=30`
   to `Connection Timeout=60` (a paused free database can take up to a minute to wake up).
3. Web App → **Settings → Environment variables → Connection strings** → **Add**:

   | Name | Value | Type |
   |---|---|---|
   | `DefaultConnection` | the edited string | SQLAzure |

### App settings
Web App → **Settings → Environment variables → App settings** → add:

| Name | Value | Why |
|---|---|---|
| `Seed__AdminPassword` | a new strong password | Demo admin account on the live site |
| `Seed__StaffPassword` | a new strong password | All agent and rider accounts |
| `Seed__CustomerPassword` | a new strong password | Demo customer account |
| `Dispute__PublicBaseUrl` | `https://codguard-<yourname>.azurewebsites.net` | Optional: base of dispute links (default: the site's own address) |

Each seed password must meet the app's policy: **at least 8 characters with an upper-case letter,
a lower-case letter, a digit and a symbol**. A weak one stops the first start (section 10).

Click **Apply** and confirm. Already set for you, no action needed:
- `ASPNETCORE_ENVIRONMENT` defaults to **Production** on App Service (friendly error pages, HSTS).
- `Hosting:BehindProxy = true` comes from `appsettings.Production.json`, so the dispute-page rate
  limit counts each visitor separately behind Azure's front ends.

---

## 6. Publish

### 6A. From Visual Studio (recommended)
1. Open `CODGuard.sln`. In Solution Explorer right-click **CODGuard.Web** → **Publish…**
2. **Target:** Azure → **Specific target:** Azure App Service (Windows) → Next.
3. Sign in with your Azure account if asked, pick your subscription, expand `codguard-rg`, select the Web App → Next.
4. **Deployment type:** *Publish (generates pubxml file)* → Finish.
5. If Visual Studio lists *Service Dependencies* (SQL Server Database), you can ignore them:
   the connection string is already in the Web App's settings.
6. Settings (pencil icon): **Configuration** Release, **Target framework** net10.0,
   **Deployment mode** Framework-dependent. Leave *Apply migrations on publish* **unticked**: the app migrates itself.
7. Click **Publish**. When it finishes, Visual Studio opens the site.

The generated `*.pubxml` files are git-ignored; nothing secret ends up in the repo.

### 6B. From the command line (alternative)
```powershell
dotnet publish src/CODGuard.Web -c Release -o publish
Compress-Archive -Path publish\* -DestinationPath codguard.zip -Force
```
Then open `https://codguard-<yourname>.scm.azurewebsites.net/ZipDeployUI` (signed in to the portal)
and drag `codguard.zip` onto the page. With the Azure CLI installed you can use instead:
`az webapp deploy --resource-group codguard-rg --name codguard-<yourname> --src-path codguard.zip --type zip`.

---

## 7. First start

The first request after publishing starts the app, which:
1. connects to Azure SQL (waking it if paused),
2. applies the migrations (creates all tables),
3. creates the four roles and, because the database is empty, seeds the demo staff, areas,
   products and about 150 demo orders.

This takes up to a minute. Then:

| Check | Expected |
|---|---|
| `https://codguard-<yourname>.azurewebsites.net/health` | `Healthy` (app running and database reachable). `Unhealthy` = the app runs but cannot open the database: see section 10. A paused database can cause this for up to a minute. |
| Home page | Landing page with *Log in* / *Create an account* |
| Log in as `admin@codguard.test` (password = your `Seed__AdminPassword`) | Admin dashboard |

The demo data is seeded **once**. Later restarts and re-publishes keep all data. Changing a
`Seed__…` setting afterwards does not change existing passwords.

---

## 8. Live checklist (re-run of the Step 3, 7, 8, 9 and 11 checks)

- [ ] **Step 3, auth:** log in as each role; each lands on its own dashboard. A rider opening `/Admin` gets *Access denied*.
      Five wrong passwords lock an account for 15 minutes. Register a new customer account.
- [ ] **Step 7, verification:** as admin, assign a Pending order to agent1. As agent1, log Unreachable three times on a
      test order: it is cancelled automatically. Confirm another: stock goes down (Admin → Products).
- [ ] **Step 8, dispatch and rider:** dispatch a Confirmed order to a rider who covers its area; a rider from another
      area is refused. As that rider, the phone shows as `03XX-XXX####` and only their own parcels are listed.
- [ ] **Step 9, disputes:** as the rider, mark a parcel *Refused*. As admin, Dashboard → *Send dispute link*, open the
      link **on your phone**: masked phone, two buttons. Answer *No, the rider never came*; the link then says it is used.
      Rider reliability on the Staff page drops.
- [ ] **Step 11, reports:** Admin → Reports: tiles, four charts, the Riders/Agents/Areas tabs and filters. Export PDF and Excel.
- [ ] **Security:** `http://` redirects to `https://`; an unknown URL shows the friendly *Page not found* page.

---

## 9. Free tier notes

- **F1 sleeps when idle** (about 20 minutes without requests). The next visit takes a few seconds to wake it.
- The background job that expires unanswered disputes and returns overdue parcels runs **only while the app is
  awake**. On F1 it catches up on the next visit; an expired dispute link is also detected when it is opened.
  For an always-running job use **B1** and turn on **Configuration → General settings → Always On**.
- F1 has a daily CPU quota (60 minutes). If the site shows *quota exceeded*, it resets the next day.
- The free database auto-pauses when idle; the first request afterwards can take up to a minute.

---

## 10. Troubleshooting

### Seeing the app's own log messages
App Service on Windows keeps the app's console output off by default. To see why a start failed:
1. Web App → **Development Tools → Advanced Tools (Kudu)** → Go → **Debug console → CMD**.
2. Open `site\wwwroot\web.config` (pencil icon), set `stdoutLogEnabled="true"` and
   `stdoutLogFile="\\?\%home%\LogFiles\stdout"`, save.
3. Reload the site, then open `LogFiles\stdout_*.log` in Kudu. The startup lines read
   `Database reachable…`, `Migrations applied…`, `Demo data seeded…`; the last line before the error shows which stage failed.
4. **Set `stdoutLogEnabled` back to `false` afterwards** (the file grows without limit). Re-publishing also resets it.

Also useful: Web App → **Diagnose and solve problems** → *Application Event Logs* (shows startup exceptions).

### HTTP Error 500.30 – ASP.NET Core app failed to start
The app throws during startup. Usual causes, in order:

| Cause | Message in the log | Fix |
|---|---|---|
| No connection string | `Connection string 'DefaultConnection' is missing` | Section 5: name exactly `DefaultConnection`. |
| Wrong password in the connection string | `Login failed for user` | Re-type it in the connection string (section 5). |
| SQL firewall | `Cannot open server … requested by the login. Client with IP address … is not allowed` (error 40615) | SQL server → **Networking** → *Allow Azure services and resources to access this server* = Yes. |
| Database still waking up | error 40613 *Database … is not currently available* | Wait a minute and reload; check `Connection Timeout=60`. The app retries automatically. |
| Seed passwords missing | `Seed passwords are missing` | Add the three `Seed__…` app settings (empty database only). |
| Seed password too weak | `Could not seed admin@codguard.test: Passwords must have…` | Use a password that meets the policy in section 5. |
| .NET 10 runtime not available | `The framework 'Microsoft.AspNetCore.App', version '10.0.x' was not found` | Runtime stack .NET 10 in **Configuration**, or publish **Self-contained** `win-x64` (section 6A, step 6). |

After fixing a setting, **Apply** restarts the app automatically.

### Migrations
- The app applies pending migrations on every start; you never run `dotnet ef database update` against Azure.
- To confirm: SQL database → **Query editor** (sign in with the SQL admin) →
  `SELECT * FROM __EFMigrationsHistory` lists `20261218151032_InitialCreate`.
  (The query editor needs your client IP allowed on the server's Networking page.)
- A future model change: add a migration locally (`dotnet ef migrations add <Name> …`), publish, and the next start applies it.

### Other symptoms
| Symptom | Fix |
|---|---|
| Dispute links point to the wrong address | Set `Dispute__PublicBaseUrl` to the site's https address. |
| Everyone gets *Too many requests* on dispute links | `Hosting:BehindProxy` must be `true` in Production (it is, in `appsettings.Production.json`). |
| Logged out after every restart | Should not happen: App Service keeps the Data Protection keys in `%HOME%\ASP.NET\DataProtection-Keys`. |
| Charts missing | Hard-refresh the page (Ctrl+F5); check the browser console. |

---

## 11. Costs and cleanup

The free database offer and F1 plan cost nothing; B1 and non-free databases are billed hourly.
When grading is over, delete everything in one step: Portal → **Resource groups** → `codguard-rg` →
**Delete resource group** (type the name to confirm). This removes the Web App, the SQL server and the database.

---

## 12. Design notes (for the viva)

- **Secrets outside the code:** the connection string and seed passwords exist only in App Service settings
  (encrypted at rest by Azure, injected as environment variables). `appsettings.json` ships with empty values,
  and `appsettings.Development.json` is excluded from publish.
- **Same build everywhere:** environment-specific behaviour comes from configuration (`ASPNETCORE_ENVIRONMENT`,
  `appsettings.Production.json`, App Service settings), not from code branches.
- **Migrate at startup:** the database is always at the schema the running code expects, with no manual step.
  EF Core takes a migration lock, so two instances starting together cannot both migrate.
- **Seed only when empty:** redeploying never duplicates or overwrites real data.
- **Resilience:** EF Core's SQL Server retry policy (`EnableRetryOnFailure`) and a 60-second connection timeout
  absorb Azure SQL's transient errors and auto-pause wake-up.
- **HTTPS end to end:** HTTPS Only on App Service, HSTS for a year, secure-only cookies; the app reads the visitor's
  real IP and scheme from Azure's forwarded headers (`Hosting:BehindProxy`).
- **Health endpoint:** `/health` answers `Healthy` only when the app runs and can open its database, otherwise 503
  `Unhealthy`. It needs no sign-in and reveals no details; the reason is written to the log.
