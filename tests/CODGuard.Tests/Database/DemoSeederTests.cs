using CODGuard.Core.Enums;
using CODGuard.Core.Options;
using CODGuard.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Tests.Database;

/// <summary>
/// The demo data must obey the same rules as the app, or the viva demo would show impossible orders.
/// One seeding into a fresh database, then every rule is checked over all ~150 orders.
/// </summary>
public class DemoSeederTests : IClassFixture<TestDatabase>, IAsyncLifetime
{
    private static readonly DateTime Now = new(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc);
    private readonly TestDatabase _world;
    private int _seeded;

    public DemoSeederTests(TestDatabase world) => _world = world;

    private static DemoOrderSeeder.Settings Settings() => new(new RiskOptions(), new BusinessOptions(), new DisputeOptions(), Now);

    public async Task InitializeAsync()
    {
        await using var db = _world.NewContext();
        _seeded = await DemoOrderSeeder.SeedAsync(db, Settings()); // 0 for the 2nd and later tests: already seeded
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<List<Core.Entities.Order>> OrdersAsync()
    {
        await using var db = _world.NewContext();
        return await db.Orders.AsNoTracking()
            .Include(o => o.VerificationAttempts)
            .Include(o => o.DeliveryAttempts).ThenInclude(d => d.Dispute)
            .Include(o => o.Customer)
            .AsSplitQuery()
            .ToListAsync();
    }

    [Fact]
    public async Task Seeds_150_orders_once()
    {
        await using var db = _world.NewContext();
        var count = await db.Orders.CountAsync();
        var again = await DemoOrderSeeder.SeedAsync(db, Settings());

        Assert.Equal(150, count);
        Assert.Equal(0, again);
        Assert.Equal(150, await db.Orders.CountAsync());
    }

    [Fact]
    public async Task Orders_cover_every_status_and_the_last_30_days()
    {
        var orders = await OrdersAsync();

        Assert.All(Enum.GetValues<OrderStatus>(), s => Assert.Contains(orders, o => o.Status == s));
        Assert.All(orders, o => Assert.InRange(o.CreatedAt, Now.AddDays(-31), Now));
        Assert.True(orders.Select(o => o.Source).Distinct().Count() == 5);
    }

    [Fact]
    public async Task Calls_and_delivery_attempts_follow_R2_R3_R6()
    {
        var orders = await OrdersAsync();

        Assert.All(orders, o =>
        {
            Assert.InRange(o.VerificationAttempts.Count, 0, 3);
            Assert.InRange(o.DeliveryAttempts.Count, 0, 2);
            Assert.Equal(Enumerable.Range(1, o.VerificationAttempts.Count), o.VerificationAttempts.Select(v => v.AttemptNo).Order());
            Assert.Equal(Enumerable.Range(1, o.DeliveryAttempts.Count), o.DeliveryAttempts.Select(d => d.AttemptNo).Order());

            // Only confirmed orders reach a rider (R2), and every call before that was by the order's agent.
            if (o.AssignedRiderId is not null)
            {
                Assert.Contains(o.VerificationAttempts, v => v.Outcome == VerificationOutcome.Confirmed);
            }
            Assert.All(o.VerificationAttempts, v => Assert.Equal(o.AssignedAgentId, v.AgentId));

            // Three unreachable calls always end in Cancelled (R3).
            if (o.VerificationAttempts.Count(v => v.Outcome == VerificationOutcome.Unreachable) == 3)
            {
                Assert.Equal(OrderStatus.Cancelled, o.Status);
            }

            if (o.Status == OrderStatus.Delivered)
            {
                Assert.Equal(DeliveryOutcome.Delivered, o.DeliveryAttempts.MaxBy(d => d.AttemptNo)!.Outcome);
            }
        });
    }

    [Fact]
    public async Task Riders_only_work_in_their_areas_R4()
    {
        await using var db = _world.NewContext();
        var coverage = (await db.RiderAreas.Select(r => new { r.RiderUserId, r.AreaId }).ToListAsync())
            .Select(r => (r.RiderUserId, r.AreaId)).ToHashSet();
        var orders = await OrdersAsync();

        Assert.All(orders.Where(o => o.AssignedRiderId is not null), o =>
        {
            Assert.Contains((o.AssignedRiderId!, o.AreaId), coverage);
            Assert.All(o.DeliveryAttempts, d => Assert.Contains((d.RiderId, o.AreaId), coverage));
        });
    }

    [Fact]
    public async Task Every_refusal_has_one_dispute_R7()
    {
        var attempts = (await OrdersAsync()).SelectMany(o => o.DeliveryAttempts).ToList();
        var disputes = attempts.Where(a => a.Dispute is not null).Select(a => a.Dispute!).ToList();

        Assert.All(attempts, a => Assert.Equal(a.Outcome == DeliveryOutcome.Refused, a.Dispute is not null));
        Assert.All(Enum.GetValues<DisputeResponse>(), r => Assert.Contains(disputes, d => d.Response == r));
        Assert.All(disputes.Where(d => d.Response == DisputeResponse.Pending), d => Assert.True(d.ExpiresAt > Now));
        Assert.All(disputes.Where(d => d.Response == DisputeResponse.Expired), d => Assert.True(d.ExpiresAt <= Now));
        Assert.Equal(disputes.Count, disputes.Select(d => d.TokenHash).Distinct().Count());
    }

    [Fact]
    public async Task High_risk_parcels_had_advance_or_override_R8()
    {
        var orders = await OrdersAsync();
        var sentHighRisk = orders.Where(o => o.RiskLevel == RiskLevel.High && o.AssignedRiderId is not null).ToList();

        Assert.All(sentHighRisk, o =>
            Assert.True(o.AdvancePaid >= o.DeliveryCharge || !string.IsNullOrWhiteSpace(o.OverrideNote), o.OrderNo));
        Assert.Contains(orders, o => o.RiskLevel == RiskLevel.High);
        Assert.Contains(orders, o => o.RiskLevel == RiskLevel.Medium);
        Assert.All(orders.Where(o => o.RiskScore > 0), o => Assert.False(string.IsNullOrEmpty(o.RiskReasons)));
    }

    [Fact]
    public async Task Stock_never_goes_negative_R9()
    {
        await using var db = _world.NewContext();
        Assert.All(await db.Products.Select(p => p.Stock).ToListAsync(), stock => Assert.True(stock >= 0));
    }

    [Fact]
    public async Task Login_customer_has_an_open_question_on_the_dashboard()
    {
        var mine = (await OrdersAsync()).Where(o => o.Customer.UserId == _world.CustomerUserId).ToList();

        Assert.Equal(4, mine.Count);
        Assert.Contains(mine, o => o.Status == OrderStatus.Delivered);
        Assert.Contains(mine, o => o.Status == OrderStatus.Pending);
        Assert.Single(mine.SelectMany(o => o.DeliveryAttempts), d => d.Dispute is { Response: DisputeResponse.Pending });
    }

    [Fact]
    public void First_test_in_the_class_did_the_seeding() =>
        Assert.True(_seeded is 0 or 150);
}
