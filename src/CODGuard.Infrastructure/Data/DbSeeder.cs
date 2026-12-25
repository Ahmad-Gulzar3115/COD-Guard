using CODGuard.Core.Constants;
using CODGuard.Core.Entities;
using CODGuard.Core.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CODGuard.Infrastructure.Data;

/// <summary>
/// Applies pending migrations, ensures the four roles exist, and adds demo data only when the
/// database has no users yet (staff, areas, products, then demo orders from <see cref="DemoOrderSeeder"/>).
/// Passwords come from the "Seed" configuration section.
/// </summary>
public static class DbSeeder
{
    public const string DemoDomain = "codguard.test";

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = sp.GetRequiredService<RoleManager<IdentityRole>>();
        var seed = sp.GetRequiredService<IOptions<SeedOptions>>().Value;
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DbSeeder");

        // Startup stages are logged one by one, so a failed start on Azure (500.30) shows in the
        // log stream exactly where it stopped: connecting, migrating or seeding.
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        logger.LogInformation("Database reachable; {Count} pending migration(s).", pending.Count);
        await db.Database.MigrateAsync();
        if (pending.Count > 0)
        {
            logger.LogInformation("Migrations applied: {Migrations}", string.Join(", ", pending));
        }

        foreach (var role in Roles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        if (await db.Users.AnyAsync())
        {
            logger.LogInformation("Database already has users; demo data not seeded.");
            return;
        }

        if (string.IsNullOrWhiteSpace(seed.AdminPassword) ||
            string.IsNullOrWhiteSpace(seed.StaffPassword) ||
            string.IsNullOrWhiteSpace(seed.CustomerPassword))
        {
            throw new InvalidOperationException(
                "Seed passwords are missing. Set Seed:AdminPassword, Seed:StaffPassword and Seed:CustomerPassword " +
                "in appsettings.Development.json, User Secrets or Azure App Settings (Seed__AdminPassword, ...).");
        }

        logger.LogInformation("Empty database: seeding demo data.");

        // Cities and areas
        var lahore = new City { Name = "Lahore" };
        var karachi = new City { Name = "Karachi" };
        foreach (var name in new[] { "Gulberg", "DHA", "Johar Town", "Model Town", "Iqbal Town" })
        {
            lahore.Areas.Add(new Area { Name = name });
        }
        foreach (var name in new[] { "Clifton", "Gulshan-e-Iqbal", "North Nazimabad", "Saddar", "PECHS" })
        {
            karachi.Areas.Add(new Area { Name = name });
        }
        db.Cities.AddRange(lahore, karachi);

        // Products (prices in PKR)
        db.Products.AddRange(
            new Product { Name = "Lawn Suit 3-Piece", Sku = "LAWN-001", Price = 4500m, Stock = 40, IsActive = true },
            new Product { Name = "Men's Cotton Kurta", Sku = "KURTA-002", Price = 2800m, Stock = 35, IsActive = true },
            new Product { Name = "Wireless Earbuds", Sku = "EARB-003", Price = 3200m, Stock = 25, IsActive = true },
            new Product { Name = "Analog Wrist Watch", Sku = "WTCH-004", Price = 5500m, Stock = 15, IsActive = true },
            new Product { Name = "Power Bank 10000mAh", Sku = "PWRB-005", Price = 2600m, Stock = 30, IsActive = true },
            new Product { Name = "Perfume 100ml", Sku = "PERF-006", Price = 3900m, Stock = 20, IsActive = true },
            new Product { Name = "Leather Handbag", Sku = "HBAG-007", Price = 6200m, Stock = 12, IsActive = true },
            new Product { Name = "Running Sneakers", Sku = "SNKR-008", Price = 7800m, Stock = 18, IsActive = true });

        await db.SaveChangesAsync();

        // Users
        await CreateUserAsync(userManager, "admin", "Ayesha Khan (Admin)", seed.AdminPassword, Roles.Admin);
        await CreateUserAsync(userManager, "agent1", "Bilal Ahmed", seed.StaffPassword, Roles.Agent);
        await CreateUserAsync(userManager, "agent2", "Sana Tariq", seed.StaffPassword, Roles.Agent);
        var rider1 = await CreateUserAsync(userManager, "rider1", "Usman Ali", seed.StaffPassword, Roles.Rider);
        var rider2 = await CreateUserAsync(userManager, "rider2", "Hamza Iqbal", seed.StaffPassword, Roles.Rider);
        var rider3 = await CreateUserAsync(userManager, "rider3", "Faisal Raza", seed.StaffPassword, Roles.Rider);
        var customerUser = await CreateUserAsync(userManager, "customer", "Zainab Malik", seed.CustomerPassword, Roles.Customer, "03001234567");

        // Rider coverage (R4): rider1 and rider2 in Lahore, rider3 in Karachi
        var areas = await db.Areas.ToDictionaryAsync(a => a.Name, a => a.Id);
        void Cover(ApplicationUser rider, params string[] areaNames)
        {
            foreach (var n in areaNames)
            {
                db.RiderAreas.Add(new RiderArea { RiderUserId = rider.Id, AreaId = areas[n] });
            }
        }
        Cover(rider1, "Gulberg", "DHA", "Model Town");
        Cover(rider2, "Johar Town", "Iqbal Town", "Model Town");
        Cover(rider3, "Clifton", "Gulshan-e-Iqbal", "North Nazimabad", "Saddar", "PECHS");

        db.Customers.Add(new Customer { UserId = customerUser.Id, FullName = customerUser.FullName, Phone = "03001234567" });

        await db.SaveChangesAsync();

        // About 150 demo orders over the last 30 days, so dashboards and reports show real-looking data.
        var settings = new DemoOrderSeeder.Settings(
            sp.GetRequiredService<IOptions<RiskOptions>>().Value,
            sp.GetRequiredService<IOptions<BusinessOptions>>().Value,
            sp.GetRequiredService<IOptions<DisputeOptions>>().Value,
            (sp.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow().UtcDateTime);
        var orders = await DemoOrderSeeder.SeedAsync(db, settings);

        logger.LogInformation("Demo data seeded ({Orders} demo orders).", orders);
    }

    private static async Task<ApplicationUser> CreateUserAsync(
        UserManager<ApplicationUser> userManager, string login, string fullName, string password, string role, string? phone = null)
    {
        var email = $"{login}@{DemoDomain}";
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
            PhoneNumber = phone,
        };

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not seed {email}: {string.Join(" ", result.Errors.Select(e => e.Description))}");
        }

        await userManager.AddToRoleAsync(user, role);
        return user;
    }
}
