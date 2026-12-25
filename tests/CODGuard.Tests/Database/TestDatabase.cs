using CODGuard.Core.Constants;
using CODGuard.Core.Entities;
using CODGuard.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Tests.Database;

/// <summary>
/// A throw-away SQL Server database for one test class: created from the real migrations, filled with a
/// small world (staff, areas, products), and deleted afterwards. Uses LocalDB by default; set the
/// CODGUARD_TEST_SQLSERVER environment variable to use another server.
/// Real SQL Server (not an in-memory fake) so unique indexes, RowVersion, transactions and
/// ExecuteUpdate behave exactly as in the app.
/// </summary>
public sealed class TestDatabase : IAsyncLifetime
{
    public const string Domain = DbSeeder.DemoDomain;

    private readonly string _connectionString;

    public TestDatabase()
    {
        var server = Environment.GetEnvironmentVariable("CODGUARD_TEST_SQLSERVER") ?? LocalDbPipe.Value;
        _connectionString = $"Server={server};Database=CODGuard_Tests_{Guid.NewGuid():N};" +
                            "Trusted_Connection=True;TrustServerCertificate=True";
    }

    /// <summary>
    /// The named-pipe address of the running MSSQLLocalDB instance. Inside the test host, SqlClient's own
    /// "(localdb)\MSSQLLocalDB" lookup fails with "LocalDB instance startup: SQL Server process failed to start"
    /// even while the instance runs, so the tests start it and ask the sqllocaldb tool for its pipe instead.
    /// Falls back to the normal name when the tool is not available.
    /// </summary>
    private static readonly Lazy<string> LocalDbPipe = new(() =>
    {
        const string fallback = @"(localdb)\MSSQLLocalDB";
        try
        {
            RunSqlLocalDb("start MSSQLLocalDB");
            var info = RunSqlLocalDb("info MSSQLLocalDB");
            var line = info.Split('\n').FirstOrDefault(l => l.TrimStart().StartsWith("Instance pipe name:", StringComparison.Ordinal));
            var pipe = line?[(line.IndexOf(':') + 1)..].Trim();
            return string.IsNullOrEmpty(pipe) ? fallback : pipe;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return fallback; // sqllocaldb.exe not installed
        }
    });

    private static string RunSqlLocalDb(string arguments)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("sqllocaldb", arguments)
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit(30_000);
        return output;
    }

    public string Agent1Id { get; } = "test-agent-1";
    public string Agent2Id { get; } = "test-agent-2";
    /// <summary>Covers Gulberg and Model Town.</summary>
    public string RiderAId { get; } = "test-rider-a";
    /// <summary>Covers Johar Town and Model Town.</summary>
    public string RiderBId { get; } = "test-rider-b";
    public string CustomerUserId { get; } = "test-customer";

    public int GulbergId { get; private set; }
    public int JoharTownId { get; private set; }
    public int ModelTownId { get; private set; }
    public int Product1Id { get; private set; }
    public int Product2Id { get; private set; }
    public int Product3Id { get; private set; }

    public AppDbContext NewContext() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlServer(_connectionString, sql => sql.EnableRetryOnFailure())
        .Options);

    public async Task InitializeAsync()
    {
        await using var db = NewContext();
        await db.Database.MigrateAsync();

        foreach (var role in Roles.All)
        {
            db.Roles.Add(new IdentityRole(role) { NormalizedName = role.ToUpperInvariant() });
        }
        await db.SaveChangesAsync();
        var roleIds = await db.Roles.ToDictionaryAsync(r => r.Name!, r => r.Id);

        void User(string id, string login, string name, string role)
        {
            var email = $"{login}@{Domain}";
            db.Users.Add(new ApplicationUser
            {
                Id = id,
                UserName = email,
                NormalizedUserName = email.ToUpperInvariant(),
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                FullName = name,
                SecurityStamp = Guid.NewGuid().ToString(),
            });
            db.UserRoles.Add(new IdentityUserRole<string> { UserId = id, RoleId = roleIds[role] });
        }

        User(Agent1Id, "agent1", "Agent One", Roles.Agent);
        User(Agent2Id, "agent2", "Agent Two", Roles.Agent);
        User(RiderAId, "rider1", "Rider A", Roles.Rider);
        User(RiderBId, "rider2", "Rider B", Roles.Rider);
        User(CustomerUserId, "customer", "Login Customer", Roles.Customer);

        var lahore = new City { Name = "Lahore" };
        var gulberg = new Area { Name = "Gulberg" };
        var johar = new Area { Name = "Johar Town" };
        var model = new Area { Name = "Model Town" };
        lahore.Areas.Add(gulberg);
        lahore.Areas.Add(johar);
        lahore.Areas.Add(model);
        db.Cities.Add(lahore);

        var p1 = new Product { Name = "Test Kurta", Sku = "T-001", Price = 1000m, Stock = 50 };
        var p2 = new Product { Name = "Test Watch", Sku = "T-002", Price = 2000m, Stock = 50 };
        var p3 = new Product { Name = "Test Handbag", Sku = "T-003", Price = 6000m, Stock = 50 };
        db.Products.AddRange(p1, p2, p3);

        db.Customers.Add(new Customer { UserId = CustomerUserId, FullName = "Login Customer", Phone = "03009999999" });
        await db.SaveChangesAsync();

        db.RiderAreas.AddRange(
            new RiderArea { RiderUserId = RiderAId, AreaId = gulberg.Id },
            new RiderArea { RiderUserId = RiderAId, AreaId = model.Id },
            new RiderArea { RiderUserId = RiderBId, AreaId = johar.Id },
            new RiderArea { RiderUserId = RiderBId, AreaId = model.Id });
        await db.SaveChangesAsync();

        (GulbergId, JoharTownId, ModelTownId) = (gulberg.Id, johar.Id, model.Id);
        (Product1Id, Product2Id, Product3Id) = (p1.Id, p2.Id, p3.Id);
    }

    public async Task DisposeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
    }
}
