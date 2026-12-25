using System.ComponentModel.DataAnnotations;
using CODGuard.Core.Enums;
using CODGuard.Core.Helpers;
using CODGuard.Core.Models;
using CODGuard.Web.ViewModels.Orders;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CODGuard.Web.ViewModels.Delivery;

// ---------------- Admin dispatch ----------------

public class DispatchRowViewModel
{
    public int Id { get; set; }
    public string OrderNo { get; set; } = string.Empty;
    public DateTime CreatedAtLocal { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string Area { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public decimal DeliveryCharge { get; set; }
    public decimal AdvancePaid { get; set; }
    public RiskBadgeViewModel RiskBadge { get; set; } = new(RiskLevel.Low, 0);
    public List<string> RiskReasons { get; set; } = new();
    public string? OverrideNote { get; set; }
    public string RowVersion { get; set; } = string.Empty;
    public List<SelectListItem> RiderOptions { get; set; } = new();

    /// <summary>R8: high risk without the advance or a note needs one of them before dispatch.</summary>
    public bool NeedsAdvanceOrOverride =>
        RiskBadge.Level == RiskLevel.High && AdvancePaid < DeliveryCharge && string.IsNullOrWhiteSpace(OverrideNote);
}

public class DispatchQueueViewModel
{
    public List<DispatchRowViewModel> Rows { get; set; } = new();
}

public class DispatchFormViewModel
{
    [Required(ErrorMessage = "Choose a rider.")]
    public string RiderId { get; set; } = string.Empty;

    [Range(0, 10_000_000, ErrorMessage = "Advance must be zero or more.")]
    [Display(Name = "Advance paid (Rs)")]
    public decimal? AdvancePaid { get; set; }

    [StringLength(500, ErrorMessage = "The override note can be at most 500 characters.")]
    [Display(Name = "Override note")]
    public string? OverrideNote { get; set; }

    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

// ---------------- Shared history ----------------

public class DeliveryAttemptViewModel
{
    public int AttemptNo { get; set; }
    public string RiderName { get; set; } = string.Empty;
    public DeliveryOutcome Outcome { get; set; }
    public string? Reason { get; set; }
    public DateTime AttemptedAtLocal { get; set; }
    /// <summary>Admin only: the customer's answer to this refusal (R7).</summary>
    public CODGuard.Web.ViewModels.Disputes.DisputeInfoViewModel? Dispute { get; set; }

    public static List<DeliveryAttemptViewModel> From(IEnumerable<DeliveryAttemptRow> rows) =>
        rows.Select(r => new DeliveryAttemptViewModel
        {
            AttemptNo = r.AttemptNo,
            RiderName = r.RiderName,
            Outcome = r.Outcome,
            Reason = r.Reason,
            AttemptedAtLocal = PakistanTime.FromUtc(r.AttemptedAt),
        }).ToList();
}

// ---------------- Rider ----------------

public class RiderRunItemViewModel
{
    public int Id { get; set; }
    public string OrderNo { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string PhoneMasked { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Landmark { get; set; } = string.Empty;
    public decimal CashToCollect { get; set; }
    public int AttemptsUsed { get; set; }
    public int MaxAttempts { get; set; }
    public DeliveryOutcome? LastOutcome { get; set; }
}

public class RiderRunViewModel
{
    public List<RiderRunItemViewModel> Items { get; set; } = new();
    public decimal TotalCash => Items.Sum(i => i.CashToCollect);
}

public class RiderDashboardViewModel
{
    public string RiderName { get; set; } = string.Empty;
    public int ToDeliver { get; set; }
    public int DeliveredToday { get; set; }
    public int RefusedToday { get; set; }
    public decimal CashCollectedToday { get; set; }
}

public class LogDeliveryViewModel
{
    [Required(ErrorMessage = "Choose the outcome of the delivery.")]
    public DeliveryOutcome? Outcome { get; set; }

    [StringLength(500, ErrorMessage = "The reason can be at most 500 characters.")]
    public string? Reason { get; set; }

    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class RiderDeliveryViewModel
{
    public int Id { get; set; }
    public string OrderNo { get; set; } = string.Empty;
    public OrderStatus Status { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string PhoneMasked { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Landmark { get; set; } = string.Empty;
    public decimal CashToCollect { get; set; }
    public List<OrderLineViewModel> Items { get; set; } = new();
    public List<DeliveryAttemptViewModel> Attempts { get; set; } = new();
    public int MaxAttempts { get; set; }
    public int AttemptsLeft => Math.Max(0, MaxAttempts - Attempts.Count);
    public bool CanLog => Status == OrderStatus.Dispatched && AttemptsLeft > 0;
    public bool IsLastAttempt => AttemptsLeft == 1;
    public LogDeliveryViewModel Form { get; set; } = new();
}
