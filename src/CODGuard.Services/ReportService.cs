using CODGuard.Core.Entities;
using CODGuard.Core.Enums;
using CODGuard.Core.Helpers;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Core.Options;
using CODGuard.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CODGuard.Services;

/// <summary>
/// CLAUDE.md metrics, all from one filtered order query (EF LINQ, counted in SQL Server):
/// confirmation rate = confirmed ÷ verified; success % = delivered ÷ dispatched; RTO % = returned ÷ dispatched;
/// disputed refusal rate = denied disputes ÷ refused attempts; savings = cancelled before dispatch × courier cost.
/// </summary>
public class ReportService : IReportService
{
    private static readonly int OffsetHours = (int)PakistanTime.Offset.TotalHours;

    private readonly AppDbContext _db;
    private readonly BusinessOptions _business;

    public ReportService(AppDbContext db, IOptionsSnapshot<BusinessOptions> business)
    {
        _db = db;
        _business = business.Value;
    }

    public async Task<ReportData> GetReportAsync(ReportFilter filter)
    {
        var orders = Filtered(filter);
        var dispatched = orders.Where(o => o.Status == OrderStatus.Dispatched
                                           || o.Status == OrderStatus.Delivered
                                           || o.Status == OrderStatus.Returned);

        var summary = await GetSummaryAsync(orders, dispatched);
        var trend = await GetTrendAsync(dispatched);
        var areas = await GetAreasAsync(orders);
        var riders = await GetRidersAsync(filter, orders, dispatched);
        var agents = await GetAgentsAsync(filter, orders);
        var sources = await GetSourcesAsync(orders);

        return new ReportData(filter, summary, trend, areas, riders, agents, sources);
    }

    private IQueryable<Order> Filtered(ReportFilter f)
    {
        var q = _db.Orders.AsNoTracking()
            .Where(o => o.CreatedAt >= f.FromUtc && o.CreatedAt < f.ToUtcExclusive);

        if (f.CityId is int cityId) q = q.Where(o => o.Area.CityId == cityId);
        if (f.AreaId is int areaId) q = q.Where(o => o.AreaId == areaId);
        if (!string.IsNullOrEmpty(f.RiderId)) q = q.Where(o => o.AssignedRiderId == f.RiderId);
        if (!string.IsNullOrEmpty(f.AgentId)) q = q.Where(o => o.AssignedAgentId == f.AgentId);
        if (f.Source is OrderSource source) q = q.Where(o => o.Source == source);
        if (f.RiskLevel is RiskLevel risk) q = q.Where(o => o.RiskLevel == risk);
        return q;
    }

    private async Task<ReportSummary> GetSummaryAsync(IQueryable<Order> orders, IQueryable<Order> dispatched)
    {
        // Separate COUNTs: SQL Server cannot COUNT over an EXISTS subquery inside one aggregate.
        var total = await orders.CountAsync();
        var confirmed = await orders.CountAsync(o => o.VerificationAttempts.Any(a => a.Outcome == VerificationOutcome.Confirmed));
        // Verified = verification finished: confirmed, or cancelled after at least one call (incl. 3× unreachable).
        var verified = await orders.CountAsync(o =>
            o.VerificationAttempts.Any(a => a.Outcome == VerificationOutcome.Confirmed)
            || (o.Status == OrderStatus.Cancelled && o.VerificationAttempts.Any()));
        var dispatchedCount = await dispatched.CountAsync();
        var delivered = await orders.CountAsync(o => o.Status == OrderStatus.Delivered);
        var returned = await orders.CountAsync(o => o.Status == OrderStatus.Returned);
        // Cancelling is only allowed before dispatch, so every Cancelled order never left the shop.
        var cancelled = await orders.CountAsync(o => o.Status == OrderStatus.Cancelled);

        return new ReportSummary(total, verified, confirmed, dispatchedCount, delivered, returned, cancelled, _business.RoundTripCourierCost);
    }

    private static async Task<IReadOnlyList<TrendPoint>> GetTrendAsync(IQueryable<Order> dispatched)
    {
        var rows = await dispatched
            .GroupBy(o => o.CreatedAt.AddHours(OffsetHours).Date) // Pakistan calendar day
            .Select(g => new
            {
                Day = g.Key,
                Dispatched = g.Count(),
                Delivered = g.Count(o => o.Status == OrderStatus.Delivered),
                Returned = g.Count(o => o.Status == OrderStatus.Returned),
            })
            .OrderBy(x => x.Day)
            .ToListAsync();

        return rows.Select(r => new TrendPoint(DateOnly.FromDateTime(r.Day), r.Dispatched, r.Delivered, r.Returned)).ToList();
    }

    private static async Task<IReadOnlyList<AreaReportRow>> GetAreasAsync(IQueryable<Order> orders)
    {
        var rows = await orders
            .GroupBy(o => new { o.AreaId, AreaName = o.Area.Name, CityName = o.Area.City.Name })
            .Select(g => new
            {
                g.Key.AreaId, g.Key.AreaName, g.Key.CityName,
                Orders = g.Count(),
                Dispatched = g.Count(o => o.Status == OrderStatus.Dispatched || o.Status == OrderStatus.Delivered || o.Status == OrderStatus.Returned),
                Delivered = g.Count(o => o.Status == OrderStatus.Delivered),
                Returned = g.Count(o => o.Status == OrderStatus.Returned),
            })
            .ToListAsync();

        return rows
            .Select(r => new AreaReportRow(r.AreaId, r.AreaName, r.CityName, r.Orders, r.Dispatched, r.Delivered, r.Returned))
            .OrderByDescending(r => r.Rto ?? -1).ThenBy(r => r.CityName).ThenBy(r => r.AreaName)
            .ToList();
    }

