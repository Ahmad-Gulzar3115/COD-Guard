using System.Globalization;
using CODGuard.Core.Common;
using CODGuard.Core.Enums;
using CODGuard.Core.Helpers;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Core.Options;
using CODGuard.Core.Rules;
using CODGuard.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CODGuard.Services;

/// <summary>
/// R7 refusal disputes (hashed single-use tokens, 48 h expiry), R6 reattempt window and auto-return,
/// R12 rider reliability. Tokens are never stored or logged; only their SHA-256 hash is.
/// </summary>
public class DisputeService : IDisputeService
{
    private const string StaleMessage =
        "This order was changed by someone else after you opened the page. The page has been reloaded; please try again.";

    private readonly AppDbContext _db;
    private readonly StockService _stock;
    private readonly DisputeOptions _options;
    private readonly BusinessOptions _business;
    private readonly TimeProvider _time;
    private readonly ILogger<DisputeService> _logger;

    public DisputeService(
        AppDbContext db,
        StockService stock,
        IOptionsMonitor<DisputeOptions> options,
        IOptionsMonitor<BusinessOptions> business,
        TimeProvider time,
        ILogger<DisputeService> logger)
    {
        // IOptionsMonitor (not Snapshot) so the singleton-scoped background job can also use this service.
        _db = db;
        _stock = stock;
        _options = options.CurrentValue;
        _business = business.CurrentValue;
        _time = time;
        _logger = logger;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    // ------------------------------------------------------------------ public page

    public async Task<DisputeLookupResult> LookupAsync(string token)
    {
        if (!DisputeToken.LooksValid(token))
        {
            return new DisputeLookupResult(DisputeLookup.NotFound, null);
        }

        var hash = DisputeToken.Hash(token);
        var d = await _db.RefusalDisputes
            .Where(x => x.TokenHash == hash)
            .Select(x => new
            {
                x.Id, x.Response, x.ExpiresAt,
                x.DeliveryAttempt.Order.OrderNo,
                x.DeliveryAttempt.Order.Customer.Phone,
                x.DeliveryAttempt.AttemptedAt,
                x.DeliveryAttempt.Reason,
            })
            .FirstOrDefaultAsync();

        if (d is null)
        {
            return new DisputeLookupResult(DisputeLookup.NotFound, null);
        }

        var view = new DisputeView(d.OrderNo, PhoneNormalizer.Mask(d.Phone), d.AttemptedAt, d.Reason, d.ExpiresAt);

        if (d.Response == DisputeResponse.Pending && Now >= d.ExpiresAt)
        {
            // Expire on access, so the page is right even between background runs.
            await _db.RefusalDisputes
                .Where(x => x.Id == d.Id && x.Response == DisputeResponse.Pending)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Response, DisputeResponse.Expired));
            return new DisputeLookupResult(DisputeLookup.Expired, view);
        }

