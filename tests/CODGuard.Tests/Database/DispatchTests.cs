using CODGuard.Core.Enums;
using CODGuard.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Tests.Database;

/// <summary>R2 and R4 through DispatchService, plus the rider-side ownership check, against a real database.</summary>
public class DispatchTests : ServiceTestBase
{
    public DispatchTests(TestDatabase world) : base(world) { }

    private async Task<(bool Succeeded, string? Error)> TryDispatchAsync(int orderId, string riderId)
    {
        await using var s = NewScope();
        var r = await s.Dispatch.DispatchAsync(new DispatchCommand(orderId, riderId, null, null, await RowVersionAsync(orderId)));
        return (r.Succeeded, r.Error);
    }

    private async Task<(OrderStatus Status, string? RiderId)> StateAsync(int orderId)
    {
        await using var db = World.NewContext();
        var o = await db.Orders.Where(x => x.Id == orderId).Select(x => new { x.Status, x.AssignedRiderId }).FirstAsync();
        return (o.Status, o.AssignedRiderId);
    }

    [Fact]
    public async Task Rider_who_does_not_cover_the_area_is_refused()
    {
        var order = await ConfirmedOrderAsync(NewPhone(), World.GulbergId, (World.Product1Id, 1));

        var result = await TryDispatchAsync(order.Id, World.RiderBId); // B covers Johar Town and Model Town only

        Assert.False(result.Succeeded);
        Assert.Contains("does not cover Gulberg", result.Error);
        Assert.Equal((OrderStatus.Confirmed, null), await StateAsync(order.Id));
    }

    [Fact]
    public async Task Rider_who_covers_the_area_gets_the_parcel()
    {
        var order = await ConfirmedOrderAsync(NewPhone(), World.ModelTownId, (World.Product1Id, 1));

        var result = await TryDispatchAsync(order.Id, World.RiderBId); // both riders cover Model Town

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal((OrderStatus.Dispatched, World.RiderBId), await StateAsync(order.Id));
    }

    [Fact]
    public async Task Pending_order_cannot_be_dispatched()
    {
        var order = await CreateOrderAsync(NewPhone(), World.GulbergId, (World.Product1Id, 1));

        var result = await TryDispatchAsync(order.Id, World.RiderAId);

        Assert.False(result.Succeeded);
        Assert.Contains("Only Confirmed orders can be dispatched", result.Error); // R2
    }

    [Fact]
    public async Task Rider_cannot_mark_a_parcel_given_to_another_rider()
    {
        var order = await ConfirmedOrderAsync(NewPhone(), World.GulbergId, (World.Product1Id, 1));
        await DispatchAsync(order.Id, World.RiderAId);

        await using var s = NewScope();
        var result = await s.Delivery.LogAttemptAsync(order.Id, World.RiderBId, DeliveryOutcome.Delivered, null, await RowVersionAsync(order.Id));

        Assert.True(result.IsForbidden); // R4
    }
}
