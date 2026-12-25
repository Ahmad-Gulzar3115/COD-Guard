using CODGuard.Core.Common;
using CODGuard.Core.Entities;
using CODGuard.Core.Risk;

namespace CODGuard.Core.Interfaces;

/// <summary>R8: gathers the facts for an order and scores it with RiskCalculator.</summary>
public interface IRiskService
{
    /// <summary>Scores an order that may not be saved yet (used on creation, so creation stays one save).</summary>
    Task<RiskResult> EvaluateAsync(Order order);

    /// <summary>Re-scores a saved order and stores score, level and reasons (after verification, or on request).</summary>
    Task<ServiceResult<RiskResult>> RecomputeAsync(int orderId);
}
