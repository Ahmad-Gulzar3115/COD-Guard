using CODGuard.Core.Models;
using CODGuard.Core.Rules;

namespace CODGuard.Tests;

/// <summary>CLAUDE.md metric formulas (Step 11).</summary>
public class ReportMathTests
{
    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(5, 0, null)]
    [InlineData(0, 4, 0.0)]
    [InlineData(3, 4, 75.0)]
    [InlineData(1, 3, 33.3)]
    [InlineData(2, 3, 66.7)]
    [InlineData(4, 4, 100.0)]
    public void Percent_rounds_to_one_decimal_and_is_null_without_a_base(int part, int whole, double? expected)
    {
        Assert.Equal(expected, ReportMath.Percent(part, whole));
    }

    [Fact]
    public void Savings_is_cancelled_times_courier_cost()
    {
        Assert.Equal(900m, ReportMath.Savings(3, 300m));
        Assert.Equal(0m, ReportMath.Savings(0, 300m));
        Assert.Equal(0m, ReportMath.Savings(-2, 300m));
    }

    [Fact]
    public void Summary_rates_follow_the_definitions()
    {
        // 10 orders; 8 verified of which 6 confirmed; 5 dispatched: 3 delivered, 1 returned, 1 in transit; 2 cancelled.
        var s = new ReportSummary(Orders: 10, Verified: 8, Confirmed: 6, Dispatched: 5, Delivered: 3, Returned: 1,
            CancelledBeforeDispatch: 2, RoundTripCourierCost: 300m);

        Assert.Equal(75.0, s.ConfirmationRate);
        Assert.Equal(60.0, s.DeliverySuccess);
        Assert.Equal(20.0, s.Rto);
        Assert.Equal(1, s.InTransit);
        Assert.Equal(600m, s.EstimatedSavings);
    }

    [Fact]
    public void Rider_row_disputed_rate_and_reliability()
    {
        var r = new RiderReportRow("id", "Usman", Dispatched: 4, Delivered: 2, Returned: 1, Refusals: 4, Denied: 1);

        Assert.Equal(25.0, r.DisputedRefusalRate);
        Assert.Equal(75.0, r.Reliability);
        Assert.Equal(50.0, r.DeliverySuccess);
        Assert.Equal(25.0, r.Rto);
    }

    [Fact]
    public void Rider_without_refusals_has_no_disputed_rate()
    {
        var r = new RiderReportRow("id", "Hamza", 2, 2, 0, 0, 0);

        Assert.Null(r.DisputedRefusalRate);
        Assert.Null(r.Reliability);
    }
}
