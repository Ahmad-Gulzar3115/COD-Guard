using CODGuard.Core.Enums;
using CODGuard.Core.Options;
using CODGuard.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CODGuard.Services;

/// <summary>Result of the R1 check. BlockOrderNo: identical recent order. FlagOrderNo: same product recently.</summary>
public sealed record DuplicateCheck(string? BlockOrderNo, int BlockMinutesAgo, string? FlagOrderNo);

/// <summary>
/// R1 duplicate rules in one place. OrderService uses it to BLOCK identical orders;
/// RiskService uses it to SCORE possible duplicates. Cancelled orders are ignored.
/// </summary>
public class DuplicateDetector
{
    private readonly AppDbContext _db;
    private readonly BusinessOptions _options;

    public DuplicateDetector(AppDbContext db, IOptionsSnapshot<BusinessOptions> options)
    {
        _db = db;
        _options = options.Value;
    }

    public int BlockMinutes => _options.DuplicateBlockMinutes;
    public int FlagHours => _options.DuplicateFlagHours;

    /// <param name="customerId">The customer; 0 for a brand-new customer (who cannot have earlier orders).</param>
    /// <param name="items">Products and quantities of the order being checked.</param>
    /// <param name="anchorUtc">Creation time of the order being checked; only EARLIER orders count.</param>
    /// <param name="excludeOrderId">The order itself when re-checking a saved order.</param>
    public async Task<DuplicateCheck> CheckAsync(
        int customerId, IReadOnlyCollection<(int ProductId, int Quantity)> items, DateTime anchorUtc, int excludeOrderId = 0)
    {
        if (customerId == 0 || items.Count == 0)
        {
            return new DuplicateCheck(null, 0, null);
        }

        var flagSince = anchorUtc.AddHours(-_options.DuplicateFlagHours);
        var blockSince = anchorUtc.AddMinutes(-_options.DuplicateBlockMinutes);

        var recent = await _db.Orders.AsNoTracking()
            .Where(o => o.CustomerId == customerId
                        && o.Id != excludeOrderId
                        && o.Status != OrderStatus.Cancelled
                        && o.CreatedAt >= flagSince
                        && o.CreatedAt <= anchorUtc)
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new
            {
                o.OrderNo,
                o.CreatedAt,
                Items = o.Items.Select(i => new { i.ProductId, i.Quantity }).ToList(),
            })
            .ToListAsync();

        var requested = items.OrderBy(i => i.ProductId).ToList();
        var requestedIds = items.Select(i => i.ProductId).ToHashSet();

        foreach (var o in recent.Where(o => o.CreatedAt >= blockSince))
        {
            var previous = o.Items.OrderBy(i => i.ProductId).Select(i => (i.ProductId, i.Quantity)).ToList();
            if (previous.SequenceEqual(requested))
            {
                var minutesAgo = Math.Max(1, (int)Math.Ceiling((anchorUtc - o.CreatedAt).TotalMinutes));
                return new DuplicateCheck(o.OrderNo, minutesAgo, o.OrderNo);
            }
        }

        var overlapping = recent.FirstOrDefault(o => o.Items.Any(i => requestedIds.Contains(i.ProductId)));
        return new DuplicateCheck(null, 0, overlapping?.OrderNo);
    }
}
