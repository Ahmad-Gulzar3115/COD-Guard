using CODGuard.Core.Entities;
using CODGuard.Core.Enums;
using CODGuard.Core.Helpers;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Core.Options;
using CODGuard.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CODGuard.Services;

/// <summary>
/// Agent phone verification: R5 (own orders only), R3 (max attempts, last Unreachable auto-cancels),
/// R9 (stock reserved on Confirmed) and R8 (risk recomputed after every attempt).
/// </summary>
public class VerificationService : IVerificationService
{
    private readonly AppDbContext _db;
    private readonly IOrderService _orders;
    private readonly IRiskService _risk;
    private readonly StockService _stock;
    private readonly BusinessOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<VerificationService> _logger;

    public VerificationService(
        AppDbContext db,
        IOrderService orders,
        IRiskService risk,
        StockService stock,
        IOptionsSnapshot<BusinessOptions> options,
        TimeProvider time,
        ILogger<VerificationService> logger)
    {
        _db = db;
        _orders = orders;
        _risk = risk;
        _stock = stock;
        _options = options.Value;
        _time = time;
        _logger = logger;
    }

    private const string StaleMessage =
        "This order was changed after you opened it (another call was logged, or the admin changed it). The page has been reloaded; please check it again.";

    private int MaxAttempts => Math.Max(1, _options.MaxVerificationAttempts);

    public async Task<IReadOnlyList<VerificationQueueRow>> GetQueueAsync(string agentId) =>
        await _db.Orders.AsNoTracking()
            .Where(o => o.AssignedAgentId == agentId && o.Status == OrderStatus.Pending)
            .OrderByDescending(o => o.RiskScore).ThenBy(o => o.CreatedAt)
            .Select(o => new VerificationQueueRow(
                o.Id,
                o.OrderNo,
                o.CreatedAt,
                o.Customer.FullName,
                o.Customer.Phone,
                o.Area.Name,
                o.Area.City.Name,
                o.Total,
                o.RiskScore,
                o.RiskLevel,
                o.RiskReasons,
                o.VerificationAttempts.Count()))
            .ToListAsync();

    public async Task<AgentStats> GetStatsAsync(string agentId)
    {
        var today = DateOnly.FromDateTime(PakistanTime.FromUtc(_time.GetUtcNow().UtcDateTime));
        var since = PakistanTime.StartOfDayUtc(today);
        var max = MaxAttempts;

        var pending = await _db.Orders.CountAsync(o => o.AssignedAgentId == agentId && o.Status == OrderStatus.Pending);
        var todays = _db.VerificationAttempts.Where(v => v.AgentId == agentId && v.AttemptedAt >= since);
        var confirmed = await todays.CountAsync(v => v.Outcome == VerificationOutcome.Confirmed);
        var cancelled = await todays.CountAsync(v =>
            v.Outcome == VerificationOutcome.Cancelled
            || (v.Outcome == VerificationOutcome.Unreachable && v.AttemptNo >= max));

        return new AgentStats(pending, confirmed, cancelled);
    }

    public async Task<AgentOrderAccess> GetForAgentAsync(int orderId, string agentId)
    {
        var owner = await _db.Orders.AsNoTracking()
            .Where(o => o.Id == orderId)
            .Select(o => new { o.AssignedAgentId })
            .FirstOrDefaultAsync();

        if (owner is null)
        {
            return AgentOrderAccess.NotFound();
        }
        if (owner.AssignedAgentId != agentId)
        {
            return AgentOrderAccess.Forbidden(); // R5
        }

        var order = await _orders.GetOrderAsync(orderId);
        return new AgentOrderAccess(AccessResult.Ok, order, await GetAttemptsAsync(orderId));
    }

    public async Task<IReadOnlyList<VerificationAttemptRow>> GetAttemptsAsync(int orderId) =>
        await _db.VerificationAttempts.AsNoTracking()
            .Where(v => v.OrderId == orderId)
            .OrderBy(v => v.AttemptNo)
            .Select(v => new VerificationAttemptRow(v.AttemptNo, v.Agent.FullName, v.Outcome, v.Notes, v.AttemptedAt))
            .ToListAsync();