        return d.Response switch
        {
            DisputeResponse.Pending => new DisputeLookupResult(DisputeLookup.Open, view),
            DisputeResponse.Expired => new DisputeLookupResult(DisputeLookup.Expired, view),
            _ => new DisputeLookupResult(DisputeLookup.AlreadyAnswered, view),
        };
    }

    public async Task<ServiceResult<DisputeResponse>> AnswerByTokenAsync(string token, bool customerConfirmsRefusal, string? comment)
    {
        var lookup = await LookupAsync(token);
        if (lookup.Status != DisputeLookup.Open)
        {
            return ServiceResult<DisputeResponse>.Fail(MessageFor(lookup.Status));
        }

        var hash = DisputeToken.Hash(token);
        var id = await _db.RefusalDisputes.Where(x => x.TokenHash == hash).Select(x => x.Id).FirstAsync();
        return await AnswerAsync(id, customerConfirmsRefusal, comment, "public link");
    }

    public async Task<WorkResult<DisputeResponse>> AnswerAsCustomerAsync(int disputeId, string userId, bool customerConfirmsRefusal, string? comment)
    {
        var owner = await _db.RefusalDisputes
            .Where(x => x.Id == disputeId)
            .Select(x => new { x.DeliveryAttempt.Order.Customer.UserId })
            .FirstOrDefaultAsync();
        if (owner is null)
        {
            return WorkResult<DisputeResponse>.Fail("Dispute not found.");
        }
        if (owner.UserId != userId)
        {
            return WorkResult<DisputeResponse>.Forbidden(); // R11
        }

        var result = await AnswerAsync(disputeId, customerConfirmsRefusal, comment, "customer dashboard");
        return result.Succeeded ? WorkResult<DisputeResponse>.Ok(result.Value) : WorkResult<DisputeResponse>.Fail(result.Error!);
    }

    /// <summary>
    /// Single use, race-free: one conditional UPDATE (… WHERE Response = Pending AND ExpiresAt > now).
    /// If two answers arrive together, exactly one updates the row; the other gets "already answered".
    /// </summary>
    private async Task<ServiceResult<DisputeResponse>> AnswerAsync(int disputeId, bool confirms, string? comment, string channel)
    {
        comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        if (comment is { Length: > 500 })
        {
            return ServiceResult<DisputeResponse>.Fail("The comment can be at most 500 characters.");
        }

        var response = confirms ? DisputeResponse.CustomerConfirmedRefusal : DisputeResponse.CustomerDeniedRefusal;
        var now = Now;
        var updated = await _db.RefusalDisputes
            .Where(x => x.Id == disputeId && x.Response == DisputeResponse.Pending && x.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Response, response)
                .SetProperty(x => x.RespondedAt, now)
                .SetProperty(x => x.CustomerComment, comment));

        if (updated == 0)
        {
            var state = await _db.RefusalDisputes.Where(x => x.Id == disputeId).Select(x => x.Response).FirstAsync();
            return ServiceResult<DisputeResponse>.Fail(MessageFor(state == DisputeResponse.Pending ? DisputeLookup.Expired
                : state == DisputeResponse.Expired ? DisputeLookup.Expired : DisputeLookup.AlreadyAnswered));
        }

        _logger.LogInformation("Dispute {DisputeId} answered via {Channel}: {Response}", disputeId, channel, response);
        return ServiceResult<DisputeResponse>.Ok(response);
    }

    public static string MessageFor(DisputeLookup status) => status switch
    {
        DisputeLookup.AlreadyAnswered => "This question has already been answered. Thank you, your answer was recorded.",
        DisputeLookup.Expired => "This link has expired. If you have a problem with your order, please contact the shop.",
        _ => "This link is not valid. Please check that you opened the full link from your message.",
    };

    // ------------------------------------------------------------------ admin

    public async Task<ServiceResult<IssuedDisputeLink>> IssueLinkAsync(int disputeId, string linkBaseUrl)
    {
        var dispute = await _db.RefusalDisputes
            .Include(x => x.DeliveryAttempt).ThenInclude(a => a.Order).ThenInclude(o => o.Customer)
            .FirstOrDefaultAsync(x => x.Id == disputeId);
        if (dispute is null)
        {
            return ServiceResult<IssuedDisputeLink>.Fail("Dispute not found.");
        }
        if (dispute.Response != DisputeResponse.Pending || Now >= dispute.ExpiresAt)
        {
            return ServiceResult<IssuedDisputeLink>.Fail("This dispute is already answered or expired; no new link can be sent.");
        }

        // A fresh token replaces the stored hash, so any older link for this dispute stops working.
        var (token, hash) = DisputeToken.Create();
        dispute.TokenHash = hash;
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Issuing a dispute link for dispute {DisputeId} failed", disputeId);
            return ServiceResult<IssuedDisputeLink>.Fail("The link could not be created. Please try again.");
        }

        var order = dispute.DeliveryAttempt.Order;
        var firstName = order.Customer.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? order.Customer.FullName;
        var refusedAt = PakistanTime.FromUtc(dispute.DeliveryAttempt.AttemptedAt).ToString("dd MMM, h:mm tt", CultureInfo.InvariantCulture);
        var validUntil = PakistanTime.FromUtc(dispute.ExpiresAt).ToString("dd MMM, h:mm tt", CultureInfo.InvariantCulture);
        var link = $"{linkBaseUrl.TrimEnd('/')}/dispute/{token}";
        var message =
            $"Assalam o Alaikum {firstName}, this is {_business.ShopName}.\n" +
            $"Our rider reported that you refused order {order.OrderNo} on {refusedAt}.\n" +
            "Was this correct? Please tell us here (one tap, no login needed):\n" +
            $"{link}\n" +
            $"This link works until {validUntil}. Shukriya!";

        _logger.LogInformation("New dispute link issued for dispute {DisputeId} (order {OrderNo})", disputeId, order.OrderNo);
        return ServiceResult<IssuedDisputeLink>.Ok(new IssuedDisputeLink(order.OrderNo, order.Customer.Phone, token, message));
    }

    public async Task<IReadOnlyList<ReattemptAlert>> GetReattemptAlertsAsync()
    {
        var rows = await _db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Dispatched
                        && o.DeliveryAttempts.OrderByDescending(d => d.AttemptNo).Select(d => d.Outcome).FirstOrDefault() == DeliveryOutcome.Refused)
            .Select(o => new
            {
                o.Id, o.OrderNo, CustomerName = o.Customer.FullName, AreaName = o.Area.Name, CityName = o.Area.City.Name, o.AreaId,
                o.RowVersion,
                Last = o.DeliveryAttempts.OrderByDescending(d => d.AttemptNo)
                    .Select(d => new
                    {
                        d.RiderId, RiderName = d.Rider.FullName, d.Reason, d.AttemptedAt,
                        DisputeId = d.Dispute != null ? (int?)d.Dispute.Id : null,
                        Response = d.Dispute != null ? (DisputeResponse?)d.Dispute.Response : null,
                        Comment = d.Dispute != null ? d.Dispute.CustomerComment : null,
                    })
                    .First(),
            })
            .ToListAsync();

        var byArea = await RiderCoverage.EligibleRidersByAreaAsync(_db, rows.Select(r => r.AreaId));
        var window = _options.ReattemptWindowHours;

        return rows
            .Select(r => new ReattemptAlert(
                r.Id, r.OrderNo, r.CustomerName, r.AreaName, r.CityName, r.AreaId, r.Last.RiderId, r.Last.RiderName,
                r.Last.Reason, r.Last.AttemptedAt, ReattemptRules.Deadline(r.Last.AttemptedAt, window),
                r.Last.DisputeId, r.Last.Response, r.Last.Comment, r.RowVersion,
                byArea.TryGetValue(r.AreaId, out var list) ? list : Array.Empty<StaffOption>()))
            .OrderBy(a => a.Deadline)
            .ToList();
    }

    public async Task<ServiceResult<string>> ReassignForReattemptAsync(int orderId, string riderId, byte[] rowVersion)
    {
        var order = await _db.Orders
            .Include(o => o.Area).ThenInclude(a => a.City)
            .FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null)
        {
            return ServiceResult<string>.Fail("Order not found.");
        }
        if (Concurrency.IsStale(order.RowVersion, rowVersion))
        {
            return ServiceResult<string>.Fail(StaleMessage);
        }

        var last = await _db.DeliveryAttempts
            .Where(d => d.OrderId == orderId)
            .OrderByDescending(d => d.AttemptNo)
            .Select(d => new { d.Outcome, d.AttemptedAt })
            .FirstOrDefaultAsync();
        if (order.Status != OrderStatus.Dispatched || last is null || last.Outcome != DeliveryOutcome.Refused)
        {
            return ServiceResult<string>.Fail("Only a dispatched parcel whose last attempt was refused can be reattempted.");
        }
        if (ReattemptRules.IsOverdue(last.AttemptedAt, _options.ReattemptWindowHours, Now))
        {
            return ServiceResult<string>.Fail($"The {_options.ReattemptWindowHours}-hour reattempt window has passed; the parcel will be marked Returned.");
        }

        var rider = await RiderCoverage.CheckRiderAsync(_db, riderId, order.AreaId); // R4
        if (rider is null)
        {
            return ServiceResult<string>.Fail("Choose a valid rider.");
        }
        if (!rider.Value.Covers)
        {
            return ServiceResult<string>.Fail($"{rider.Value.Name} does not cover {order.Area.Name}, {order.Area.City.Name}.");
        }

        order.AssignedRiderId = riderId;
        try
        {
            await _db.SaveChangesAsync();
            _logger.LogInformation("Order {OrderNo} reattempt given to rider {RiderId}", order.OrderNo, riderId);
            return ServiceResult<string>.Ok(rider.Value.Name);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<string>.Fail(StaleMessage);
        }
    }

    public async Task<IReadOnlyList<RiderReliabilityRow>> GetRiderReliabilityAsync()
    {
        var since = Now.AddDays(-_options.ReliabilityDays);
        var stats = await _db.DeliveryAttempts.AsNoTracking()
            .Where(d => d.Outcome == DeliveryOutcome.Refused && d.AttemptedAt >= since)
            .Select(d => new { d.RiderId, Denied = d.Dispute != null && d.Dispute.Response == DisputeResponse.CustomerDeniedRefusal })
            .GroupBy(x => x.RiderId)
            .Select(g => new { RiderId = g.Key, Refusals = g.Count(), Denied = g.Count(x => x.Denied) })
            .ToListAsync();

        return stats.Select(s => new RiderReliabilityRow(s.RiderId, s.Refusals, s.Denied, RiderReliability.Calculate(s.Refusals, s.Denied)))
            .ToList();
    }

    public async Task<IReadOnlyList<DisputeInfo>> GetDisputesForOrderAsync(int orderId) =>
        await _db.RefusalDisputes.AsNoTracking()
            .Where(x => x.DeliveryAttempt.OrderId == orderId)
            .OrderBy(x => x.DeliveryAttempt.AttemptNo)
            .Select(x => new DisputeInfo(x.Id, x.DeliveryAttempt.AttemptNo, x.Response, x.ExpiresAt, x.RespondedAt, x.CustomerComment))
            .ToListAsync();

    // ------------------------------------------------------------------ background job

    public async Task<MaintenanceResult> RunMaintenanceAsync(CancellationToken cancellationToken = default)
    {
        var now = Now;

        // 1. R7: unanswered disputes past their expiry become Expired (= verified refusal against the customer).
        var expired = await _db.RefusalDisputes
            .Where(x => x.Response == DisputeResponse.Pending && x.ExpiresAt <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Response, DisputeResponse.Expired), cancellationToken);

        // 2. R6: a refused parcel not reattempted within the window goes back (Returned, stock restored).
        var cutoff = now.AddHours(-_options.ReattemptWindowHours);
        var overdue = await _db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Dispatched
                        && o.DeliveryAttempts.OrderByDescending(d => d.AttemptNo).Select(d => d.Outcome).FirstOrDefault() == DeliveryOutcome.Refused
                        && o.DeliveryAttempts.OrderByDescending(d => d.AttemptNo).Select(d => d.AttemptedAt).FirstOrDefault() <= cutoff)
            .Select(o => o.Id)
            .ToListAsync(cancellationToken);

        var returned = 0;
        foreach (var orderId in overdue)
        {
            if (await ReturnOverdueAsync(orderId, cutoff, cancellationToken))
            {
                returned++;
            }
        }

        if (expired > 0 || returned > 0)
        {
            _logger.LogInformation("Dispute maintenance: {Expired} dispute(s) expired, {Returned} parcel(s) returned after the reattempt window",
                expired, returned);
        }
        return new MaintenanceResult(expired, returned);
    }

    /// <summary>One order per transaction, so a conflict on one parcel does not stop the others.</summary>
    private async Task<bool> ReturnOverdueAsync(int orderId, DateTime cutoff, CancellationToken ct)
    {
        var strategy = _db.Database.CreateExecutionStrategy();
        try
        {
            return await strategy.ExecuteAsync(async () =>
            {
                _db.ChangeTracker.Clear();
                await using var tx = await _db.Database.BeginTransactionAsync(ct);

                var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId, ct);
                var last = await _db.DeliveryAttempts.Where(d => d.OrderId == orderId)
                    .OrderByDescending(d => d.AttemptNo).Select(d => new { d.Outcome, d.AttemptedAt }).FirstOrDefaultAsync(ct);

                // Re-check inside the transaction: a rider may have just logged the reattempt.
                if (order is null || order.Status != OrderStatus.Dispatched || last is null
                    || last.Outcome != DeliveryOutcome.Refused || last.AttemptedAt > cutoff)
                {
                    return false;
                }

                await _stock.RestoreAsync(orderId); // R9
                order.Status = OrderStatus.Returned;
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                _logger.LogInformation("Order {OrderNo} returned: refused and not reattempted within {Hours} hours",
                    order.OrderNo, _options.ReattemptWindowHours);
                return true;
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            return false; // someone changed the order meanwhile; the next run looks again
        }
    }
}
