using CODGuard.Core.Enums;
using CODGuard.Core.Options;
using CODGuard.Core.Risk;

namespace CODGuard.Tests;

/// <summary>R8: each rule, its points and reason, the cap, the level boundaries and configurable options.</summary>
public class RiskCalculatorTests
{
    private static readonly RiskOptions Defaults = new();

    /// <summary>A clean order that matches no rule: returning customer, good address, small total.</summary>
    private static RiskFacts Clean() => new()
    {
        AddressLine = "House 12, Street 4, Block C, Gulberg III",
        Landmark = "Near Liberty Market",
        IsNewCustomer = false,
        OrderTotal = 3000m,
        AreaName = "Gulberg",
    };

    [Fact]
    public void Clean_order_is_low_with_no_reasons()
    {
        var r = RiskCalculator.Calculate(Clean(), Defaults);

        Assert.Equal(0, r.Score);
        Assert.Equal(RiskLevel.Low, r.Level);
        Assert.Empty(r.Reasons);
        Assert.Null(r.ReasonsText);
    }

    [Fact]
    public void Each_verified_refusal_adds_25()
    {
        var r = RiskCalculator.Calculate(Clean() with { VerifiedRefusals = 2 }, Defaults);

        Assert.Equal(50, r.Score);
        Assert.Contains(r.Reasons, x => x.StartsWith("2 verified refusal(s)") && x.EndsWith("(+50)"));
    }

    [Fact]
    public void Possible_duplicate_adds_20_and_names_the_order()
    {
        var r = RiskCalculator.Calculate(Clean() with { DuplicateOfOrderNo = "CG-261218-0001" }, Defaults);

        Assert.Equal(20, r.Score);
        Assert.Contains(r.Reasons, x => x.Contains("CG-261218-0001") && x.EndsWith("(+20)"));
    }

    [Fact]
    public void Missing_landmark_adds_15()
    {
        var r = RiskCalculator.Calculate(Clean() with { Landmark = " " }, Defaults);

        Assert.Equal(15, r.Score);
        Assert.Contains(r.Reasons, x => x.StartsWith("Landmark is missing"));
    }

    [Fact]
    public void Short_address_adds_15_once_even_without_landmark()
    {
        var shortOnly = RiskCalculator.Calculate(Clean() with { AddressLine = "H 12" }, Defaults);
        var both = RiskCalculator.Calculate(Clean() with { AddressLine = "H 12", Landmark = null }, Defaults);

        Assert.Equal(15, shortOnly.Score);
        Assert.Contains(shortOnly.Reasons, x => x.StartsWith("Address line is very short (4 characters)"));
        Assert.Equal(15, both.Score); // one address rule, not double-counted
    }

    [Theory]
    [InlineData(true, 6000, 15)]
    [InlineData(true, 5000, 0)]   // must be ABOVE the threshold
    [InlineData(false, 9000, 0)]  // returning customer
    public void New_customer_high_value(bool isNew, decimal total, int expected)
    {
        var r = RiskCalculator.Calculate(Clean() with { IsNewCustomer = isNew, OrderTotal = total }, Defaults);

        Assert.Equal(expected, r.Score);
    }

    [Theory]
    [InlineData(40.0, 15)]
    [InlineData(35.0, 0)]   // must be ABOVE 35%
    [InlineData(null, 0)]   // too few dispatched parcels to judge
    public void Area_rto(double? rto, int expected)
    {
        var r = RiskCalculator.Calculate(Clean() with { AreaRtoPercent = rto }, Defaults);

        Assert.Equal(expected, r.Score);
        if (expected > 0)
        {
            Assert.Contains(r.Reasons, x => x.Contains("Gulberg") && x.Contains("40%"));
        }
    }

    [Fact]
    public void Each_unreachable_attempt_adds_10()
    {
        var r = RiskCalculator.Calculate(Clean() with { UnreachableAttempts = 2 }, Defaults);

        Assert.Equal(20, r.Score);
        Assert.Contains(r.Reasons, x => x.StartsWith("2 unreachable call attempt(s)"));
    }

    [Fact]
    public void Rules_add_up_and_reasons_are_one_per_line()
    {
        var facts = Clean() with { DuplicateOfOrderNo = "CG-1", Landmark = null, UnreachableAttempts = 1 };

        var r = RiskCalculator.Calculate(facts, Defaults);

        Assert.Equal(20 + 15 + 10, r.Score);
        Assert.Equal(RiskLevel.Medium, r.Level);
        Assert.Equal(3, r.ReasonsText!.Split('\n').Length);
    }

    [Fact]
    public void Score_is_capped_at_100()
    {
        var facts = Clean() with { VerifiedRefusals = 4, DuplicateOfOrderNo = "CG-1", UnreachableAttempts = 3 };

        var r = RiskCalculator.Calculate(facts, Defaults);

        Assert.Equal(100, r.Score);
        Assert.Equal(RiskLevel.High, r.Level);
    }

    [Theory]
    [InlineData(0, RiskLevel.Low)]
    [InlineData(29, RiskLevel.Low)]
    [InlineData(30, RiskLevel.Medium)]
    [InlineData(59, RiskLevel.Medium)]
    [InlineData(60, RiskLevel.High)]
    [InlineData(100, RiskLevel.High)]
    public void Level_boundaries(int score, RiskLevel expected)
    {
        Assert.Equal(expected, RiskCalculator.LevelFor(score, Defaults));
    }

    [Fact]
    public void Points_and_thresholds_come_from_options()
    {
        var options = new RiskOptions { DuplicatePoints = 40, MediumFrom = 10, HighFrom = 40 };

        var r = RiskCalculator.Calculate(Clean() with { DuplicateOfOrderNo = "CG-1" }, options);

        Assert.Equal(40, r.Score);
        Assert.Equal(RiskLevel.High, r.Level);
        Assert.Contains(r.Reasons, x => x.EndsWith("(+40)"));
    }
}
