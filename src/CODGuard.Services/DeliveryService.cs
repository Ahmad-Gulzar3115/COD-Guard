using CODGuard.Core.Common;
using CODGuard.Core.Entities;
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

/// <summary>Rider deliveries: R4 (own orders only, masked phones) and R6 (attempt limits, Returned restores stock).</summary>
public class DeliveryService : IDeliveryService
{
    private const string StaleMessage =
        "This order was changed after you opened it. The page has been reloaded; please check it again.";

    private readonly AppDbContext _db;
    private readonly StockService _stock;
    private readonly BusinessOptions _options;
    private readonly DisputeOptions _disputes;
    private readonly TimeProvider _time;
    private readonly ILogger<DeliveryService> _logger;

    public DeliveryService(
        AppDbContext db,
        StockService stock,
        IOptionsSnapshot<BusinessOptions> options,
        IOptionsSnapshot<DisputeOptions> disputes,
        TimeProvider time,
        ILogger<DeliveryService> logger)
    {
        _db = db;
        _stock = stock;
        _options = options.Value;
        _disputes = disputes.Value;
        _time = time;
        _logger = logger;
    }

    private int MaxAttempts => Math.Max(1, _options.MaxDeliveryAttempts);

    public async Task<IReadOnlyList<DeliveryRunRow>> GetRunAsync(string riderId)
    {
        var rows = await _db.Orders.AsNoTracking()
            .Where(o => o.AssignedRiderId == riderId && o.Status == OrderStatus.Dispatched)
            .OrderBy(o => o.Area.Name).ThenBy(o => o.CreatedAt)
            .Select(o => new
            {
                o.Id, o.OrderNo, CustomerName = o.Customer.FullName, o.Customer.Phone, o.AddressLine, o.Landmark,
                AreaName = o.Area.Name, CityName = o.Area.City.Name, Cash = o.Total - o.AdvancePaid,
                Attempts = o.DeliveryAttempts.Count(),
                LastOutcome = o.DeliveryAttempts.OrderByDescending(d => d.AttemptNo).Select(d => (DeliveryOutcome?)d.Outcome).FirstOrDefault(),
            })
            .ToListAsync();

        // Masking happens here, in the service, so the full number never reaches a rider's page.
        return rows.Select(r => new DeliveryRunRow(
            r.Id, r.OrderNo, r.CustomerName, PhoneNormalizer.Mask(r.Phone), r.AddressLine, r.Landmark,
            r.AreaName, r.CityName, r.Cash, r.Attempts, r.LastOutcome)).ToList();
    }

    public async Task<RiderStats> GetStatsAsync(string riderId)
    {
        var today = DateOnly.FromDateTime(PakistanTime.FromUtc(_time.GetUtcNow().UtcDateTime));
        var since = PakistanTime.StartOfDayUtc(today);

        var toDeliver = await _db.Orders.CountAsync(o => o.AssignedRiderId == riderId && o.Status == OrderStatus.Dispatched);
        var todays = _db.DeliveryAttempts.Where(d => d.RiderId == riderId && d.AttemptedAt >= since);
        var delivered = await todays.CountAsync(d => d.Outcome == DeliveryOutcome.Delivered);
        var refused = await todays.CountAsync(d => d.Outcome == DeliveryOutcome.Refused);
        var cash = await todays.Where(d => d.Outcome == DeliveryOutcome.Delivered)
            .SumAsync(d => (decimal?)(d.Order.Total - d.Order.AdvancePaid)) ?? 0m;

        return new RiderStats(toDeliver, delivered, refused, cash);
    }

    public async Task<RiderOrderAccess> GetForRiderAsync(int orderId, string riderId)
    {
        var o = await _db.Orders.AsNoTracking()
            .Where(x => x.Id == orderId)
            .Select(x => new
            {
                x.Id, x.OrderNo, x.Status, x.AssignedRiderId, CustomerName = x.Customer.FullName, x.Customer.Phone,
                x.AddressLine, x.Landmark, AreaName = x.Area.Name, CityName = x.Area.City.Name,
                Cash = x.Total - x.AdvancePaid, x.RowVersion,
                Items = x.Items.OrderBy(i => i.Product.Name)
                    .Select(i => new OrderItemLine(i.Product.Name, i.Product.Sku, i.Quantity, i.UnitPrice)).ToList(),
            })
            .FirstOrDefaultAsync();

        if (o is null)
        {
            return RiderOrderAccess.NotFound();
        }
        if (o.AssignedRiderId != riderId)
        {
            return RiderOrderAccess.Forbidden(); // R4
        }

        var view = new RiderOrderView(o.Id, o.OrderNo, o.Status, o.CustomerName, PhoneNormalizer.Mask(o.Phone),
            o.AddressLine, o.Landmark, o.AreaName, o.CityName, o.Cash, o.RowVersion, o.Items);
        return new RiderOrderAccess(AccessResult.Ok, view, await GetAttemptsAsync(orderId));
    }

