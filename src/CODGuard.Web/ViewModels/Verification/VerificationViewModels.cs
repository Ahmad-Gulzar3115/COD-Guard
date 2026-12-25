using System.ComponentModel.DataAnnotations;
using CODGuard.Core.Enums;
using CODGuard.Core.Helpers;
using CODGuard.Core.Models;
using CODGuard.Web.ViewModels.Orders;

namespace CODGuard.Web.ViewModels.Verification;

public class VerificationAttemptViewModel
{
    public int AttemptNo { get; set; }
    public string AgentName { get; set; } = string.Empty;
    public VerificationOutcome Outcome { get; set; }
    public string? Notes { get; set; }
    public DateTime AttemptedAtLocal { get; set; }

    public static List<VerificationAttemptViewModel> From(IEnumerable<VerificationAttemptRow> rows) =>
        rows.Select(r => new VerificationAttemptViewModel
        {
            AttemptNo = r.AttemptNo,
            AgentName = r.AgentName,
            Outcome = r.Outcome,
            Notes = r.Notes,
            AttemptedAtLocal = PakistanTime.FromUtc(r.AttemptedAt),
        }).ToList();
}

public class AgentQueueItemViewModel
{
    public int Id { get; set; }
    public string OrderNo { get; set; } = string.Empty;
    public DateTime CreatedAtLocal { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerPhone { get; set; } = string.Empty;
    public string Area { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public RiskBadgeViewModel RiskBadge { get; set; } = new(RiskLevel.Low, 0);
    public List<string> RiskReasons { get; set; } = new();
    public int AttemptsUsed { get; set; }
    public int MaxAttempts { get; set; }
}

public class AgentQueueViewModel
{
    public List<AgentQueueItemViewModel> Items { get; set; } = new();
}

public class AgentDashboardViewModel
{
    public string AgentName { get; set; } = string.Empty;
    public int PendingToCall { get; set; }
    public int ConfirmedToday { get; set; }
    public int CancelledToday { get; set; }
}

public class LogAttemptViewModel
{
    [Required(ErrorMessage = "Choose the outcome of the call.")]
    public VerificationOutcome? Outcome { get; set; }

    [StringLength(500, ErrorMessage = "Notes can be at most 500 characters.")]
    public string? Notes { get; set; }

    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class VerificationDetailsViewModel
{
    public OrderDetailsViewModel Order { get; set; } = new();
    public List<VerificationAttemptViewModel> Attempts { get; set; } = new();
    public int MaxAttempts { get; set; }
    public int AttemptsLeft => Math.Max(0, MaxAttempts - Attempts.Count);
    public bool CanLog => Order.Status == OrderStatus.Pending && AttemptsLeft > 0;
    public bool IsLastAttempt => AttemptsLeft == 1;

    /// <summary>Simulated WhatsApp: the agent copies this text or opens the wa.me link manually.</summary>
    public string MessageText { get; set; } = string.Empty;
    public string? WhatsAppLink { get; set; }
    public string TelLink => $"tel:{Order.CustomerPhone}";

    public LogAttemptViewModel Form { get; set; } = new();
}
