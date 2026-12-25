# CLAUDE.md — CODGuard: COD Order Assurance System

University project for CSC-414 Enterprise Application Development (UET Lahore).
Problem: Pakistani online sellers lose money on fake COD orders, returned parcels (RTO)
and riders' fake "customer refused" updates. CODGuard verifies orders before dispatch,
scores risk with explainable rules, tracks delivery attempts, and lets customers dispute
refusals so riders, not honest customers, are held responsible for fake attempts.

Graded on: Authentication & Authorization, core marking module (verification + delivery
outcomes), Registration & Enrollment (orders/assignments with ownership checks),
Reporting & Analytics, Deployment.

## Stack (do not change)
- ASP.NET Core 10 MVC (net10.0, LTS) + Razor Views + Bootstrap 5 (+ Chart.js)
- C# + EF Core 10 (SQL Server provider); dotnet-ef 10.0.16 as a local tool (dotnet-tools.json,
  run `dotnet tool restore` once); SDK pinned in global.json
- ASP.NET Core Identity (roles: Admin, Agent, Rider, Customer)
- SQL Server LocalDB for development, Azure SQL for deployment
- QuestPDF (PDF export), ClosedXML (Excel export)
- No paid APIs. WhatsApp/SMS are simulated: the system generates the message text and
  link, and the agent copies or opens it manually (wa.me link). Real sending is out of scope.

## Solution layout
```
CODGuard.sln
├── src/CODGuard.Core            Entities, Enums, Interfaces, Options (no dependencies)
├── src/CODGuard.Infrastructure  AppDbContext, Configurations (Fluent API), Migrations, DbSeeder
├── src/CODGuard.Services        Business logic (OrderService, RiskService, VerificationService,
│                                DeliveryService, DisputeService, ReportService, ExportService)
├── src/CODGuard.Web             Areas/Admin, Areas/Agent, Areas/Rider, Areas/Customer,
│                                Controllers, Views, ViewModels
└── tests/CODGuard.Tests         xUnit tests for services
```
References: Web → Services, Infrastructure, Core · Services → Core, Infrastructure · Infrastructure → Core.

## Hard rules
1. ALL database access through EF Core LINQ. NEVER raw SQL
   (no FromSqlRaw, FromSqlInterpolated, ExecuteSqlRaw, ExecuteSqlInterpolated, SqlCommand, Dapper).
2. Controllers never use AppDbContext directly: Controllers → service interfaces (DI) → DbContext.
3. Views bind to ViewModels, never entities.
4. Every POST has [ValidateAntiForgeryToken]. Every controller has [Authorize] with the right role,
   except the public dispute page, which is protected by its token (see R7).
5. Ownership checks on every Agent, Rider and Customer action (R4, R5, R11). Return Forbid() otherwise.
6. Async EF methods everywhere.
7. Connection strings, demo passwords and business settings (courier cost, risk thresholds)
   come from configuration (appsettings / User Secrets / Azure App Settings), never hard-coded.
8. Keep the solution building and running after every step.

## Roles
| Role | Can do |
|---|---|
| Admin (seller) | Manage cities/areas, products, staff (agents, riders, rider areas); enter orders from any source; assign agents and riders; override high-risk dispatch with a note; see all reports |
| Agent | See only orders assigned to them; log verification attempts (Confirmed / Unreachable / Cancelled) |
| Rider | See only orders assigned to them; log delivery attempts (Delivered / Refused / Rescheduled) |
| Customer | Self-register; place orders from the mini catalog; track own orders; answer refusal disputes |

## Domain
Enums:
- OrderSource { Website, WhatsApp, Instagram, Facebook, Phone }
- OrderStatus { Pending = 0, Confirmed = 1, Cancelled = 2, Dispatched = 3, Delivered = 4, Returned = 5 }
- VerificationOutcome { Confirmed = 0, Unreachable = 1, Cancelled = 2 }
- DeliveryOutcome { Delivered = 0, Refused = 1, Rescheduled = 2 }
- DisputeResponse { Pending = 0, CustomerConfirmedRefusal = 1, CustomerDeniedRefusal = 2, Expired = 3 }
- RiskLevel { Low, Medium, High }

Entities:
- ApplicationUser (IdentityUser + FullName)
- City (Id, Name) · Area (Id, CityId, Name)
- RiderArea (RiderUserId, AreaId) — which areas a rider covers
- Product (Id, Name, Sku, Price, Stock, IsActive)
- Customer (Id, UserId nullable, FullName, Phone normalized 03XXXXXXXXX) — a customer may exist without
  a login when the seller enters a WhatsApp/Instagram order
- Order (Id, OrderNo, CustomerId, AreaId, AddressLine, Landmark, Source, Status, Total, DeliveryCharge,
  AdvancePaid, RiskScore, RiskLevel, RiskReasons, AssignedAgentId, AssignedRiderId, OverrideNote,
  CreatedAt, RowVersion)
- OrderItem (Id, OrderId, ProductId, Quantity, UnitPrice)
- VerificationAttempt (Id, OrderId, AttemptNo, AgentId, Outcome, Notes, AttemptedAt)
- DeliveryAttempt (Id, OrderId, AttemptNo, RiderId, Outcome, Reason, AttemptedAt)
- RefusalDispute (Id, DeliveryAttemptId, TokenHash, Response, ExpiresAt, RespondedAt, CustomerComment)

