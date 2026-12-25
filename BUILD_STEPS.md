# CODGuard — Build Steps

One step per session or per "next". Claude Code shows a plan → you say OK → it builds →
you run "You check" → if all pass: `git add . && git commit -m "Step N: <title>"`.
If a step goes badly wrong: `git restore .` returns to the last commit.

---

## Step 0 — Prerequisites (you, once)
.NET 10 SDK · Visual Studio 2026 Community (ASP.NET workload) or VS Code · SQL Server Express/LocalDB · Git ·
`dotnet tool restore` (installs dotnet-ef 10.0.16 from dotnet-tools.json) · empty folder `CODGuard` with CLAUDE.md and this file · `git init`.

## Step 1 — Solution and projects
Build: CODGuard.sln with the 4 src projects (Core, Infrastructure, Services class libraries; Web as
ASP.NET Core 10 MVC) + tests/CODGuard.Tests (xUnit), project references, EF Core / Identity packages,
.gitignore.
**You check:** `dotnet build` passes · `dotnet run --project src/CODGuard.Web` shows the home page.

## Step 2 — Entities, DbContext, constraints, first migration
Build: all enums and entities from CLAUDE.md, AppDbContext (IdentityDbContext<ApplicationUser>),
one IEntityTypeConfiguration per entity with every unique index, RowVersion, decimal precision and
Restrict delete behavior, DI registration, LocalDB connection string, InitialCreate migration applied.
**You check:** database CODGuard exists with all tables and unique indexes (SQL Server Object Explorer).

## Step 3 — Identity, roles, login/logout, seeder, layout
Build: Identity with CLAUDE.md password/lockout/cookie settings; Account controller (Login, Logout,
Register for customers → creates Customer row with normalized phone, AccessDenied); seeder (roles,
1 admin, 2 agents, 3 riders, 1 demo customer, Lahore + Karachi with areas, 8 products; passwords from
configuration); Areas Admin/Agent/Rider/Customer with Dashboard placeholders; role redirect after
login; role-based navbar.
**You check:** each role lands on its own dashboard · a Rider opening /Admin/Dashboard gets Access
Denied · 5 wrong passwords lock the account.

## Step 4 — Admin: cities/areas, products, staff and rider areas
Build: CRUD for Cities, Areas, Products (stock, active flag), staff list (create Agent/Rider users),
assign areas to riders. Block deleting an area or product that has orders.
**You check:** CRUD works · delete-block messages · a rider can be given several areas, not the same twice.

## Step 5 — Order intake, validation, duplicates
Build: Admin "New order" form (source dropdown, customer phone lookup or create, area, address,
landmark, items) and Customer mini catalog + checkout. Phone normalization (R10), required landmark,
OrderNo generation, R1 duplicate rules, orders start as Pending.
**You check:** "+92 300-1234567" saves as 03001234567 · missing landmark is refused · same order within
10 minutes is blocked · same phone + product within 24 h is flagged "Possible duplicate".

## Step 6 — Risk engine and order list
Build: RiskService implementing every R8 rule with points and thresholds from configuration; score,
level and reasons saved on the order. Admin order list with filters (status, risk, source, city, date),
colored risk badges and reasons on the order detail page. Admin assigns an agent.
**You check:** create orders that trigger each rule and see the matching reason · thresholds change
when you edit appsettings.

## Step 7 — Verification module (agents)
Build: Agent dashboard showing only own assigned Pending orders (R5); log attempt Confirmed /
Unreachable / Cancelled with notes; prefilled confirmation message + wa.me link to copy/open; R3
(3 attempts, auto-cancel), R9 stock reserve/restore, risk recomputed after each attempt.
**You check:** agent B cannot open agent A's order (403) · 3 Unreachable auto-cancels · confirming with
too little stock shows a message · stock goes down on confirm and back on cancel.

## Step 8 — Dispatch and rider module
Build: Admin dispatch screen for Confirmed orders: assign rider (only riders covering the area, R4);
R2 and the high-risk advance/override rule (R8); status → Dispatched. Rider dashboard: own orders only,
masked phones, log Delivered / Refused (reason) / Rescheduled; R6 attempt limits.
**You check:** cannot dispatch a Pending order · high-risk order needs advance or override note · rider
not covering the area cannot be assigned · rider cannot see another rider's order.

## Step 9 — Refusal disputes, rider reliability, reattempt alerts
Build: DisputeService (R7): token creation (hash stored), public /dispute/{token} page with rate
limiting, single use, 48 h expiry (expire on access or a hosted background check). Admin dashboard
alert list "Refused — reattempt window open" with the 24 h countdown and a Reattempt button (R6).
Rider reliability (R12) shown on the staff page. Verified refusals feed the risk engine.
**You check:** after Refused, open the dispute link in a private window → answer "No, the rider never
came" → rider's disputed count rises, customer risk does not · the same link a second time is refused ·
an expired link shows an expiry message.

## Step 10 — Customer dashboard and order tracking
Build: Customer sees only own orders (R11) with a timeline (Placed → Verified → Dispatched →
attempts → Delivered/Returned), pending disputes to answer, and order history.
**You check:** customer A cannot open customer B's order (403) · timeline matches what agent/rider did.

## Step 11 — Reports and analytics
Build: ReportService with all CLAUDE.md metrics; report pages with filters (city, area, rider, agent,
source, risk level, date range); Admin analytics with Chart.js: success % vs RTO % over time, RTO % by
area, rider disputed-refusal rate, orders by source, estimated savings.
**You check:** compute one rider's success % by hand and compare · each filter changes results.

## Step 12 — PDF and Excel export
Build: Export PDF (QuestPDF, Community license) and Excel (ClosedXML) on every report, using the same
filters, with title, filter summary and generation date.
**You check:** exported rows match the screen.

## Step 13 — Error handling, logging, security review
Build: global exception handler + friendly error page in Production, custom 404, ILogger in services.
Review against Hard rules and Security settings: raw SQL, missing [ValidateAntiForgeryToken] or
[Authorize], entities bound in views, missing ownership checks, unmasked phones for riders, token
handling. Report findings, then fix.
**You check:** with ASPNETCORE_ENVIRONMENT=Production, an error shows the friendly page.

## Step 14 — Demo data and tests
Build: seeder (empty DB only) adds ~150 orders over 30 days across areas, sources and outcomes,
including refusals with confirmed, denied and expired disputes, so reports look real. xUnit tests:
phone normalization, R1 duplicate block/flag, each R8 rule, R3 auto-cancel, R4 rider area check,
R7 denied dispute not counted against customer, delivery success % calculation.
**You check:** `dotnet test` all green · charts show meaningful data.

## Step 15 — Azure deployment and DEPLOYMENT.md
Build: context.Database.Migrate() at startup, configuration-only connection string, seeding on empty
Azure DB, DEPLOYMENT.md (prerequisites, local run, Azure SQL + firewall, App Service, App Settings,
publish from Visual Studio, demo accounts, troubleshooting: firewall, 500.30, migrations).
**You do:** create Azure resources and publish yourself; rerun Step 3, 7, 8, 9 and 11 checks on the live URL.