    private async Task<IReadOnlyList<RiderReportRow>> GetRidersAsync(ReportFilter f, IQueryable<Order> orders, IQueryable<Order> dispatched)
    {
        var parcels = await dispatched
            .Where(o => o.AssignedRiderId != null)
            .GroupBy(o => o.AssignedRiderId!)
            .Select(g => new
            {
                RiderId = g.Key,
                Dispatched = g.Count(),
                Delivered = g.Count(o => o.Status == OrderStatus.Delivered),
                Returned = g.Count(o => o.Status == OrderStatus.Returned),
            })
            .ToListAsync();

        // Refusals are counted per the rider who marked them (a reattempt may be by another rider).
        var orderIds = orders.Select(o => o.Id);
        var attempts = _db.DeliveryAttempts.AsNoTracking()
            .Where(d => orderIds.Contains(d.OrderId) && d.Outcome == DeliveryOutcome.Refused);
        if (!string.IsNullOrEmpty(f.RiderId))
        {
            attempts = attempts.Where(d => d.RiderId == f.RiderId);
        }
        var refusals = await attempts
            .Select(d => new { d.RiderId, Denied = d.Dispute != null && d.Dispute.Response == DisputeResponse.CustomerDeniedRefusal })
            .GroupBy(x => x.RiderId)
            .Select(g => new { RiderId = g.Key, Refusals = g.Count(), Denied = g.Count(x => x.Denied) })
            .ToListAsync();

        var ids = parcels.Select(p => p.RiderId).Union(refusals.Select(r => r.RiderId)).ToList();
        var names = await _db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName })
            .ToDictionaryAsync(u => u.Id, u => u.FullName);

        return ids
            .Select(id =>
            {
                var p = parcels.FirstOrDefault(x => x.RiderId == id);
                var r = refusals.FirstOrDefault(x => x.RiderId == id);
                return new RiderReportRow(id, names.GetValueOrDefault(id, "(unknown)"),
                    p?.Dispatched ?? 0, p?.Delivered ?? 0, p?.Returned ?? 0, r?.Refusals ?? 0, r?.Denied ?? 0);
            })
            .OrderBy(r => r.RiderName)
            .ToList();
    }

    private async Task<IReadOnlyList<AgentReportRow>> GetAgentsAsync(ReportFilter f, IQueryable<Order> orders)
    {
        // Per-order flags are small; they are grouped in memory because SQL Server cannot
        // aggregate over the EXISTS subqueries that define "verified" and "confirmed".
        var flags = await orders
            .Where(o => o.AssignedAgentId != null)
            .Select(o => new
            {
                AgentId = o.AssignedAgentId!,
                Confirmed = o.VerificationAttempts.Any(a => a.Outcome == VerificationOutcome.Confirmed),
                Verified = o.VerificationAttempts.Any(a => a.Outcome == VerificationOutcome.Confirmed)
                           || (o.Status == OrderStatus.Cancelled && o.VerificationAttempts.Any()),
            })
            .ToListAsync();

        var orderIds = orders.Select(o => o.Id);
        var attempts = _db.VerificationAttempts.AsNoTracking().Where(a => orderIds.Contains(a.OrderId));
        if (!string.IsNullOrEmpty(f.AgentId))
        {
            attempts = attempts.Where(a => a.AgentId == f.AgentId);
        }
        var calls = await attempts
            .GroupBy(a => a.AgentId)
            .Select(g => new { AgentId = g.Key, Calls = g.Count(), Unreachable = g.Count(a => a.Outcome == VerificationOutcome.Unreachable) })
            .ToListAsync();

        var ids = flags.Select(x => x.AgentId).Union(calls.Select(c => c.AgentId)).ToList();
        var names = await _db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName })
            .ToDictionaryAsync(u => u.Id, u => u.FullName);

        return ids
            .Select(id =>
            {
                var mine = flags.Where(x => x.AgentId == id).ToList();
                var c = calls.FirstOrDefault(x => x.AgentId == id);
                return new AgentReportRow(id, names.GetValueOrDefault(id, "(unknown)"),
                    mine.Count, mine.Count(x => x.Verified), mine.Count(x => x.Confirmed), c?.Calls ?? 0, c?.Unreachable ?? 0);
            })
            .OrderBy(a => a.AgentName)
            .ToList();
    }

    private static async Task<IReadOnlyList<SourceReportRow>> GetSourcesAsync(IQueryable<Order> orders)
    {
        var rows = await orders
            .GroupBy(o => o.Source)
            .Select(g => new
            {
                Source = g.Key,
                Orders = g.Count(),
                Dispatched = g.Count(o => o.Status == OrderStatus.Dispatched || o.Status == OrderStatus.Delivered || o.Status == OrderStatus.Returned),
                Delivered = g.Count(o => o.Status == OrderStatus.Delivered),
                Returned = g.Count(o => o.Status == OrderStatus.Returned),
            })
            .ToListAsync();

        return rows.Select(r => new SourceReportRow(r.Source, r.Orders, r.Dispatched, r.Delivered, r.Returned))
            .OrderByDescending(r => r.Orders)
            .ToList();
    }
}
