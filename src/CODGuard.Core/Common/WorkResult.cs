namespace CODGuard.Core.Common;

/// <summary>
/// Result of an action by a staff member on an order that must be theirs (R4/R5):
/// success, a friendly failure, or Forbidden (the controller returns 403).
/// </summary>
public sealed record WorkResult<T>(bool Succeeded, bool IsForbidden, string? Error, T? Value)
{
    public static WorkResult<T> Ok(T value) => new(true, false, null, value);
    public static WorkResult<T> Fail(string error) => new(false, false, error, default);
    public static WorkResult<T> Forbidden() => new(false, true, "This order is not assigned to you.", default);
}
