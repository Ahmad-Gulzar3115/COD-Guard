using CODGuard.Core.Enums;
using CODGuard.Core.Models;

namespace CODGuard.Tests.Database;

/// <summary>R1 through OrderService.CreateOrderAsync, against a real database.</summary>
public class DuplicateTests : ServiceTestBase
{
    public DuplicateTests(TestDatabase world) : base(world) { }

    private async Task<(bool Succeeded, string? Error, OrderCreated? Value)> TryCreateAsync(string phone, params (int, int)[] items)
    {
        await using var s = NewScope();
        var r = await s.Orders.CreateOrderAsync(new CreateOrderCommand(
            OrderSource.Instagram, phone, "Repeat Buyer", null, World.GulbergId,
            "House 12, Street 3, Block B", "Near the main mosque",
            items.Select(i => new OrderItemCommand(i.Item1, i.Item2)).ToList(), null, 0m));
        return (r.Succeeded, r.Error, r.Value);
    }

    [Fact]
    public async Task Identical_order_within_10_minutes_is_blocked()
    {
        var phone = NewPhone();
        var first = await CreateOrderAsync(phone, World.GulbergId, (World.Product1Id, 1), (World.Product2Id, 1));

        Clock.Advance(TimeSpan.FromMinutes(5));
        var again = await TryCreateAsync(phone, (World.Product2Id, 1), (World.Product1Id, 1)); // same items, other order

        Assert.False(again.Succeeded);
        Assert.Contains($"repeat of order {first.OrderNo}", again.Error);
    }

    [Fact]
    public async Task Same_phone_typed_differently_is_still_the_same_customer()
    {
        var phone = NewPhone(); // 0321XXXXXXX
        await CreateOrderAsync(phone, World.GulbergId, (World.Product1Id, 1));

        Clock.Advance(TimeSpan.FromMinutes(2));
        var again = await TryCreateAsync("+92 " + phone[1..4] + "-" + phone[4..], (World.Product1Id, 1));

        Assert.False(again.Succeeded); // R10 normalises +92 321-XXXXXXX to 0321XXXXXXX before R1 runs
    }

    [Fact]
    public async Task Same_product_within_24_hours_is_flagged_and_adds_risk()
    {
        var phone = NewPhone();
        var first = await CreateOrderAsync(phone, World.GulbergId, (World.Product1Id, 1));

        Clock.Advance(TimeSpan.FromHours(3));
        var second = await CreateOrderAsync(phone, World.GulbergId, (World.Product1Id, 1), (World.Product2Id, 1));

        Assert.Contains(first.OrderNo, second.DuplicateWarning);
        Assert.True(second.RiskScore >= 20);
        Assert.Contains($"Possible duplicate of {first.OrderNo}", await RiskReasonsAsync(second.Id));
    }

    [Fact]
    public async Task Identical_order_after_the_block_window_is_only_flagged()
    {
        var phone = NewPhone();
        var first = await CreateOrderAsync(phone, World.GulbergId, (World.Product2Id, 1));

        Clock.Advance(TimeSpan.FromMinutes(11));
        var second = await CreateOrderAsync(phone, World.GulbergId, (World.Product2Id, 1));

        Assert.Contains(first.OrderNo, second.DuplicateWarning);
    }

    [Fact]
    public async Task Same_product_after_24_hours_is_not_a_duplicate()
    {
        var phone = NewPhone();
        await CreateOrderAsync(phone, World.GulbergId, (World.Product1Id, 1));

        Clock.Advance(TimeSpan.FromHours(25));
        var later = await CreateOrderAsync(phone, World.GulbergId, (World.Product1Id, 1));

        Assert.Null(later.DuplicateWarning);
        Assert.DoesNotContain("Possible duplicate", await RiskReasonsAsync(later.Id) ?? string.Empty);
    }

    [Fact]
    public async Task Other_product_is_not_a_duplicate()
    {
        var phone = NewPhone();
        await CreateOrderAsync(phone, World.GulbergId, (World.Product1Id, 1));

        Clock.Advance(TimeSpan.FromMinutes(30));
        var other = await CreateOrderAsync(phone, World.GulbergId, (World.Product2Id, 1));

        Assert.Null(other.DuplicateWarning);
    }
}
