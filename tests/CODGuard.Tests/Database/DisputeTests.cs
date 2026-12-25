using CODGuard.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Tests.Database;

/// <summary>
/// R7 end to end: a refusal creates a dispute; a DENIED refusal counts against the rider (R12),
/// while a confirmed or expired one counts against the customer's risk (R8).
/// </summary>
public class DisputeTests : ServiceTestBase
{
    public DisputeTests(TestDatabase world) : base(world) { }

    /// <summary>Confirmed, dispatched with rider A and refused by rider A. Returns the dispute id.</summary>
    private async Task<int> RefusedParcelAsync(string phone)
    {
        var order = await ConfirmedOrderAsync(phone, World.GulbergId, (World.Product1Id, 1));
        await DispatchAsync(order.Id, World.RiderAId);
        Clock.Advance(TimeSpan.FromHours(4));

        await using var s = NewScope();
        var refused = await s.Delivery.LogAttemptAsync(order.Id, World.RiderAId, DeliveryOutcome.Refused,
            "Customer refused at the door", await RowVersionAsync(order.Id));
        Assert.True(refused.Succeeded, refused.Error);

        return await s.Db.RefusalDisputes
            .Where(d => d.DeliveryAttempt.OrderId == order.Id)
            .Select(d => d.Id)
            .SingleAsync(); // exactly one dispute per refused attempt
    }

    private async Task AnswerThroughLinkAsync(int disputeId, bool customerConfirmsRefusal)
    {
        await using var s = NewScope();
        var link = await s.Disputes.IssueLinkAsync(disputeId, "https://example.test");
        Assert.True(link.Succeeded, link.Error);

        var answer = await s.Disputes.AnswerByTokenAsync(link.Value!.Token, customerConfirmsRefusal, "answered in test");
        Assert.True(answer.Succeeded, answer.Error);
    }

    /// <summary>Risk reasons of a NEW order by the same customer (another product, so R1 stays out of it).</summary>
    private async Task<string> NextOrderReasonsAsync(string phone)
    {
        Clock.Advance(TimeSpan.FromHours(1));
        var next = await CreateOrderAsync(phone, World.GulbergId, (World.Product2Id, 1));
        return await RiskReasonsAsync(next.Id) ?? string.Empty;
    }

    /// <summary>Rider A's refusals and denied disputes so far (other tests in this class add some too).</summary>
    private async Task<(int Refusals, int Denied)> RiderAStatsAsync()
    {
        await using var s = NewScope();
        var row = (await s.Disputes.GetRiderReliabilityAsync()).SingleOrDefault(r => r.RiderId == World.RiderAId);
        return row is null ? (0, 0) : (row.Refusals, row.Denied);
    }

    [Fact]
    public async Task Denied_refusal_counts_against_the_rider_not_the_customer()
    {
        var phone = NewPhone();
        var before = await RiderAStatsAsync();
        var disputeId = await RefusedParcelAsync(phone);

        await AnswerThroughLinkAsync(disputeId, customerConfirmsRefusal: false); // "No, the rider never came"

        Assert.DoesNotContain("verified refusal", await NextOrderReasonsAsync(phone));
        var after = await RiderAStatsAsync();
        Assert.Equal(before.Refusals + 1, after.Refusals);
        Assert.Equal(before.Denied + 1, after.Denied);
    }

    [Fact]
    public async Task Confirmed_refusal_counts_against_the_customer()
    {
        var phone = NewPhone();
        var disputeId = await RefusedParcelAsync(phone);

        await AnswerThroughLinkAsync(disputeId, customerConfirmsRefusal: true); // "Yes, I refused"

        Assert.Contains("1 verified refusal(s) by this customer", await NextOrderReasonsAsync(phone));
    }

    [Fact]
    public async Task Unanswered_dispute_expires_and_counts_against_the_customer()
    {
        var phone = NewPhone();
        var disputeId = await RefusedParcelAsync(phone);

        Clock.Advance(TimeSpan.FromHours(49)); // past the 48-hour link
        await using (var s = NewScope())
        {
            await s.Disputes.RunMaintenanceAsync();
            var response = await s.Db.RefusalDisputes.Where(d => d.Id == disputeId).Select(d => d.Response).FirstAsync();
            Assert.Equal(DisputeResponse.Expired, response);
        }

        Assert.Contains("1 verified refusal(s) by this customer", await NextOrderReasonsAsync(phone));
    }

    [Fact]
    public async Task Dispute_link_works_only_once()
    {
        var disputeId = await RefusedParcelAsync(NewPhone());

        await using var s = NewScope();
        var link = await s.Disputes.IssueLinkAsync(disputeId, "https://example.test");
        var first = await s.Disputes.AnswerByTokenAsync(link.Value!.Token, false, null);
        var second = await s.Disputes.AnswerByTokenAsync(link.Value.Token, true, null);

        Assert.True(first.Succeeded);
        Assert.False(second.Succeeded);
    }
}
