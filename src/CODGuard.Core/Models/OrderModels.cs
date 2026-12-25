using CODGuard.Core.Enums;

namespace CODGuard.Core.Models;

public sealed record OrderItemCommand(int ProductId, int Quantity);

/// <summary>
/// Everything needed to create an order. For a logged-in customer, CustomerUserId is set and the
/// customer (and phone) come from their own record; Phone and CustomerName are ignored.
/// </summary>
public sealed record CreateOrderCommand(
    OrderSource Source,
    string? Phone,
    string? CustomerName,
    string? CustomerUserId,
    int AreaId,
    string AddressLine,
    string Landmark,
    IReadOnlyList<OrderItemCommand> Items,
    decimal? DeliveryCharge,
    decimal AdvancePaid);

/// <summary>Result of a successful order creation. DuplicateWarning is set when R1 flagged it.</summary>
public sealed record OrderCreated(int Id, string OrderNo, string? DuplicateWarning, int RiskScore, RiskLevel RiskLevel);

public sealed record CustomerLookup(int Id, string FullName, string Phone, bool HasLogin);

/// <summary>An active product as shown in the catalog and the admin order form.</summary>
public sealed record CatalogProduct(int Id, string Name, string Sku, decimal Price, int Stock);

public sealed record OrderItemLine(string ProductName, string Sku, int Quantity, decimal UnitPrice);

public sealed record OrderSummary(
    int Id,
    string OrderNo,
    OrderStatus Status,
    OrderSource Source,
    DateTime CreatedAt,
    string CustomerName,
    string CustomerPhone,
    string CityName,
    string AreaName,
    string AddressLine,
    string Landmark,
    decimal DeliveryCharge,
    decimal Total,
    decimal AdvancePaid,
    int RiskScore,
    RiskLevel RiskLevel,
    string? RiskReasons,
    string? AssignedAgentId,
    string? AssignedAgentName,
    string? Note,
    string? AssignedRiderName,
    byte[] RowVersion,
    IReadOnlyList<OrderItemLine> Items);

/// <summary>Admin order list filters. Dates are Pakistan calendar days (inclusive).</summary>
public sealed record OrderFilter(
    OrderStatus? Status = null,
    RiskLevel? RiskLevel = null,
    OrderSource? Source = null,
    int? CityId = null,
    DateOnly? From = null,
    DateOnly? To = null,
    string? OrderNo = null);

public sealed record OrderListRow(
    int Id,
    string OrderNo,
    DateTime CreatedAt,
    string CustomerName,
    string CityName,
    string AreaName,
    OrderSource Source,
    decimal Total,
    OrderStatus Status,
    int RiskScore,
    RiskLevel RiskLevel,
    string? RiskReasons,
    string? AssignedAgentName);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
{
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
}

/// <summary>A staff member for dropdowns.</summary>
public sealed record StaffOption(string Id, string FullName);
