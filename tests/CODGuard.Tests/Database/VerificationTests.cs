using CODGuard.Core.Enums;

namespace CODGuard.Tests.Database;

/// <summary>R3, R5 and R9 through VerificationService and OrderService, against a real database.</summary>
public class VerificationTests : ServiceTestBase
{
    public VerificationTests(TestDatabase world) : base(world) { }

    [Fact]
    public async Task Third_unreachable_call_cancels_the_order()
    {
        var order = await CreateOrderAsync(NewPhone(), World.GulbergId, (World.Product1Id, 1));
        await AssignAgentAsync(order.Id, World.Agent1Id);

        var first = await CallAsync(order.Id, World.Agent1Id, VerificationOutcome.Unreachable);
        Clock.Advance(TimeSpan.FromHours(2));
        var second = await CallAsync(order.Id, World.Agent1Id, VerificationOutcome.Unreachable);
        Clock.Advance(TimeSpan.FromHours(2));
        var third = await CallAsync(order.Id, World.Agent1Id, VerificationOutcome.Unreachable);

        Assert.Equal(OrderStatus.Pending, first.Value!.NewStatus);
        Assert.Equal(OrderStatus.Pending, second.Value!.NewStatus);
        Assert.Equal(OrderStatus.Cancelled, third.Value!.NewStatus);
        Assert.True(third.Value.AutoCancelled);
        Assert.Contains("3 unreachable call attempt(s) (+30)", await RiskReasonsAsync(order.Id)); // R8 recomputed
    }

    [Fact]
    public async Task No_fourth_call_after_auto_cancel()
    {
        var order = await CreateOrderAsync(NewPhone(), World.GulbergId, (World.Product1Id, 1));
        await AssignAgentAsync(order.Id, World.Agent1Id);
        for (var i = 0; i < 3; i++)
        {
            await CallAsync(order.Id, World.Agent1Id, VerificationOutcome.Unreachable);
        }

        var fourth = await CallAsync(order.Id, World.Agent1Id, VerificationOutcome.Confirmed);

        Assert.False(fourth.Succeeded);
        Assert.Contains("already Cancelled", fourth.Error);
    }

    [Fact]
    public async Task Confirming_reserves_stock_and_cancelling_restores_it()
    {
        var before = await StockAsync(World.Product2Id);
        var order = await ConfirmedOrderAsync(NewPhone(), World.GulbergId, (World.Product2Id, 3));
        Assert.Equal(before - 3, await StockAsync(World.Product2Id));

        await using (var s = NewScope())
        {
            var cancel = await s.Orders.CancelOrderAsync(order.Id, "Customer moved abroad", await RowVersionAsync(order.Id));
            Assert.True(cancel.Succeeded, cancel.Error);
        }

        Assert.Equal(before, await StockAsync(World.Product2Id));
    }

    [Fact]
    public async Task Agent_cannot_call_an_order_given_to_another_agent()
    {
        var order = await CreateOrderAsync(NewPhone(), World.GulbergId, (World.Product1Id, 1));
        await AssignAgentAsync(order.Id, World.Agent1Id);

        var result = await CallAsync(order.Id, World.Agent2Id, VerificationOutcome.Confirmed);

        Assert.True(result.IsForbidden); // R5
    }
}
