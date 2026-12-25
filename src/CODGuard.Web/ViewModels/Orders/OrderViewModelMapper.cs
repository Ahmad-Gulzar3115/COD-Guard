using CODGuard.Core.Helpers;
using CODGuard.Core.Models;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CODGuard.Web.ViewModels.Orders;

/// <summary>Maps service read models to order ViewModels (shared by Admin and Customer controllers).</summary>
public static class OrderViewModelMapper
{
    public static List<SelectListItem> ToAreaOptions(IEnumerable<AreaOption> areas)
    {
        var list = areas.ToList();
        var groups = list.Select(a => a.CityName).Distinct().ToDictionary(c => c, c => new SelectListGroup { Name = c });
        return list.Select(a => new SelectListItem { Value = a.Id.ToString(), Text = a.Name, Group = groups[a.CityName] }).ToList();
    }

    /// <summary>
    /// Builds product lines from the current catalog, keeping quantities that were posted back.
    /// Name, price and stock always come from the catalog (database), not from the browser.
    /// </summary>
    public static List<OrderItemInputViewModel> MergeItems(IEnumerable<CatalogProduct> catalog, IEnumerable<OrderItemInputViewModel>? posted)
    {
        var quantities = (posted ?? Enumerable.Empty<OrderItemInputViewModel>())
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));

        return catalog.Select(p => new OrderItemInputViewModel
        {
            ProductId = p.Id,
            Name = p.Name,
            Sku = p.Sku,
            Price = p.Price,
            Stock = p.Stock,
            Quantity = quantities.TryGetValue(p.Id, out var q) ? q : 0,
        }).ToList();
    }

    public static List<string> SplitReasons(string? reasons) =>
        (reasons ?? string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

    public static OrderDetailsViewModel ToDetails(OrderSummary o) => new()
    {
        Id = o.Id,
        OrderNo = o.OrderNo,
        Status = o.Status,
        Source = o.Source,
        CreatedAtLocal = PakistanTime.FromUtc(o.CreatedAt),
        CustomerName = o.CustomerName,
        CustomerPhone = o.CustomerPhone,
        Address = $"{o.AddressLine}, {o.AreaName}, {o.CityName}",
        Landmark = o.Landmark,
        DeliveryCharge = o.DeliveryCharge,
        Total = o.Total,
        AdvancePaid = o.AdvancePaid,
        RiskScore = o.RiskScore,
        RiskLevel = o.RiskLevel,
        RiskReasons = SplitReasons(o.RiskReasons),
        AssignedAgentId = o.AssignedAgentId,
        AssignedAgentName = o.AssignedAgentName,
        Note = o.Note,
        AssignedRiderName = o.AssignedRiderName,
        RowVersion = Convert.ToBase64String(o.RowVersion),
        Items = o.Items.Select(i => new OrderLineViewModel
        {
            ProductName = i.ProductName,
            Sku = i.Sku,
            Quantity = i.Quantity,
            UnitPrice = i.UnitPrice,
        }).ToList(),
    };

    public static OrderListRowViewModel ToListRow(OrderListRow r)
    {
        var reasons = SplitReasons(r.RiskReasons);
        return new OrderListRowViewModel
        {
            Id = r.Id,
            OrderNo = r.OrderNo,
            CreatedAtLocal = PakistanTime.FromUtc(r.CreatedAt),
            CustomerName = r.CustomerName,
            Area = $"{r.AreaName}, {r.CityName}",
            Source = r.Source,
            Total = r.Total,
            Status = r.Status,
            RiskBadge = new RiskBadgeViewModel(r.RiskLevel, r.RiskScore),
            TopReason = reasons.FirstOrDefault(),
            ReasonCount = reasons.Count,
            AgentName = r.AssignedAgentName,
        };
    }
}
