namespace CODGuard.Web.ViewModels;

/// <summary>Friendly error page: no exception details, only what the user needs.</summary>
public class ErrorPageViewModel
{
    public int StatusCode { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;

    /// <summary>Reference the user can quote; the same id is in the server log.</summary>
    public string? ReferenceId { get; set; }
}
