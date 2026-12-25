using System.Diagnostics;
using CODGuard.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CODGuard.Web.Controllers;

/// <summary>
/// Friendly error pages. [AllowAnonymous] by necessity: an error page must also work for signed-out users
/// and on the public dispute page. It shows no data and no exception details, only a reference id
/// that matches the server log. No HTTP-verb attribute, so errors during a POST are shown as well.
/// [IgnoreAntiforgeryToken]: a failed POST is re-executed here as a POST; checking the token again would
/// hide the friendly page (e.g. the 400 for a bad token). This action changes nothing, so it is safe.
/// </summary>
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[Route("Error")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public class ErrorController : Controller
{
    private readonly ILogger<ErrorController> _logger;

    public ErrorController(ILogger<ErrorController> logger) => _logger = logger;

    private string ReferenceId => Activity.Current?.TraceId.ToString() ?? HttpContext.TraceIdentifier;

    /// <summary>Unhandled exception (500). The exception middleware has already logged the full exception.</summary>
    [Route("")]
    public IActionResult Index()
    {
        var feature = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
        _logger.LogError("Unhandled error on {Method} {Path}; shown to the user as reference {ReferenceId}",
            HttpContext.Request.Method, feature?.Path ?? "(unknown)", ReferenceId);

        Response.StatusCode = StatusCodes.Status500InternalServerError;
        return View("Error", new ErrorPageViewModel
        {
            StatusCode = 500,
            Title = "Something went wrong",
            Message = "Sorry, we could not complete your request. Please try again in a moment. " +
                      "If it keeps happening, tell the shop this reference so we can find the problem.",
            ReferenceId = ReferenceId,
        });
    }

    /// <summary>Status codes without a body (404, 400, 403, 429…), re-executed here by UseStatusCodePagesWithReExecute.</summary>
    [Route("{code:int}")]
    public IActionResult Status(int code)
    {
        var original = HttpContext.Features.Get<IStatusCodeReExecuteFeature>();
        if (code == 404)
        {
            _logger.LogInformation("404 for {Path}", original?.OriginalPath ?? "(direct)");
        }

        Response.StatusCode = code is >= 400 and <= 599 ? code : 400;
        var (title, message) = code switch
        {
            404 => ("Page not found", "The page you asked for does not exist or has moved. Check the address, or go back to your dashboard."),
            403 => ("Access denied", "You do not have permission to open this page."),
            429 => ("Too many requests", "Please wait a minute and then try again."),
            400 => ("Bad request", "The request could not be understood. Please go back, reload the page and try again."),
            _ => ("Something went wrong", "Please go back and try again."),
        };

        return View("Error", new ErrorPageViewModel
        {
            StatusCode = Response.StatusCode,
            Title = title,
            Message = message,
            ReferenceId = code >= 500 ? ReferenceId : null,
        });
    }
}