    public async Task<IReadOnlyList<DeliveryAttemptRow>> GetAttemptsAsync(int orderId) =>
        await _db.DeliveryAttempts.AsNoTracking()
            .Where(d => d.OrderId == orderId)
            .OrderBy(d => d.AttemptNo)
            .Select(d => new DeliveryAttemptRow(d.AttemptNo, d.Rider.FullName, d.Outcome, d.Reason, d.AttemptedAt))
            .ToListAsync();

    public async Task<WorkResult<DeliveryLogged>> LogAttemptAsync(
        int orderId, string riderId, DeliveryOutcome outcome, string? reason, byte[] rowVersion)
    {
        reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (!Enum.IsDefined(outcome))
        {
            return WorkResult<DeliveryLogged>.Fail("Choose an outcome.");
        }
        if (outcome == DeliveryOutcome.Refused && reason is null)
        {
            return WorkResult<DeliveryLogged>.Fail("Write the reason the customer gave for refusing.");
        }
        if (reason is { Length: > 500 })
        {
            return WorkResult<DeliveryLogged>.Fail("The reason can be at most 500 characters.");
        }

        var strategy = _db.Database.CreateExecutionStrategy();
        try
        {
            return await strategy.ExecuteAsync(async () =>
            {
                _db.ChangeTracker.Clear();
                await using var tx = await _db.Database.BeginTransactionAsync();

                var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId);
                if (order is null)
                {
                    return WorkResult<DeliveryLogged>.Fail("Order not found.");
                }
                if (order.AssignedRiderId != riderId)
                {
                    return WorkResult<DeliveryLogged>.Forbidden(); // R4
                }
                if (order.Status != OrderStatus.Dispatched)
                {
                    return WorkResult<DeliveryLogged>.Fail($"Order {order.OrderNo} is {order.Status}; no delivery attempt can be logged.");
                }
                if (Concurrency.IsStale(order.RowVersion, rowVersion))
                {
                    return WorkResult<DeliveryLogged>.Fail(StaleMessage);
                }

                var used = await _db.DeliveryAttempts.CountAsync(d => d.OrderId == orderId);
                if (used >= MaxAttempts)
                {
                    return WorkResult<DeliveryLogged>.Fail($"All {MaxAttempts} delivery attempts for {order.OrderNo} are used.");
                }

                var attemptNo = used + 1;
                var newStatus = DeliveryRules.Next(outcome, attemptNo, MaxAttempts); // R6
                var restored = false;
                if (newStatus == OrderStatus.Returned)
                {
                    await _stock.RestoreAsync(orderId); // R9: returned parcel goes back into stock
                    restored = true;
                }

                order.Status = newStatus;
                var now = _time.GetUtcNow().UtcDateTime;
                var attempt = new DeliveryAttempt
                {
                    OrderId = orderId,
                    AttemptNo = attemptNo,
                    RiderId = riderId,
                    Outcome = outcome,
                    Reason = reason,
                    AttemptedAt = now,
                };
                _db.DeliveryAttempts.Add(attempt);

                if (outcome == DeliveryOutcome.Refused)
                {
                    // R7: every refusal gets a dispute the customer can answer. The token behind this hash is
                    // thrown away (nobody, including the rider, ever sees it); the admin issues a fresh link to
                    // the customer from the dashboard, which replaces the hash.
                    _db.RefusalDisputes.Add(new RefusalDispute
                    {
                        DeliveryAttempt = attempt,
                        TokenHash = DisputeToken.Create().Hash,
                        Response = DisputeResponse.Pending,
                        ExpiresAt = now.AddHours(_disputes.TokenValidHours),
                    });
                }

                await _db.SaveChangesAsync();
                await tx.CommitAsync();

                _logger.LogInformation("Rider {RiderId} logged delivery attempt {AttemptNo} ({Outcome}) on {OrderNo}; status {Status}",
                    riderId, attemptNo, outcome, order.OrderNo, newStatus);

                return WorkResult<DeliveryLogged>.Ok(new DeliveryLogged(order.OrderNo, attemptNo, outcome, newStatus, restored));
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            return WorkResult<DeliveryLogged>.Fail(StaleMessage);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Logging a delivery attempt on order {OrderId} failed", orderId);
            return WorkResult<DeliveryLogged>.Fail("Another attempt was saved for this order at the same moment. Please check it again.");
        }
    }
}
