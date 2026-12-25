using CODGuard.Core.Entities;
using CODGuard.Core.Options;
using CODGuard.Infrastructure;
using CODGuard.Infrastructure.Data;
using System.Threading.RateLimiting;
using CODGuard.Services;
using CODGuard.Web;
using CODGuard.Web.HealthChecks;
using CODGuard.Web.BackgroundJobs;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

var builder = WebApplication.CreateBuilder(args);

// Data layer: AppDbContext on SQL Server. Connection string comes only from configuration
// (appsettings.Development.json locally, Azure App Settings in production).
builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("DefaultConnection") ?? string.Empty);

// Identity with the security settings from CLAUDE.md.
builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireDigit = true;
        options.Password.RequireNonAlphanumeric = true;

        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.AllowedForNewUsers = true;

        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedAccount = false;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "CODGuard.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
    options.SlidingExpiration = true;
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
});

// Demo passwords for the seeder: configuration only, never hard-coded.
builder.Services.Configure<SeedOptions>(builder.Configuration.GetSection(SeedOptions.SectionName));

// Business settings (delivery charge, duplicate windows; risk points in Step 6): configuration only.
builder.Services.Configure<BusinessOptions>(builder.Configuration.GetSection(BusinessOptions.SectionName));
builder.Services.Configure<RiskOptions>(builder.Configuration.GetSection(RiskOptions.SectionName));
builder.Services.Configure<DisputeOptions>(builder.Configuration.GetSection(DisputeOptions.SectionName));

// R7: the public dispute page is anonymous, so it is rate limited per client IP (built-in limiter).
var disputeSettings = builder.Configuration.GetSection(DisputeOptions.SectionName).Get<DisputeOptions>() ?? new DisputeOptions();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(RateLimitPolicies.Dispute, http =>
        RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, disputeSettings.RateLimitPerMinute),
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            }));
    // No body here: the 429 is shown by the friendly status-code page (/Error/429).
});

// Behind a reverse proxy (Azure App Service front ends) the TCP peer is the proxy, not the visitor.
// Hosting:BehindProxy = true makes the app read the visitor's IP and scheme from the X-Forwarded-* headers,
// so the dispute rate limit is per visitor. ForwardLimit = 1 takes only the entry the proxy itself added
// (the right-most one), so a client cannot fake its IP by sending its own X-Forwarded-For.
// Off by default: with no proxy in front, those headers must not be trusted at all.
var behindProxy = builder.Configuration.GetValue<bool>("Hosting:BehindProxy");
if (behindProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        options.KnownIPNetworks.Clear(); // the proxy's address is not fixed on App Service
        options.KnownProxies.Clear();
    });
}

// Defense in depth: every POST from a view must carry a valid antiforgery token, even if an action
// forgets [ValidateAntiForgeryToken]. Antiforgery and TempData cookies are HTTPS-only like the login cookie.
builder.Services.AddAntiforgery(options => options.Cookie.SecurePolicy = CookieSecurePolicy.Always);
builder.Services.Configure<CookieTempDataProviderOptions>(options => options.Cookie.SecurePolicy = CookieSecurePolicy.Always);

// HTTPS only in production: browsers remember it for a year.
builder.Services.AddHsts(options => options.MaxAge = TimeSpan.FromDays(365));

// R6/R7: background job that expires unanswered disputes and returns parcels not reattempted in time.
builder.Services.AddHostedService<DisputeMaintenanceService>();

// Clock abstraction so time-based rules (R1 windows, dispute expiry) can be tested with a fake time.
builder.Services.AddSingleton(TimeProvider.System);

// Business services (controllers depend on their interfaces only).
builder.Services.AddApplicationServices();

// GET /health answers "Healthy" when the app is up and can open its database, otherwise 503 "Unhealthy".
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", timeout: TimeSpan.FromSeconds(15));

builder.Services.AddControllersWithViews(options =>
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));

var app = builder.Build();

// Apply migrations, create roles, and add demo data when the database is empty.
await DbSeeder.SeedAsync(app.Services);

// First in the pipeline, so everything after it (HTTPS redirect, rate limiter, logs) sees the real visitor.
if (behindProxy)
{
    app.UseForwardedHeaders();
}

// Security headers on every response (pages can still tighten them, e.g. the dispute page sets no-referrer).
// Added when the response starts, so they also survive the exception handler clearing the headers.
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
        return Task.CompletedTask;
    });
    await next();
});

if (!app.Environment.IsDevelopment())
{
    // Production: friendly error page with a reference id; the exception is logged, never shown.
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

// Friendly pages for 404, 403, 429… in every environment (Development keeps the detailed 500 page).
app.UseStatusCodePagesWithReExecute("/Error/{0}");

app.UseHttpsRedirection();
app.UseRouting();
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapHealthChecks("/health");

app.Run();
