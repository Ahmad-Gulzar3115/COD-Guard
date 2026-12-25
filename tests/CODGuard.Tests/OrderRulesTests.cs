using CODGuard.Core.Enums;
using CODGuard.Core.Rules;

namespace CODGuard.Tests;

/// <summary>R2 + R8 dispatch rule and the R6 delivery status table.</summary>
public class OrderRulesTests
{
    [Theory]
    [InlineData(OrderStatus.Pending)]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Dispatched)]
    [InlineData(OrderStatus.Delivered)]
    [InlineData(OrderStatus.Returned)]
    public void Only_confirmed_orders_can_be_dispatched(OrderStatus status)
    {
        var error = DispatchRules.Check(status, RiskLevel.Low, 0, 250, null);

        Assert.NotNull(error);
        Assert.Contains("Only Confirmed orders", error);
    }

    [Theory]
    [InlineData(RiskLevel.Low)]
    [InlineData(RiskLevel.Medium)]
    public void Low_and_medium_risk_need_no_advance(RiskLevel risk)
    {
        Assert.Null(DispatchRules.Check(OrderStatus.Confirmed, risk, 0, 250, null));
    }

    [Theory]
    [InlineData(0, null, false)]
    [InlineData(249, null, false)]
    [InlineData(250, null, true)]    // advance equal to the delivery charge is enough
    [InlineData(400, null, true)]
    [InlineData(0, "  ", false)]     // a blank note is not an override
    [InlineData(0, "Repeat customer, verified on video call", true)]
    public void High_risk_needs_advance_or_override(decimal advance, string? note, bool allowed)
    {
        var error = DispatchRules.Check(OrderStatus.Confirmed, RiskLevel.High, advance, 250, note);

        Assert.Equal(allowed, error is null);
        if (!allowed)
        {
            Assert.Contains("Rs 250", error);
        }
    }

    [Theory]
    [InlineData(DeliveryOutcome.Delivered, 1, OrderStatus.Delivered)]
    [InlineData(DeliveryOutcome.Delivered, 2, OrderStatus.Delivered)]
    [InlineData(DeliveryOutcome.Refused, 1, OrderStatus.Dispatched)]
    [InlineData(DeliveryOutcome.Refused, 2, OrderStatus.Returned)]
    [InlineData(DeliveryOutcome.Rescheduled, 1, OrderStatus.Dispatched)]
    [InlineData(DeliveryOutcome.Rescheduled, 2, OrderStatus.Returned)]
    public void Delivery_status_table(DeliveryOutcome outcome, int attemptNo, OrderStatus expected)
    {
        Assert.Equal(expected, DeliveryRules.Next(outcome, attemptNo, maxAttempts: 2));
    }

    [Fact]
    public void Max_attempts_comes_from_configuration()
    {
        Assert.Equal(OrderStatus.Dispatched, DeliveryRules.Next(DeliveryOutcome.Refused, 2, maxAttempts: 3));
        Assert.Equal(OrderStatus.Returned, DeliveryRules.Next(DeliveryOutcome.Refused, 1, maxAttempts: 1));
    }
}
