using System.ComponentModel.DataAnnotations;
using CODGuard.Core.Enums;
using CODGuard.Web.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CODGuard.Web.ViewModels.Orders;

/// <summary>
/// One product line on an order form. Only ProductId and Quantity are posted back; name, price and
/// stock are re-read from the database on every request so they cannot be tampered with.
/// </summary>
public class OrderItemInputViewModel
{
    public int ProductId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int Stock { get; set; }

    [Range(0, 50, ErrorMessage = "Quantity must be between 0 and 50.")]
    public int Quantity { get; set; }
}

/// <summary>Shared address fields (R10: area + address line + landmark are required).</summary>
public abstract class DeliveryAddressViewModel
{
    [Required(ErrorMessage = "Choose the delivery area.")]
    [Display(Name = "Area")]
    public int? AreaId { get; set; }

    [Required(ErrorMessage = "Enter the address line (house, street, block).")]
    [StringLength(250, MinimumLength = 5, ErrorMessage = "Address line must be 5 to 250 characters.")]
    [Display(Name = "Address line")]
    public string AddressLine { get; set; } = string.Empty;

    [Required(ErrorMessage = "Landmark is required so the rider can find the address.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "Landmark must be 3 to 150 characters.")]
    [Display(Name = "Nearby landmark")]
    public string Landmark { get; set; } = string.Empty;

    public List<SelectListItem> AreaOptions { get; set; } = new();
}

/// <summary>Admin "New order" form: any source, customer found or created by phone.</summary>
public class AdminOrderCreateViewModel : DeliveryAddressViewModel
{
    [Required(ErrorMessage = "Choose where the order came from.")]
    [Display(Name = "Order source")]
    public OrderSource? Source { get; set; }

    [Required(ErrorMessage = "Enter the customer's mobile number.")]
    [PakistaniPhone]
    [Display(Name = "Customer mobile")]
    public string Phone { get; set; } = string.Empty;

    [StringLength(100, ErrorMessage = "Name can be at most 100 characters.")]
    [Display(Name = "Customer name (needed for a new customer)")]
    public string? CustomerName { get; set; }

    [Range(typeof(decimal), "0", "5000", ErrorMessage = "Delivery charge must be between Rs 0 and Rs 5,000.")]
    [Display(Name = "Delivery charge (Rs)")]
    public decimal? DeliveryCharge { get; set; }

    [Range(typeof(decimal), "0", "10000000", ErrorMessage = "Advance paid cannot be negative.")]
    [Display(Name = "Advance paid (Rs)")]
    public decimal AdvancePaid { get; set; }

    public List<OrderItemInputViewModel> Items { get; set; } = new();
}

/// <summary>Customer catalog: active products with a quantity box each.</summary>
public class CatalogViewModel
{
    public List<OrderItemInputViewModel> Items { get; set; } = new();
}

/// <summary>Customer checkout: the chosen items (hidden fields) plus the delivery address.</summary>
public class CheckoutViewModel : DeliveryAddressViewModel
{
    public List<OrderItemInputViewModel> Items { get; set; } = new();
    public decimal DeliveryCharge { get; set; }

    public decimal ItemsTotal => Items.Sum(i => i.Price * i.Quantity);
    public decimal Total => ItemsTotal + DeliveryCharge;
}

public class OrderLineViewModel
{
    public string ProductName { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal => UnitPrice * Quantity;
}

public class OrderDetailsViewModel
{
    public int Id { get; set; }
    public string OrderNo { get; set; } = string.Empty;
    public OrderStatus Status { get; set; }
    public OrderSource Source { get; set; }
    public DateTime CreatedAtLocal { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerPhone { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Landmark { get; set; } = string.Empty;
    public decimal DeliveryCharge { get; set; }
    public decimal Total { get; set; }
    public decimal AdvancePaid { get; set; }
    public decimal CashToCollect => Total - AdvancePaid;
    public int RiskScore { get; set; }
    public RiskLevel RiskLevel { get; set; }
    public List<string> RiskReasons { get; set; } = new();
    public List<OrderLineViewModel> Items { get; set; } = new();

    public string? AssignedAgentId { get; set; }
    public string? AssignedAgentName { get; set; }
    /// <summary>Base64 RowVersion the admin saw; posted back for optimistic concurrency.</summary>
    public string RowVersion { get; set; } = string.Empty;
    public bool CanAssignAgent => Status == OrderStatus.Pending;
    public bool CanCancel => Status is OrderStatus.Pending or OrderStatus.Confirmed;
    /// <summary>Admin note: cancel reason or high-risk dispatch override.</summary>
    public string? Note { get; set; }
    public List<CODGuard.Web.ViewModels.Verification.VerificationAttemptViewModel> VerificationAttempts { get; set; } = new();
    public string? AssignedRiderName { get; set; }
    public List<CODGuard.Web.ViewModels.Delivery.DeliveryAttemptViewModel> DeliveryAttempts { get; set; } = new();
    public List<SelectListItem> AgentOptions { get; set; } = new();

    public RiskBadgeViewModel RiskBadge => new(RiskLevel, RiskScore);
}

public record RiskBadgeViewModel(RiskLevel Level, int Score, bool Large = false);

public class CancelOrderViewModel
{
    [Required(ErrorMessage = "Give a reason for cancelling.")]
    [StringLength(400, MinimumLength = 5, ErrorMessage = "The reason must be 5 to 400 characters.")]
    public string Reason { get; set; } = string.Empty;

    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class AssignAgentViewModel
{
    [Required(ErrorMessage = "Choose an agent.")]
    public string AgentId { get; set; } = string.Empty;

    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

/// <summary>Order list filters, bound from the query string so a filtered list can be bookmarked.</summary>
public class OrderListFilterViewModel
{
    public OrderStatus? Status { get; set; }
    public RiskLevel? Risk { get; set; }
    public OrderSource? Source { get; set; }
    public int? CityId { get; set; }

    [Display(Name = "From")]
    public DateOnly? From { get; set; }

    [Display(Name = "To")]
    public DateOnly? To { get; set; }

    [StringLength(20)]
    [Display(Name = "Order no.")]
    public string? OrderNo { get; set; }

    public int Page { get; set; } = 1;
}

public class OrderListRowViewModel
{
    public int Id { get; set; }
    public string OrderNo { get; set; } = string.Empty;
    public DateTime CreatedAtLocal { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string Area { get; set; } = string.Empty;
    public OrderSource Source { get; set; }
    public decimal Total { get; set; }
    public OrderStatus Status { get; set; }
    public RiskBadgeViewModel RiskBadge { get; set; } = new(RiskLevel.Low, 0);
    public string? TopReason { get; set; }
    public int ReasonCount { get; set; }
    public string? AgentName { get; set; }
}

public class OrderListViewModel
{
    public OrderListFilterViewModel Filter { get; set; } = new();
    public List<OrderListRowViewModel> Rows { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int TotalPages { get; set; }
    public List<SelectListItem> CityOptions { get; set; } = new();
}