Constraints (Fluent API):
- Unique Phone on Customer · unique OrderNo on Order · unique Sku on Product
- Unique (CityId, Name) on Area · unique (RiderUserId, AreaId) on RiderArea
- Unique (OrderId, ProductId) on OrderItem
- Unique (OrderId, AttemptNo) on VerificationAttempt and on DeliveryAttempt
- Unique DeliveryAttemptId on RefusalDispute · unique TokenHash on RefusalDispute
- RowVersion on Order · decimals as decimal(18,2) · DeleteBehavior.Restrict (no cascade delete of history)

## Business rules (enforce in services, show friendly messages)
- R1 Duplicates: an order with the same phone and same product within 24 hours is flagged as
  "Possible duplicate" (+risk). An identical order (same phone, same items) within 10 minutes is blocked.
- R2 Only Confirmed orders can be dispatched.
- R3 Max 3 verification attempts. The 3rd Unreachable auto-cancels the order. Cancelled restores stock.
- R4 A rider sees and marks only orders assigned to them. An order can be assigned only to a rider who
  covers its area.
- R5 An agent sees and verifies only orders assigned to them.
- R6 Max 2 delivery attempts. Delivered → order Delivered. Second Refused, or a Refused not reattempted
  within 24 hours → order Returned (stock restored).
- R7 Every Refused attempt creates a RefusalDispute with a random single-use token (store only its hash),
  valid 48 hours. Public page /dispute/{token} shows order number, masked phone and two buttons:
  "Yes, I refused" / "No, the rider never came". Denied → counts as a disputed refusal against the rider,
  not the customer. Confirmed, or Expired without answer → verified refusal against the customer.
  Logged-in customers can also answer from their dashboard.
- R8 Risk score (0–100, capped), computed on order creation and recomputed after verification.
  Rules (points configurable): verified refusals in last 90 days (+25 each), possible duplicate (+20),
  missing landmark or very short address (+15), new customer with order total above threshold (+15),
  area RTO above 35% in last 30 days (+15), Unreachable attempt (+10 each).
  Low < 30, Medium 30–59, High ≥ 60. Store human-readable reasons. High-risk orders need
  AdvancePaid ≥ DeliveryCharge, or an Admin override note, before dispatch.
- R9 Stock is reserved when an order is Confirmed and restored on Cancelled or Returned.
  Confirming fails with a message if stock is insufficient.
- R10 Phone numbers are normalized to 03XXXXXXXXX (accept +92, 92, 0092, spaces, dashes).
  Address requires area + address line + landmark.
- R11 A customer sees only their own orders and disputes.
- R12 Rider reliability = 1 − (denied disputes ÷ refusals marked) over the selected period.

## Metrics (ReportService)
- Confirmation rate = Confirmed ÷ verified orders
- Delivery success % = Delivered ÷ Dispatched
- RTO % = Returned ÷ Dispatched
- Disputed refusal rate per rider = Denied disputes ÷ Refused attempts
- Estimated savings = orders cancelled before dispatch × configured round-trip courier cost
Filters: city, area, rider, agent, source, risk level, date range.

## Security settings
Password: min 8, upper, lower, digit, symbol. Lockout: 5 failures → 15 minutes.
Cookie: HttpOnly, SecurePolicy Always, 30-minute sliding expiration. HTTPS + HSTS in production.
Dispute tokens: 32 random bytes, URL-safe, only SHA-256 hash stored, single use, expire in 48 h;
rate-limit the dispute endpoint (built-in ASP.NET Core rate limiter).
Show phone numbers masked (03XX-XXX4567) to Riders and on the dispute page.
Custom error page in production; exceptions logged with ILogger.

## Commands
- Build: `dotnet build`
- Run: `dotnet run --project src/CODGuard.Web`
- Add migration: `dotnet ef migrations add <Name> --project src/CODGuard.Infrastructure --startup-project src/CODGuard.Web`
- Update DB: `dotnet ef database update --project src/CODGuard.Infrastructure --startup-project src/CODGuard.Web`
- Tests: `dotnet test` (tests in tests/CODGuard.Tests/Database create and delete a temporary LocalDB
  database per test class; set CODGUARD_TEST_SQLSERVER to use another SQL Server)
- Reset demo data: `dotnet ef database drop --force --project src/CODGuard.Infrastructure --startup-project src/CODGuard.Web`,
  then run the app (it migrates and seeds ~150 demo orders into the empty database)

## Working style
- Before coding a step, show a short plan (files to add/change) and wait for approval.
- After each step: `dotnet build` (and `dotnet test` once tests exist), fix all errors and the warnings
  you introduced, list manual tests for the user, explain key design decisions for the viva.
- Small, focused changes. Don't rewrite working code the step doesn't need.
- Tick the step in Progress when done. Don't commit to Git; the user commits after testing.

## Progress
- [x] Step 1  Solution and projects
- [x] Step 2  Entities, DbContext, constraints, first migration
- [x] Step 3  Identity, roles, login/logout, seeder, layout
- [x] Step 4  Admin: cities/areas, products, staff and rider areas
- [x] Step 5  Order intake (seller entry + customer catalog), validation, duplicates
- [x] Step 6  Risk engine and order list
- [x] Step 7  Verification module (agents)
- [x] Step 8  Dispatch and rider module
- [x] Step 9  Refusal disputes, rider reliability, reattempt alerts
- [x] Step 10 Customer dashboard and order tracking
- [x] Step 11 Reports and analytics
- [x] Step 12 PDF and Excel export
- [x] Step 13 Error handling, logging, security review
- [x] Step 14 Demo data and tests
- [x] Step 15 Azure deployment and DEPLOYMENT.md (app prepared and publish rehearsed locally; actual Azure
      deployment deferred: the project runs locally for now; DEPLOYMENT.md has the steps for later)
