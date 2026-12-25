using CODGuard.Core.Enums;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Core.Options;
using CODGuard.Infrastructure.Data;
using CODGuard.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CODGuard.Tests.Database;

/// <summary>A clock the test moves by hand (TimeProvider is how every service reads "now").</summary>
public sealed class TestClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 1, 6, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
    public void Advance(TimeSpan by) => Now += by;
}

/// <summary>Fixed options, standing in for IOptionsSnapshot/IOptionsMonitor bound from appsettings.</summary>
public sealed class TestOptions<T> : IOptionsSnapshot<T>, IOptionsMonitor<T> where T : class
{
    public TestOptions(T value) => Value = value;
    public T Value { get; }
    public T CurrentValue => Value;
    public T Get(string? name) => Value;
    public IDisposable? OnChange(Action<T, string?> listener) => null;
}

/// <summary>The real services over one DbContext, like one web request.</summary>
public sealed class Scope : IAsyncDisposable
{
    public Scope(AppDbContext db, TimeProvider clock)
    {
        Db = db;
        var business = new TestOptions<BusinessOptions>(new BusinessOptions());
        var risk = new TestOptions<RiskOptions>(new RiskOptions());
        var disputes = new TestOptions<DisputeOptions>(new DisputeOptions());

        var duplicates = new DuplicateDetector(db, business);
        var stock = new StockService(db, NullLogger<StockService>.Instance);
        Risk = new RiskService(db, duplicates, risk, clock, NullLogger<RiskService>.Instance);
        Orders = new OrderService(db, business, duplicates, Risk, stock, clock, NullLogger<OrderService>.Instance);
        Verification = new VerificationService(db, Orders, Risk, stock, business, clock, NullLogger<VerificationService>.Instance);
        Dispatch = new DispatchService(db, NullLogger<DispatchService>.Instance);
        Delivery = new DeliveryService(db, stock, business, disputes, clock, NullLogger<DeliveryService>.Instance);
        Disputes = new DisputeService(db, stock, disputes, business, clock, NullLogger<DisputeService>.Instance);
    }

    public AppDbContext Db { get; }
    public IRiskService Risk { get; }
    public IOrderService Orders { get; }
    public IVerificationService Verification { get; }
    public IDispatchService Dispatch { get; }
    public IDeliveryService Delivery { get; }
    public IDisputeService Disputes { get; }

    public ValueTask DisposeAsync() => Db.DisposeAsync();
}

/// <summary>Shared steps for the database tests: each test uses its own customer phone, so tests do not interfere.</summary>
public abstract class ServiceTestBase : IClassFixture<TestDatabase>
{
    private static int _phoneCounter;

    protected ServiceTestBase(TestDatabase world) => World = world;

    protected TestDatabase World { get; }
    protected TestClock Clock { get; } = new();

    protected Scope NewScope() => new(World.NewContext(), Clock);

    /// <summary>A fresh valid phone number, unique across the test run.</summary>
    protected static string NewPhone() => $"0321{1_000_000 + Interlocked.Increment(ref _phoneCounter):D7}";

    protected async Task<OrderCreated> CreateOrderAsync(string phone, int areaId, params (int ProductId, int Quantity)[] items)
    {
        await using var s = NewScope();
        var result = await s.Orders.CreateOrderAsync(new CreateOrderCommand(
            OrderSource.WhatsApp, phone, "Test Customer", null, areaId,
            "House 12, Street 3, Block B", "Near the main mosque",
            items.Select(i => new OrderItemCommand(i.ProductId, i.Quantity)).ToList(),
            null, 0m));
        Assert.True(result.Succeeded, result.Error);
        return result.Value!;
    }

    protected async Task<byte[]> RowVersionAsync(int orderId)
    {
        await using var db = World.NewContext();
        return await db.Orders.Where(o => o.Id == orderId).Select(o => o.RowVersion).FirstAsync();
    }

    protected async Task AssignAgentAsync(int orderId, string agentId)
    {
        await using var s = NewScope();
        var result = await s.Orders.AssignAgentAsync(orderId, agentId, await RowVersionAsync(orderId));
        Assert.True(result.Succeeded, result.Error);
    }

    protected async Task<VerificationResult> CallAsync(int orderId, string agentId, VerificationOutcome outcome, string? notes = null)
    {
        await using var s = NewScope();
        return await s.Verification.LogAttemptAsync(orderId, agentId, outcome, notes, await RowVersionAsync(orderId));
    }

    /// <summary>Created, given to agent 1 and confirmed on the call (stock reserved).</summary>
    protected async Task<OrderCreated> ConfirmedOrderAsync(string phone, int areaId, params (int ProductId, int Quantity)[] items)
    {
        var order = await CreateOrderAsync(phone, areaId, items);
        await AssignAgentAsync(order.Id, World.Agent1Id);
        var call = await CallAsync(order.Id, World.Agent1Id, VerificationOutcome.Confirmed);
        Assert.True(call.Succeeded, call.Error);
        return order;
    }

    protected async Task DispatchAsync(int orderId, string riderId)
    {
        await using var s = NewScope();
        var result = await s.Dispatch.DispatchAsync(new DispatchCommand(orderId, riderId, null, null, await RowVersionAsync(orderId)));
        Assert.True(result.Succeeded, result.Error);
    }

    protected async Task<int> StockAsync(int productId)
    {
        await using var db = World.NewContext();
        return await db.Products.Where(p => p.Id == productId).Select(p => p.Stock).FirstAsync();
    }

    protected async Task<string?> RiskReasonsAsync(int orderId)
    {
        await using var db = World.NewContext();
        return await db.Orders.Where(o => o.Id == orderId).Select(o => o.RiskReasons).FirstAsync();
    }
}