    public async Task<VerificationResult> LogAttemptAsync(
        int orderId, string agentId, VerificationOutcome outcome, string? notes, byte[] rowVersion)
    {
        notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (!Enum.IsDefined(outcome))
        {
            return VerificationResult.Fail("Choose an outcome.");
        }
        if (outcome == VerificationOutcome.Cancelled && notes is null)
        {
            return VerificationResult.Fail("Write why the customer cancelled (for the records).");
        }
        if (notes is { Length: > 500 })
        {
            return VerificationResult.Fail("Notes can be at most 500 characters.");
        }

        var strategy = _db.Database.CreateExecutionStrategy();
        try
        {
            return await strategy.ExecuteAsync(async () =>
            {
                _db.ChangeTracker.Clear(); // a retry starts from a clean state
                await using var tx = await _db.Database.BeginTransactionAsync();

                var order = await _db.Orders
                    .Include(o => o.Items)
                    .Include(o => o.Area)
                    .FirstOrDefaultAsync(o => o.Id == orderId);
                if (order is null)
                {
                    return VerificationResult.Fail("Order not found.");
                }
                if (order.AssignedAgentId != agentId)
                {
                    return VerificationResult.Forbidden(); // R5
                }
                if (order.Status != OrderStatus.Pending)
                {
                    return VerificationResult.Fail($"Order {order.OrderNo} is already {order.Status}; no more calls are needed.");
                }
                // Stale page check. Needed explicitly because an Unreachable attempt may not change any
                // order column, and EF only checks RowVersion when it sends an UPDATE for the order.
                if (Concurrency.IsStale(order.RowVersion, rowVersion))
                {
                    return VerificationResult.Fail(StaleMessage);
                }

                var used = await _db.VerificationAttempts.CountAsync(v => v.OrderId == orderId);
                if (used >= MaxAttempts)
                {
                    return VerificationResult.Fail($"All {MaxAttempts} verification attempts for {order.OrderNo} are used.");
                }

                var attemptNo = used + 1;
                var autoCancelled = false;

                switch (outcome)
                {
                    case VerificationOutcome.Confirmed:
                        // R9: reserve stock in the same transaction; any shortage rolls everything back.
                        var shortage = await _stock.ReserveAsync(orderId);
                        if (shortage is not null)
                        {
                            await tx.RollbackAsync();
                            return VerificationResult.Fail(shortage);
                        }
                        order.Status = OrderStatus.Confirmed;
                        break;

                    case VerificationOutcome.Cancelled:
                        order.Status = OrderStatus.Cancelled; // stock was never reserved for a Pending order
                        break;

                    case VerificationOutcome.Unreachable when attemptNo >= MaxAttempts:
                        order.Status = OrderStatus.Cancelled; // R3: last unreachable call auto-cancels
                        autoCancelled = true;
                        break;
                }

                _db.VerificationAttempts.Add(new VerificationAttempt
                {
                    OrderId = orderId,
                    AttemptNo = attemptNo,
                    AgentId = agentId,
                    Outcome = outcome,
                    Notes = notes,
                    AttemptedAt = _time.GetUtcNow().UtcDateTime,
                });

                // The order's UPDATE (status here, risk below) carries WHERE RowVersion = <value loaded above>,
                // so a change made by someone else after this load also fails.
                await _db.SaveChangesAsync();

                // R8: recompute now that the attempt is saved (Unreachable adds points).
                var risk = await _risk.EvaluateAsync(order);
                order.RiskScore = risk.Score;
                order.RiskLevel = risk.Level;
                order.RiskReasons = risk.ReasonsText;
                await _db.SaveChangesAsync();

                await tx.CommitAsync();

                _logger.LogInformation("Agent {AgentId} logged attempt {AttemptNo} ({Outcome}) on {OrderNo}; status {Status}",
                    agentId, attemptNo, outcome, order.OrderNo, order.Status);

                return VerificationResult.Ok(new AttemptLogged(
                    order.OrderNo, attemptNo, outcome, order.Status, autoCancelled, order.RiskScore, order.RiskLevel));
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            return VerificationResult.Fail(StaleMessage);
        }
        catch (DbUpdateException ex)
        {
            // Unique (OrderId, AttemptNo): two attempts logged at the same moment.
            _logger.LogWarning(ex, "Logging a verification attempt on order {OrderId} failed", orderId);
            return VerificationResult.Fail("Another attempt was saved for this order at the same moment. Please check it again.");
        }
    }
}
