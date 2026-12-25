using CODGuard.Core.Enums;
using CODGuard.Core.Rules;

namespace CODGuard.Tests;

/// <summary>Customer tracking timeline (Step 10).</summary>
public class OrderTimelineTests
{
    private static readonly DateTime T0 = new(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc);
    private static readonly TimelineCall Confirmed = new(1, VerificationOutcome.Confirmed, T0.AddHours(1));

    private static string[] Titles(IReadOnlyList<TimelineStep> s) => s.Select(x => x.Title).ToArray();

    [Fact]
    public void Pending_order_waits_for_the_call()
    {
        var steps = OrderTimeline.Build(OrderStatus.Pending, T0, [], []);

        Assert.Equal(["Order placed", "Confirmation call", "Dispatch", "Delivery"], Titles(steps));
        Assert.Equal(TimelineState.Current, steps[1].State);
        Assert.Equal(TimelineState.Upcoming, steps[^1].State);
    }

    [Fact]
    public void Three_unreachable_calls_then_cancelled()
    {
        var calls = Enumerable.Range(1, 3).Select(n => new TimelineCall(n, VerificationOutcome.Unreachable, T0.AddHours(n))).ToList();

        var steps = OrderTimeline.Build(OrderStatus.Cancelled, T0, calls, []);

        Assert.Equal(["Order placed", "We couldn't reach you", "We couldn't reach you", "We couldn't reach you", "Order cancelled"], Titles(steps));
        Assert.Contains("after 3 calls", steps[^1].Detail);
        Assert.Equal(TimelineState.Problem, steps[^1].State);
    }

    [Fact]
    public void Cancelled_by_customer_on_call_adds_no_second_cancel_step()
    {
        var steps = OrderTimeline.Build(OrderStatus.Cancelled, T0, [new(1, VerificationOutcome.Cancelled, T0.AddHours(1))], []);

        Assert.Equal(["Order placed", "Order cancelled on our call"], Titles(steps));
    }

    [Fact]
    public void Shop_cancel_after_confirmation_says_cancelled_by_the_shop()
    {
        var steps = OrderTimeline.Build(OrderStatus.Cancelled, T0, [Confirmed], []);

        Assert.Equal("The order was cancelled by the shop.", steps[^1].Detail);
    }

    [Fact]
    public void Confirmed_order_is_being_packed()
    {
        var steps = OrderTimeline.Build(OrderStatus.Confirmed, T0, [Confirmed], []);

        Assert.Equal(["Order placed", "Order confirmed", "Packing and dispatch", "Delivery"], Titles(steps));
    }

    [Fact]
    public void Delivered_order_ends_with_delivered()
    {
        var steps = OrderTimeline.Build(OrderStatus.Delivered, T0, [Confirmed],
            [new(1, DeliveryOutcome.Delivered, T0.AddDays(1), null, null)]);

        Assert.Equal(["Order placed", "Order confirmed", "Dispatched", "Delivered"], Titles(steps));
        Assert.All(steps, s => Assert.Equal(TimelineState.Done, s.State));
    }

    [Fact]
    public void Two_refusals_then_returned_show_each_dispute_answer()
    {
        var steps = OrderTimeline.Build(OrderStatus.Returned, T0, [Confirmed],
        [
            new(1, DeliveryOutcome.Refused, T0.AddDays(1), "Not home", DisputeResponse.CustomerDeniedRefusal),
            new(2, DeliveryOutcome.Refused, T0.AddDays(2), null, DisputeResponse.Expired),
        ]);

        Assert.Equal(["Order placed", "Order confirmed", "Dispatched", "Rider reported a refusal", "Rider reported a refusal", "Returned to the shop"], Titles(steps));
        Assert.Contains("Not home", steps[3].Detail);
        Assert.Contains("rider never came", steps[3].Detail);
        Assert.Contains("No answer", steps[4].Detail);
    }

    [Fact]
    public void Dispatched_after_a_refusal_waits_for_next_attempt()
    {
        var steps = OrderTimeline.Build(OrderStatus.Dispatched, T0, [Confirmed],
            [new(1, DeliveryOutcome.Refused, T0.AddDays(1), null, DisputeResponse.Pending)]);

        Assert.Equal("Next delivery attempt", steps[^1].Title);
        Assert.Equal(TimelineState.Current, steps[^1].State);
        Assert.Contains("Please tell us", steps[^2].Detail);
    }

    [Fact]
    public void Dispatched_without_attempts_is_out_for_delivery()
    {
        var steps = OrderTimeline.Build(OrderStatus.Dispatched, T0, [Confirmed], []);

        Assert.Equal(["Order placed", "Order confirmed", "Dispatched", "Out for delivery"], Titles(steps));
    }
}
