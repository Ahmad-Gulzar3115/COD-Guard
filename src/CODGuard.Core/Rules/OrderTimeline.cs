using CODGuard.Core.Enums;

namespace CODGuard.Core.Rules;

public enum TimelineState { Done, Current, Problem, Upcoming }

/// <summary>A confirmation call as the customer may see it (no agent name or notes).</summary>
public sealed record TimelineCall(int AttemptNo, VerificationOutcome Outcome, DateTime AtUtc);

/// <summary>A delivery attempt as the customer may see it (no rider name or phone).</summary>
public sealed record TimelineDelivery(int AttemptNo, DeliveryOutcome Outcome, DateTime AtUtc, string? Reason, DisputeResponse? Dispute);

public sealed record TimelineStep(string Title, string? Detail, DateTime? AtUtc, TimelineState State);

/// <summary>
/// Customer order timeline: Placed → confirmation calls → Confirmed/Cancelled → Dispatched →
/// delivery attempts → Delivered/Returned, followed by what happens next. Pure, so it is unit-tested.
/// </summary>
public static class OrderTimeline
{
    public static IReadOnlyList<TimelineStep> Build(
        OrderStatus status,
        DateTime createdAtUtc,
        IReadOnlyList<TimelineCall> calls,
        IReadOnlyList<TimelineDelivery> deliveries)
    {
        var steps = new List<TimelineStep>
        {
            new("Order placed", null, createdAtUtc, TimelineState.Done),
        };

        foreach (var c in calls.OrderBy(c => c.AttemptNo))
        {
            steps.Add(c.Outcome switch
            {
                VerificationOutcome.Confirmed => new TimelineStep("Order confirmed", "You confirmed the order on our call.", c.AtUtc, TimelineState.Done),
                VerificationOutcome.Unreachable => new TimelineStep("We couldn't reach you", $"Confirmation call {c.AttemptNo}.", c.AtUtc, TimelineState.Problem),
                _ => new TimelineStep("Order cancelled on our call", null, c.AtUtc, TimelineState.Problem),
            });
        }

        switch (status)
        {
            case OrderStatus.Pending:
                steps.Add(new("Confirmation call", "Our team will call you to confirm the order.", null, TimelineState.Current));
                AddUpcoming(steps, dispatch: true);
                return steps;

            case OrderStatus.Cancelled:
                var cancelledOnCall = calls.Any(c => c.Outcome == VerificationOutcome.Cancelled);
                if (!cancelledOnCall)
                {
                    var unreachable = calls.Count(c => c.Outcome == VerificationOutcome.Unreachable);
                    var lastIsUnreachable = calls.OrderBy(c => c.AttemptNo).LastOrDefault()?.Outcome == VerificationOutcome.Unreachable;
                    steps.Add(new("Order cancelled",
                        lastIsUnreachable && unreachable >= 1
                            ? $"We could not reach you after {unreachable} call{(unreachable == 1 ? "" : "s")}."
                            : "The order was cancelled by the shop.",
                        null, TimelineState.Problem));
                }
                return steps;

            case OrderStatus.Confirmed:
                steps.Add(new("Packing and dispatch", "Your order is being prepared for the rider.", null, TimelineState.Current));
                AddUpcoming(steps, dispatch: false);
                return steps;
        }

        // Dispatched, Delivered or Returned.
        steps.Add(new("Dispatched", "Your parcel is with our rider.", null, TimelineState.Done));

        foreach (var d in deliveries.OrderBy(d => d.AttemptNo))
        {
            steps.Add(d.Outcome switch
            {
                DeliveryOutcome.Delivered => new TimelineStep("Delivered", "Thank you for your order!", d.AtUtc, TimelineState.Done),
                DeliveryOutcome.Rescheduled => new TimelineStep("Delivery rescheduled", d.Reason, d.AtUtc, TimelineState.Done),
                _ => new TimelineStep("Rider reported a refusal", RefusalDetail(d), d.AtUtc, TimelineState.Problem),
            });
        }

        if (status == OrderStatus.Dispatched)
        {
            var lastRefused = deliveries.OrderBy(d => d.AttemptNo).LastOrDefault()?.Outcome == DeliveryOutcome.Refused;
            steps.Add(new(lastRefused ? "Next delivery attempt" : "Out for delivery",
                lastRefused ? "The shop will decide whether to try again." : "Please keep your phone on and the cash ready.",
                null, TimelineState.Current));
        }
        else if (status == OrderStatus.Returned)
        {
            steps.Add(new("Returned to the shop", "The parcel was not delivered and has gone back to the shop.", null, TimelineState.Problem));
        }

        return steps;
    }

    private static string RefusalDetail(TimelineDelivery d)
    {
        var reason = string.IsNullOrWhiteSpace(d.Reason) ? "" : $"Rider's note: \"{d.Reason}\". ";
        var answer = d.Dispute switch
        {
            DisputeResponse.CustomerDeniedRefusal => "You told us the rider never came; the shop is checking with the rider.",
            DisputeResponse.CustomerConfirmedRefusal => "You confirmed that you refused the parcel.",
            DisputeResponse.Expired => "No answer was given in time.",
            DisputeResponse.Pending => "Please tell us if this is correct.",
            _ => "",
        };
        return (reason + answer).Trim();
    }

    private static void AddUpcoming(List<TimelineStep> steps, bool dispatch)
    {
        if (dispatch)
        {
            steps.Add(new("Dispatch", null, null, TimelineState.Upcoming));
        }
        steps.Add(new("Delivery", null, null, TimelineState.Upcoming));
    }
}
