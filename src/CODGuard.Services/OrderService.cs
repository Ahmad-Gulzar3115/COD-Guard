using CODGuard.Core.Common;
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

public class OrderService : IOrderService
{
    private const int MaxOrderNoAttempts = 5;

    private readonly AppDbContext _db;
    private readonly BusinessOptions _options;
    private readonly DuplicateDetector _duplicates;
    private readonly IRiskService _risk;
    private readonly StockService _stock;
    private readonly TimeProvider _time;

    private const string StaleMessage =
        "This order was changed by someone else after you opened it. The page has been reloaded; please try again.";
    private readonly ILogger<OrderService> _logger;

    public OrderService(
        AppDbContext db,
        IOptionsSnapshot<BusinessOptions> options,
        DuplicateDetector duplicates,
        IRiskService risk,
        StockService stock,
        TimeProvider time,
        ILogger<OrderService> logger)
    {
        _db = db;
        _options = options.Value;
        _duplicates = duplicates;
        _risk = risk;
        _stock = stock;
        _time = time;
        _logger = logger;
    }

    public async Task<ServiceResult<OrderCreated>> CreateOrderAsync(CreateOrderCommand cmd)
    {
        // ---- Items: merge repeated products, drop zero quantities ----
        var items = cmd.Items
            .Where(i => i.Quantity > 0)
            .GroupBy(i => i.ProductId)
            .Select(g => new OrderItemCommand(g.Key, g.Sum(i => i.Quantity)))
            .ToList();

        if (items.Count == 0)
        {
            return Fail("Add at least one product with a quantity of 1 or more.");
        }
        if (items.Any(i => i.Quantity > _options.MaxQuantityPerItem))
        {
            return Fail($"The most you can order of one product is {_options.MaxQuantityPerItem}.");
        }

        // ---- Address (R10: area + address line + landmark are all required) ----
        var addressLine = cmd.AddressLine?.Trim() ?? string.Empty;
        var landmark = cmd.Landmark?.Trim() ?? string.Empty;
        if (addressLine.Length == 0)
        {
            return Fail("Enter the address line (house, street, block).");
        }
        if (landmark.Length == 0)
        {
            return Fail("Enter a landmark near the address so the rider can find it.");
        }
        if (!await _db.Areas.AnyAsync(a => a.Id == cmd.AreaId))
        {
            return Fail("Choose a valid delivery area.");
        }

        // ---- Amounts ----
        var deliveryCharge = cmd.DeliveryCharge ?? _options.DefaultDeliveryCharge;
        if (deliveryCharge < 0 || cmd.AdvancePaid < 0)
        {
            return Fail("Delivery charge and advance paid cannot be negative.");
        }

        // ---- Customer ----
        var customerResult = await ResolveCustomerAsync(cmd);
        if (!customerResult.Succeeded)
        {
            return Fail(customerResult.Error!);
        }
        var customer = customerResult.Value!;

        // ---- Products: must exist and be active; prices come from the database, never from the form ----
        var productIds = items.Select(i => i.ProductId).ToList();
        var products = await _db.Products
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id);

        foreach (var item in items)
        {
            if (!products.TryGetValue(item.ProductId, out var p) || !p.IsActive)
            {
                return Fail("One of the selected products is no longer available. Please review the items.");
            }
        }

        var now = _time.GetUtcNow().UtcDateTime;

        // ---- R1: block an identical recent order (a brand-new customer has no earlier orders) ----
        var duplicate = await _duplicates.CheckAsync(customer.Id, items.Select(i => (i.ProductId, i.Quantity)).ToList(), now);
        if (duplicate.BlockOrderNo is not null)
        {
            return Fail($"This is a repeat of order {duplicate.BlockOrderNo} placed {duplicate.BlockMinutesAgo} minute(s) ago " +
                        $"with the same items. Identical orders within {_duplicates.BlockMinutes} minutes are blocked.");
        }
        var duplicateWarning = duplicate.FlagOrderNo is null
            ? null
            : $"Possible duplicate of {duplicate.FlagOrderNo} (same phone and product within {_duplicates.FlagHours} hours).";

        // ---- Build the order ----
        var order = new Order
        {
            Customer = customer,
            CustomerId = customer.Id,
            AreaId = cmd.AreaId,
            AddressLine = addressLine,
            Landmark = landmark,
            Source = cmd.Source,
            Status = OrderStatus.Pending,
            DeliveryCharge = deliveryCharge,
            AdvancePaid = cmd.AdvancePaid,
            CreatedAt = now,
        };

        foreach (var item in items)
        {
            order.Items.Add(new OrderItem
            {
                ProductId = item.ProductId,
                Quantity = item.Quantity,
                UnitPrice = products[item.ProductId].Price,
            });
        }

        var itemsTotal = order.Items.Sum(i => i.Quantity * i.UnitPrice);
        order.Total = itemsTotal + deliveryCharge;
        if (order.AdvancePaid > order.Total)
        {
            return Fail($"Advance paid cannot be more than the order total (Rs {order.Total:N0}).");
        }

