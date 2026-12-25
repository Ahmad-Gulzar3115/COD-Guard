namespace CODGuard.Core.Common;

/// <summary>
/// Outcome of a service write. Business rule failures are returned as a friendly message
/// (shown in a TempData alert) instead of being thrown as exceptions.
/// </summary>
public class ServiceResult
{
    public bool Succeeded { get; }
    public string? Error { get; }

    protected ServiceResult(bool succeeded, string? error)
    {
        Succeeded = succeeded;
        Error = error;
    }

    public static ServiceResult Ok() => new(true, null);
    public static ServiceResult Fail(string error) => new(false, error);
}

public sealed class ServiceResult<T> : ServiceResult
{
    public T? Value { get; }

    private ServiceResult(bool succeeded, T? value, string? error) : base(succeeded, error)
    {
        Value = value;
    }

    public static ServiceResult<T> Ok(T value) => new(true, value, null);
    public static new ServiceResult<T> Fail(string error) => new(false, default, error);
}
