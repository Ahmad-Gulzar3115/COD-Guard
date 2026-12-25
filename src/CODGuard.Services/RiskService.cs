using CODGuard.Core.Common;
using CODGuard.Core.Entities;
using CODGuard.Core.Enums;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Options;
using CODGuard.Core.Risk;
using CODGuard.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CODGuard.Services;

/// <summary>
/// R8. Gathers the facts for one order with EF Core LINQ, then lets the pure RiskCalculator score them.
/// Options come from IOptionsSnapshot, so edited appsettings values apply on the next request.
/// </summary>
public class RiskService : IRiskService
{
    private readonly AppDbContext _db;
    private readonly DuplicateDetector _duplicates;
    private readonly RiskOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<RiskService> _logger;

    public RiskService(
        AppDbContext db,
        DuplicateDetector duplicates,
        IOptionsSnapshot<RiskOptions> options,
        TimeProvider time,
        ILogger<RiskService> logger)
    {
        _db = db;
        _duplicates = duplicates;
        _options = options.Value;
        _time = time;
        _logger = logger;
    }

    public async Task<RiskResult> EvaluateAsync(Order order)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var customerId = order.CustomerId != 0 ? order.CustomerId : order.Customer?.Id ?? 0;

        // 1. Verified refusals (R7): Refused attempts confirmed by the customer, or expired unanswered.
        //    Denied disputes count against the rider, not the customer, so they are excluded.
        var verifiedRefusals = 0;
        if (customerId != 0)
        {
            var since = now.AddDays(-_options.VerifiedRefusalDays);
            verifiedRefusals = await _db.DeliveryAttempts.CountAsync(d =>
                d.Order.CustomerId == customerId
                && d.Outcome == DeliveryOutcome.Refused
                && d.AttemptedAt >= since
                && d.Dispute != null
                && (d.Dispute.Response == DisputeResponse.CustomerConfirmedRefusal
                    || d.Dispute.Response == DisputeResponse.Expired));
        }

        // 2. Possible duplicate (R1): an earlier order with the same phone and product.
        var items = order.Items.Select(i => (i.ProductId, i.Quantity)).ToList();
        var duplicate = await _duplicates.CheckAsync(customerId, items, order.CreatedAt, order.Id);

        // 4. New customer = no earlier Delivered order.
        var isNewCustomer = customerId == 0
            || !await _db.Orders.AnyAsync(o => o.CustomerId == customerId && o.Id != order.Id && o.Status == OrderStatus.Delivered);

        // 5. Area RTO % over parcels that reached dispatch, created in the window.
        var rtoSince = now.AddDays(-_options.AreaRtoDays);
        var dispatchedInArea = _db.Orders.Where(o =>
            o.AreaId == order.AreaId
            && o.CreatedAt >= rtoSince
            && (o.Status == OrderStatus.Dispatched || o.Status == OrderStatus.Delivered || o.Status == OrderStatus.Returned));
        var dispatched = await dispatchedInArea.CountAsync();
        var returned = dispatched == 0 ? 0 : await dispatchedInArea.CountAsync(o => o.Status == OrderStatus.Returned);
        double? areaRto = dispatched >= _options.AreaRtoMinDispatched
            ? 100.0 * returned / dispatched
            : null;
        var areaName = order.Area?.Name
            ?? await _db.Areas.Where(a => a.Id == order.AreaId).Select(a => a.Name).FirstOrDefaultAsync()
            ?? "this area";

        // 6. Unreachable verification attempts on this order.
        var unreachable = order.Id == 0
            ? 0
            : await _db.VerificationAttempts.CountAsync(v => v.OrderId == order.Id && v.Outcome == VerificationOutcome.Unreachable);

        var facts = new RiskFacts
        {
            VerifiedRefusals = verifiedRefusals,
            DuplicateOfOrderNo = duplicate.FlagOrderNo,
            AddressLine = order.AddressLine,
            Landmark = order.Landmark,
            IsNewCustomer = isNewCustomer,
            OrderTotal = order.Total,
            AreaName = areaName,
            AreaRtoPercent = areaRto,
            UnreachableAttempts = unreachable,
        };

        return RiskCalculator.Calculate(facts, _options);
    }

    public async Task<ServiceResult<RiskResult>> RecomputeAsync(int orderId)
    {
        var order = await _db.Orders
            .Include(o => o.Items)
            .Include(o => o.Area)
            .FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null)
        {
            return ServiceResult<RiskResult>.Fail("Order not found.");
        }

        var result = await EvaluateAsync(order);
        order.RiskScore = result.Score;
        order.RiskLevel = result.Level;
        order.RiskReasons = result.ReasonsText;

        try
        {
            await _db.SaveChangesAsync();
            return ServiceResult<RiskResult>.Ok(result);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _logger.LogWarning(ex, "Risk recompute for order {OrderId} hit a concurrency conflict", orderId);
            return ServiceResult<RiskResult>.Fail("The order was changed by someone else at the same moment. Please try again.");
        }
    }
}
