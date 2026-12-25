using CODGuard.Core.Enums;

namespace CODGuard.Core.Rules;

/// <summary>R2 and the R8 high-risk rule, as a pure function (no database), so it is easy to test and explain.</summary>
public static class DispatchRules
{
    /// <returns>null when the order may be dispatched; otherwise the reason it may not.</returns>
    public static string? Check(OrderStatus status, RiskLevel risk, decimal advancePaid, decimal deliveryCharge, string? overrideNote)
    {
        if (status != OrderStatus.Confirmed)
        {
            return $"Only Confirmed orders can be dispatched. This order is {status}.";
        }

        if (risk == RiskLevel.High && advancePaid < deliveryCharge && string.IsNullOrWhiteSpace(overrideNote))
        {
            return $"High-risk order: collect at least Rs {deliveryCharge:N0} advance (the delivery charge) " +
                   "or write an override note explaining why it is safe to send.";
        }

        return null;
    }
}

/// <summary>R6 as a pure function: the order status after a delivery attempt.</summary>
public static class DeliveryRules
{
    /// <param name="attemptNo">1-based number of the attempt being logged.</param>
    /// <param name="maxAttempts">Configured maximum (2).</param>
    public static OrderStatus Next(DeliveryOutcome outcome, int attemptNo, int maxAttempts) =>
        outcome switch
        {
            DeliveryOutcome.Delivered => OrderStatus.Delivered,
            // Refused or Rescheduled: another attempt if any is left, otherwise the parcel goes back.
            _ when attemptNo >= maxAttempts => OrderStatus.Returned,
            _ => OrderStatus.Dispatched,
        };
}