        // ---- R8: score before the first save, so the order is never stored without its risk ----
        var risk = await _risk.EvaluateAsync(order);
        order.RiskScore = risk.Score;
        order.RiskLevel = risk.Level;
        order.RiskReasons = risk.ReasonsText;

        _db.Orders.Add(order);

        // ---- Save with a unique OrderNo. Customer, order and items go in one SaveChanges (all or nothing). ----
        for (var attempt = 1; attempt <= MaxOrderNoAttempts; attempt++)
        {
            order.OrderNo = await NextOrderNoAsync(now);
            try
            {
                await _db.SaveChangesAsync();
                _logger.LogInformation("Order {OrderNo} created from {Source} with risk {Score} ({Level})",
                    order.OrderNo, order.Source, order.RiskScore, order.RiskLevel);
                return ServiceResult<OrderCreated>.Ok(
                    new OrderCreated(order.Id, order.OrderNo, duplicateWarning, order.RiskScore, order.RiskLevel));
            }
            catch (DbUpdateException ex) when (attempt < MaxOrderNoAttempts)
            {
                // Most likely another order took the same OrderNo at the same moment: try the next number.
                _logger.LogWarning(ex, "Saving order failed on attempt {Attempt}; retrying with a new order number", attempt);
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Saving order failed after {Attempts} attempts", MaxOrderNoAttempts);
            }
        }

