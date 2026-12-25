# CODGuard: COD Order Assurance System

Online sellers in Pakistan lose money on fake cash-on-delivery (COD) orders, returned parcels and
riders who mark a parcel "customer refused" without visiting. CODGuard checks orders before dispatch,
scores their risk with clear reasons, records every delivery attempt, and lets customers dispute a
refusal, so honest customers are not blamed for a rider's fake attempt.

University project for CSC-414 Enterprise Application Development, UET Lahore.

![Admin dashboard in dark mode](docs/images/dashboard-dark.jpg)

## How it works

1. An order arrives from the website, WhatsApp, Instagram, Facebook or phone and gets a **risk score** from 0 to 100, with reasons.
2. An **agent** contacts the customer and confirms or cancels it. Three unanswered attempts cancel it automatically.
3. The admin **dispatches** confirmed orders to a rider who covers that area.
4. The **rider** logs each attempt: delivered, refused or rescheduled.
5. If the rider reports a refusal, the **customer** can answer through a private, single-use link or their account. A denied refusal counts against the rider, not the customer.
6. **Reports** show delivery success, return rate (RTO), rider reliability and estimated savings.

## What each role can do

| Role | Main tasks |
|---|---|
| Admin (seller) | Manage areas, products and staff; enter and dispatch orders; view and export reports |
| Agent | Verify the orders assigned to them |
| Rider | Log delivery attempts for the orders assigned to them |
| Customer | Register, order from the catalog, track orders and answer refusal disputes |

## Run it on your computer

You need Windows, the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and SQL Server
LocalDB (included with Visual Studio's data workload and with SQL Server Express).

```powershell
git clone https://github.com/Ahmad-Gulzar3115/COD-Guard.git
cd COD-Guard
dotnet dev-certs https --trust
dotnet run --project src/CODGuard.Web
```

Open **https://localhost:7212**. The first start creates the database and adds about 150 demo orders.

### Demo logins

These accounts hold sample data only and are for local use.

| Role | Email | Password |
|---|---|---|
| Admin | `admin@codguard.test` | `Admin@12345` |
| Agent | `agent1@codguard.test`, `agent2@codguard.test` | `Staff@12345` |
| Rider | `rider1@codguard.test`, `rider2@codguard.test`, `rider3@codguard.test` | `Staff@12345` |
| Customer | `customer@codguard.test` | `Customer@12345` |

### Run the tests

```powershell
dotnet test
```

There are 138 tests. The database tests create and delete their own temporary LocalDB databases.

## Screenshots

| Orders with risk scores | Reports in light mode |
|---|---|
| ![Order list with risk scores and reasons](docs/images/orders-dark.jpg) | ![Report charts in light mode](docs/images/reports-light.jpg) |

| Customer page with a refusal question | Phone layout |
|---|---|
| ![Customer orders page asking about a refusal](docs/images/customer-light.jpg) | <img src="docs/images/dashboard-phone.jpg" alt="Admin dashboard on a phone" width="220"> |

## Built with

- ASP.NET Core 10 MVC, Razor views and Bootstrap 5
- Entity Framework Core 10 with SQL Server
- ASP.NET Core Identity for logins and roles
- Chart.js for charts, QuestPDF for PDF and ClosedXML for Excel exports
- xUnit for tests

```
src/CODGuard.Core            Entities, enums, business rules and service interfaces
src/CODGuard.Infrastructure  Database context, migrations and demo data
src/CODGuard.Services        Business logic
src/CODGuard.Web             Pages, controllers and view models
tests/CODGuard.Tests         Unit and database tests
```

## Security

- Every page is restricted by role, and agents, riders and customers can open only their own orders.
- Accounts lock for 15 minutes after 5 failed logins.
- Riders and the public dispute page see masked phone numbers.
- Dispute links expire after 48 hours and work once. Only a hash of the link's token is stored.

## Limits

- WhatsApp messages are simulated: the system writes the text and a `wa.me` link, and staff send it themselves.
- The app currently runs locally. [DEPLOYMENT.md](DEPLOYMENT.md) has the steps for Azure.
