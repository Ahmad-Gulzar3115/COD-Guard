using CODGuard.Core.Common;
using CODGuard.Core.Constants;
using CODGuard.Core.Enums;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Core.Rules;
using CODGuard.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CODGuard.Services;

/// <summary>Admin dispatch. Every rule is re-checked on the server, whatever the form offered.</summary>
public class DispatchService : IDispatchService
{
    private const string StaleMessage =
        "This order was changed by someone else after you opened the page. The page has been reloaded; please try again.";

    private readonly AppDbContext _db;
    private readonly ILogger<DispatchService> _logger;

    public DispatchService(AppDbContext db, ILogger<DispatchService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<IReadOnlyList<DispatchQueueRow>> GetQueueAsync()
    {
        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Confirmed)
            .OrderByDescending(o => o.RiskScore).ThenBy(o => o.CreatedAt)
            .Select(o => new
            {
                o.Id, o.OrderNo, o.CreatedAt, CustomerName = o.Customer.FullName, o.AreaId,
                AreaName = o.Area.Name, CityName = o.Area.City.Name, o.Total, o.DeliveryCharge, o.AdvancePaid,
                o.RiskScore, o.RiskLevel, o.RiskReasons, o.OverrideNote, o.RowVersion,
            })
            .ToListAsync();

        // R4: riders covering each area (one query for all areas on the page).
        var byArea = await RiderCoverage.EligibleRidersByAreaAsync(_db, orders.Select(o => o.AreaId));

        return orders.Select(o => new DispatchQueueRow(
            o.Id, o.OrderNo, o.CreatedAt, o.CustomerName, o.AreaName, o.CityName, o.Total, o.DeliveryCharge,
            o.AdvancePaid, o.RiskScore, o.RiskLevel, o.RiskReasons, o.OverrideNote, o.RowVersion,
            byArea.TryGetValue(o.AreaId, out var list) ? list : Array.Empty<StaffOption>()))
            .ToList();
    }

    public async Task<ServiceResult<string>> DispatchAsync(DispatchCommand cmd)
    {
        var order = await _db.Orders
            .Include(o => o.Area).ThenInclude(a => a.City)
            .FirstOrDefaultAsync(o => o.Id == cmd.OrderId);
        if (order is null)
        {
            return ServiceResult<string>.Fail("Order not found.");
        }
        if (Concurrency.IsStale(order.RowVersion, cmd.RowVersion))
        {
            return ServiceResult<string>.Fail(StaleMessage);
        }

        // Advance collected before dispatch (e.g. the delivery charge sent by Easypaisa/JazzCash).
        var advance = cmd.AdvancePaid ?? order.AdvancePaid;
        if (advance < 0 || advance > order.Total)
        {
            return ServiceResult<string>.Fail($"Advance must be between Rs 0 and the order total (Rs {order.Total:N0}).");
        }
        var note = string.IsNullOrWhiteSpace(cmd.OverrideNote) ? order.OverrideNote : cmd.OverrideNote.Trim();
        if (note is { Length: > 500 })
        {
            return ServiceResult<string>.Fail("The override note can be at most 500 characters.");
        }

        // R2 + R8
        var blocked = DispatchRules.Check(order.Status, order.RiskLevel, advance, order.DeliveryCharge, note);
        if (blocked is not null)
        {
            return ServiceResult<string>.Fail(blocked);
        }

        // R4: the rider must be a Rider who covers this order's area.
        var rider = await RiderCoverage.CheckRiderAsync(_db, cmd.RiderId, order.AreaId);
        if (rider is null)
        {
            return ServiceResult<string>.Fail("Choose a valid rider.");
        }
        if (!rider.Value.Covers)
        {
            return ServiceResult<string>.Fail($"{rider.Value.Name} does not cover {order.Area.Name}, {order.Area.City.Name}. " +
                                              "Choose a rider for this area, or add the area to the rider on the Staff page.");
        }

        order.AdvancePaid = advance;
        order.OverrideNote = note;
        order.AssignedRiderId = cmd.RiderId;
        order.Status = OrderStatus.Dispatched;

        try
        {
            await _db.SaveChangesAsync(); // UPDATE ... WHERE RowVersion = <loaded value>
            _logger.LogInformation("Order {OrderNo} dispatched with rider {RiderId} (risk {Risk}, advance {Advance}, override {HasOverride})",
                order.OrderNo, cmd.RiderId, order.RiskLevel, advance, note is not null);
            return ServiceResult<string>.Ok(rider.Value.Name);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<string>.Fail(StaleMessage);
        }
    }
}