        return Fail("The order could not be saved because the system was busy. Please try again.");
    }

    public async Task<CustomerLookup?> FindCustomerByPhoneAsync(string phone)
    {
        var normalized = PhoneNormalizer.Normalize(phone);
        if (normalized is null)
        {
            return null;
        }

        return await _db.Customers.AsNoTracking()
            .Where(c => c.Phone == normalized)
            .Select(c => new CustomerLookup(c.Id, c.FullName, c.Phone, c.UserId != null))
            .FirstOrDefaultAsync();
    }

    public async Task<PagedResult<OrderListRow>> GetOrdersAsync(OrderFilter f, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 5, 100);

        // Filter and sort on the entity BEFORE projecting (EF Core cannot filter on a constructed record).
        var q = _db.Orders.AsNoTracking();
        if (f.Status is { } status) q = q.Where(o => o.Status == status);
        if (f.RiskLevel is { } level) q = q.Where(o => o.RiskLevel == level);
        if (f.Source is { } source) q = q.Where(o => o.Source == source);
        if (f.CityId is { } cityId) q = q.Where(o => o.Area.CityId == cityId);
        if (f.From is { } from)
        {
            var fromUtc = PakistanTime.StartOfDayUtc(from);
            q = q.Where(o => o.CreatedAt >= fromUtc);
        }
        if (f.To is { } to)
        {
            var toUtc = PakistanTime.StartOfDayUtc(to.AddDays(1)); // inclusive end day
            q = q.Where(o => o.CreatedAt < toUtc);
        }
        if (!string.IsNullOrWhiteSpace(f.OrderNo))
        {
            var no = f.OrderNo.Trim().ToUpperInvariant();
            q = q.Where(o => o.OrderNo.Contains(no));
        }

        var total = await q.CountAsync();
        var rows = await q
            .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new OrderListRow(
                o.Id,
                o.OrderNo,
                o.CreatedAt,
                o.Customer.FullName,
                o.Area.City.Name,
                o.Area.Name,
                o.Source,
                o.Total,
                o.Status,
                o.RiskScore,
                o.RiskLevel,
                o.RiskReasons,
                o.AssignedAgent != null ? o.AssignedAgent.FullName : null))
            .ToListAsync();

        return new PagedResult<OrderListRow>(rows, total, page, pageSize);
    }

    public async Task<ServiceResult<string>> AssignAgentAsync(int orderId, string agentId, byte[] rowVersion)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null)
        {
            return ServiceResult<string>.Fail("Order not found.");
        }
        if (order.Status != OrderStatus.Pending)
        {
            return ServiceResult<string>.Fail($"Only Pending orders can be given to an agent for verification. This order is {order.Status}.");
        }

        var agentName = await (
            from u in _db.Users
            join ur in _db.UserRoles on u.Id equals ur.UserId
            join r in _db.Roles on ur.RoleId equals r.Id
            where u.Id == agentId && r.Name == Core.Constants.Roles.Agent
            select u.FullName).FirstOrDefaultAsync();
        if (agentName is null)
        {
            return ServiceResult<string>.Fail("Choose a valid agent.");
        }

        // Optimistic concurrency: refuse a stale page outright, and let the UPDATE re-check the
        // RowVersion (WHERE RowVersion = @seen) in case someone saves between this load and the save.
        if (Concurrency.IsStale(order.RowVersion, rowVersion))
        {
            return ServiceResult<string>.Fail(StaleMessage);
        }
        _db.Entry(order).Property(o => o.RowVersion).OriginalValue = rowVersion;
        order.AssignedAgentId = agentId;

        try
        {
            await _db.SaveChangesAsync();
            _logger.LogInformation("Order {OrderNo} assigned to agent {AgentId}", order.OrderNo, agentId);
            return ServiceResult<string>.Ok(agentName);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<string>.Fail(StaleMessage);
        }
    }

    public async Task<ServiceResult> CancelOrderAsync(int orderId, string reason, byte[] rowVersion)
    {
        reason = (reason ?? string.Empty).Trim();
        if (reason.Length is < 5 or > 400)
        {
            return ServiceResult.Fail("Give a reason for cancelling (5 to 400 characters).");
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
                    return ServiceResult.Fail("Order not found.");
                }
                if (order.Status is not (OrderStatus.Pending or OrderStatus.Confirmed))
                {
                    return ServiceResult.Fail($"Only Pending or Confirmed orders can be cancelled. This order is {order.Status}.");
                }
                if (Concurrency.IsStale(order.RowVersion, rowVersion))
                {
                    return ServiceResult.Fail(StaleMessage);
                }

                var wasConfirmed = order.Status == OrderStatus.Confirmed;
                if (wasConfirmed)
                {
                    await _stock.RestoreAsync(orderId); // R9: stock was reserved on confirmation
                }

                order.Status = OrderStatus.Cancelled;
                order.OverrideNote = $"Cancelled by admin: {reason}";
                await _db.SaveChangesAsync(); // UPDATE ... WHERE RowVersion = <value loaded above>
                await tx.CommitAsync();

                _logger.LogInformation("Order {OrderNo} cancelled by admin (stock restored: {Restored})", order.OrderNo, wasConfirmed);
                return ServiceResult.Ok();
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult.Fail(StaleMessage);
        }
    }

    public Task<OrderSummary?> GetOrderAsync(int id) =>
        ToSummary(_db.Orders.Where(o => o.Id == id)).FirstOrDefaultAsync();

    public Task<OrderSummary?> GetCustomerOrderAsync(int id, string userId) =>
        ToSummary(_db.Orders.Where(o => o.Id == id && o.Customer.UserId == userId)).FirstOrDefaultAsync();

    public Task<bool> OrderExistsAsync(int id) => _db.Orders.AnyAsync(o => o.Id == id);

    // ------------------------------------------------------------------

    private async Task<ServiceResult<Customer>> ResolveCustomerAsync(CreateOrderCommand cmd)
    {
        if (cmd.CustomerUserId is not null)
        {
            // Logged-in customer: always their own record, never a phone typed into a form (R11).
            var own = await _db.Customers.FirstOrDefaultAsync(c => c.UserId == cmd.CustomerUserId);
            return own is null
                ? ServiceResult<Customer>.Fail("Your customer profile was not found. Please contact the shop.")
                : ServiceResult<Customer>.Ok(own);
        }

        var phone = PhoneNormalizer.Normalize(cmd.Phone);
        if (phone is null)
        {
            return ServiceResult<Customer>.Fail("Enter a valid Pakistani mobile number, e.g. 0300 1234567 or +92 300 1234567.");
        }

        var existing = await _db.Customers.FirstOrDefaultAsync(c => c.Phone == phone);
        if (existing is not null)
        {
            return ServiceResult<Customer>.Ok(existing);
        }

        var name = cmd.CustomerName?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return ServiceResult<Customer>.Fail("This phone number is new. Enter the customer's name.");
        }

        // New customer without a login (seller-entered WhatsApp/Instagram/phone order).
        return ServiceResult<Customer>.Ok(new Customer { FullName = name, Phone = phone });
    }

    /// <summary>CG-yyMMdd-NNNN, numbered per day (UTC). The unique index on OrderNo guards against races.</summary>
    private async Task<string> NextOrderNoAsync(DateTime now)
    {
        var prefix = $"CG-{now:yyMMdd}-";
        var last = await _db.Orders.AsNoTracking()
            .Where(o => o.OrderNo.StartsWith(prefix))
            .OrderByDescending(o => o.OrderNo)
            .Select(o => o.OrderNo)
            .FirstOrDefaultAsync();

        var next = last is not null && int.TryParse(last[prefix.Length..], out var n) ? n + 1 : 1;
        return $"{prefix}{next:D4}";
    }

    private static IQueryable<OrderSummary> ToSummary(IQueryable<Order> source) =>
        source.AsNoTracking().Select(o => new OrderSummary(
            o.Id,
            o.OrderNo,
            o.Status,
            o.Source,
            o.CreatedAt,
            o.Customer.FullName,
            o.Customer.Phone,
            o.Area.City.Name,
            o.Area.Name,
            o.AddressLine,
            o.Landmark,
            o.DeliveryCharge,
            o.Total,
            o.AdvancePaid,
            o.RiskScore,
            o.RiskLevel,
            o.RiskReasons,
            o.AssignedAgentId,
            o.AssignedAgent != null ? o.AssignedAgent.FullName : null,
            o.OverrideNote,
            o.AssignedRider != null ? o.AssignedRider.FullName : null,
            o.RowVersion,
            o.Items.OrderBy(i => i.Product.Name)
                .Select(i => new OrderItemLine(i.Product.Name, i.Product.Sku, i.Quantity, i.UnitPrice))
                .ToList()));

    private static ServiceResult<OrderCreated> Fail(string message) => ServiceResult<OrderCreated>.Fail(message);
}
