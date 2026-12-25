using System.ComponentModel.DataAnnotations;
using CODGuard.Core.Enums;
using CODGuard.Core.Rules;
using CODGuard.Web.ViewModels.Orders;

namespace CODGuard.Web.ViewModels.Customer;

public static class CustomerStatus
{
    /// <summary>Friendly status wording for customers.</summary>
    public static string Text(OrderStatus status) => status switch
    {
        OrderStatus.Pending => "Awaiting confirmation",
        OrderStatus.Confirmed => "Confirmed",
        OrderStatus.Dispatched => "Out for delivery",
        OrderStatus.Delivered => "Delivered",
        OrderStatus.Cancelled => "Cancelled",
        OrderStatus.Returned => "Returned",
        _ => status.ToString(),
    };

    public static string Css(OrderStatus status) => status switch
    {
        OrderStatus.Delivered => "text-bg-success",
        OrderStatus.Dispatched => "text-bg-primary",
        OrderStatus.Confirmed => "text-bg-info",
        OrderStatus.Pending => "text-bg-warning",
        _ => "text-bg-secondary",
    };
}

public class CustomerOrderRowViewModel
{
    public int Id { get; set; }
    public string OrderNo { get; set; } = string.Empty;
    public DateTime CreatedAtLocal { get; set; }
    public OrderStatus Status { get; set; }
    public decimal CashToPay { get; set; }
    public int ItemCount { get; set; }
    public bool HasOpenDispute { get; set; }
    public string StatusText => CustomerStatus.Text(Status);
    public string StatusCss => CustomerStatus.Css(Status);
}

public class PendingDisputeViewModel
{
    public int DisputeId { get; set; }
    public int OrderId { get; set; }
    public string OrderNo { get; set; } = string.Empty;
    public DateTime RefusedAtLocal { get; set; }
    public string? RiderReason { get; set; }
    public DateTime ExpiresAtLocal { get; set; }
}

public class CustomerDashboardViewModel
{
    public List<PendingDisputeViewModel> PendingDisputes { get; set; } = new();
    public List<CustomerOrderRowViewModel> Orders { get; set; } = new();
    public int Active => Orders.Count(o => o.Status is OrderStatus.Pending or OrderStatus.Confirmed or OrderStatus.Dispatched);
    public int Delivered => Orders.Count(o => o.Status == OrderStatus.Delivered);
    public int Closed => Orders.Count(o => o.Status is OrderStatus.Cancelled or OrderStatus.Returned);
}

public class TimelineStepViewModel
{
    public string Title { get; set; } = string.Empty;
    public string? Detail { get; set; }
    public DateTime? AtLocal { get; set; }
    public TimelineState State { get; set; }

    public string DotCss => State switch
    {
        TimelineState.Done => "bg-success",
        TimelineState.Current => "bg-primary",
        TimelineState.Problem => "bg-danger",
        _ => "bg-secondary-subtle border",
    };
}

public class CustomerOrderDetailsViewModel
{
    public OrderDetailsViewModel Order { get; set; } = new();
    public List<TimelineStepViewModel> Timeline { get; set; } = new();
    public PendingDisputeViewModel? OpenDispute { get; set; }
    public string StatusText => CustomerStatus.Text(Order.Status);
    public string StatusCss => CustomerStatus.Css(Order.Status);
}

/// <summary>Customer's answer to a refusal from the dashboard (R7, logged-in path).</summary>
public class AnswerDisputeViewModel
{
    [Required]
    public int DisputeId { get; set; }

    /// <summary>"refused" or "notcame".</summary>
    [Required]
    public string Answer { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "The comment can be at most 500 characters.")]
    public string? Comment { get; set; }

    /// <summary>Order page to return to, if answered there.</summary>
    public int? ReturnOrderId { get; set; }
}
