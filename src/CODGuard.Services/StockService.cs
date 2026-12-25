using CODGuard.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CODGuard.Services;

/// <summary>
/// R9 stock reservation. Always called inside the caller's transaction, so a failure part-way rolls back.
/// Uses set-based LINQ updates (ExecuteUpdateAsync, still EF Core, no raw SQL): the stock check and the
/// decrement happen in ONE UPDATE statement, so two agents confirming at once can never oversell.
/// </summary>
public class StockService
{
    private readonly AppDbContext _db;
    private readonly ILogger<StockService> _logger;

    public StockService(AppDbContext db, ILogger<StockService> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <returns>null when all items were reserved; otherwise a friendly message (caller rolls back).</returns>
    public async Task<string?> ReserveAsync(int orderId)
    {
        var items = await _db.OrderItems.AsNoTracking()
            .Where(i => i.OrderId == orderId)
            .Select(i => new { i.ProductId, i.Quantity, i.Product.Name })
            .ToListAsync();

        foreach (var item in items)
        {
            // UPDATE Products SET Stock = Stock - @qty WHERE Id = @id AND Stock >= @qty
            var updated = await _db.Products
                .Where(p => p.Id == item.ProductId && p.Stock >= item.Quantity)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Stock, p => p.Stock - item.Quantity));

            if (updated == 0)
            {
                var left = await _db.Products.Where(p => p.Id == item.ProductId).Select(p => p.Stock).FirstAsync();
                _logger.LogWarning("Stock reservation failed for order {OrderId}: product {ProductId} has {Left}, needs {Needed}",
                    orderId, item.ProductId, left, item.Quantity);
                return $"Cannot confirm: only {left} of \"{item.Name}\" left in stock, but this order needs {item.Quantity}. " +
                       "Restock the product or ask the customer to change the order.";
            }
        }

        return null;
    }

    /// <summary>Puts the order's quantities back (Cancelled after Confirmed, or Returned).</summary>
    public async Task RestoreAsync(int orderId)
    {
        var items = await _db.OrderItems.AsNoTracking()
            .Where(i => i.OrderId == orderId)
            .Select(i => new { i.ProductId, i.Quantity })
            .ToListAsync();

        foreach (var item in items)
        {
            await _db.Products
                .Where(p => p.Id == item.ProductId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Stock, p => p.Stock + item.Quantity));
        }
        _logger.LogInformation("Stock restored for order {OrderId} ({Lines} line(s))", orderId, items.Count);
    }
}
