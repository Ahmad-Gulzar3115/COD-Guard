using System.ComponentModel.DataAnnotations;
using CODGuard.Core.Enums;
using CODGuard.Core.Models;
using CODGuard.Web.ViewModels.Orders;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CODGuard.Web.ViewModels.Disputes;

/// <summary>Public dispute page: order number and masked phone only (R7).</summary>
public class DisputePageViewModel
{
    public DisputeLookup Status { get; set; }
    public string Token { get; set; } = string.Empty;
    public string? OrderNo { get; set; }
    public string? PhoneMasked { get; set; }
    public DateTime? RefusedAtLocal { get; set; }
    public string? RiderReason { get; set; }
    public DateTime? ExpiresAtLocal { get; set; }
    public string Message { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "The comment can be at most 500 characters.")]
    [Display(Name = "Anything to add? (optional)")]
    public string? Comment { get; set; }
}

public class DisputeAnswerViewModel
{
    /// <summary>"refused" or "notcame".</summary>
    [Required]
    public string Answer { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "The comment can be at most 500 characters.")]
    public string? Comment { get; set; }
}

// ---------------- Admin reattempt alerts ----------------

public class ReattemptAlertViewModel
{
    public int OrderId { get; set; }
    public string OrderNo { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string Area { get; set; } = string.Empty;
    public string RiderName { get; set; } = string.Empty;
    public string? RefusalReason { get; set; }
    public DateTime RefusedAtLocal { get; set; }
    public DateTime DeadlineLocal { get; set; }
    public TimeSpan TimeLeft { get; set; }
    public bool Overdue => TimeLeft <= TimeSpan.Zero;
    public int? DisputeId { get; set; }
    public DisputeResponse? DisputeResponse { get; set; }
    public string? CustomerComment { get; set; }
    public string RowVersion { get; set; } = string.Empty;
    public List<SelectListItem> RiderOptions { get; set; } = new();

    public bool CanSendLink => DisputeId is not null && DisputeResponse == Core.Enums.DisputeResponse.Pending;

    public string TimeLeftText => Overdue
        ? "window closed"
        : $"{(int)TimeLeft.TotalHours} h {TimeLeft.Minutes} m left";
}

public class AdminDashboardViewModel
{
    public required ReportSummary Summary { get; set; }
    public int SummaryDays { get; set; }
    public List<ReattemptAlertViewModel> ReattemptAlerts { get; set; } = new();
    public double ReattemptWindowHours { get; set; }
}

public class IssuedLinkViewModel
{
    public string OrderNo { get; set; } = string.Empty;
    public string Link { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? WhatsAppLink { get; set; }
}

public class ReattemptFormViewModel
{
    [Required(ErrorMessage = "Choose a rider.")]
    public string RiderId { get; set; } = string.Empty;

    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

/// <summary>Dispute line under a Refused attempt on the admin order page.</summary>
public class DisputeInfoViewModel
{
    public int Id { get; set; }
    public int AttemptNo { get; set; }
    /// <summary>True while the customer can still answer (the admin may send a link).</summary>
    public bool CanSendLink { get; set; }
    public DisputeResponse Response { get; set; }
    public DateTime ExpiresAtLocal { get; set; }
    public DateTime? RespondedAtLocal { get; set; }
    public string? CustomerComment { get; set; }

    public string ResponseText => Response switch
    {
        Core.Enums.DisputeResponse.CustomerConfirmedRefusal => "Customer confirmed the refusal",
        Core.Enums.DisputeResponse.CustomerDeniedRefusal => "Customer says the rider never came",
        Core.Enums.DisputeResponse.Expired => "No answer (expired): counts as a verified refusal",
        _ => "Waiting for the customer's answer",
    };
}
