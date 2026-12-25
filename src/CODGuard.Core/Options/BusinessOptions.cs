namespace CODGuard.Core.Options;

/// <summary>
/// Business settings bound from the "Business" configuration section. Never hard-coded in services.
/// Step 6 adds the risk points and thresholds here.
/// </summary>
public class BusinessOptions
{
    public const string SectionName = "Business";

    /// <summary>Delivery charge added to an order when the admin does not enter one (Rs).</summary>
    public decimal DefaultDeliveryCharge { get; set; } = 250m;

    /// <summary>R1: an identical order from the same phone within this many minutes is blocked.</summary>
    public int DuplicateBlockMinutes { get; set; } = 10;

    /// <summary>R1: same phone + same product within this many hours is flagged "Possible duplicate".</summary>
    public int DuplicateFlagHours { get; set; } = 24;

    /// <summary>Largest quantity of one product on one order.</summary>
    public int MaxQuantityPerItem { get; set; } = 50;

    /// <summary>Shop name used in the confirmation message the agent sends the customer.</summary>
    public string ShopName { get; set; } = "CODGuard Demo Store";

    /// <summary>R3: verification calls allowed per order; the last Unreachable auto-cancels it.</summary>
    public int MaxVerificationAttempts { get; set; } = 3;

    /// <summary>R6: delivery attempts allowed per order; an undelivered last attempt returns the parcel.</summary>
    public int MaxDeliveryAttempts { get; set; } = 2;

    /// <summary>Reports: courier cost of sending a parcel out and back (Rs); savings = cancelled before dispatch × this.</summary>
    public decimal RoundTripCourierCost { get; set; } = 300m;
}
