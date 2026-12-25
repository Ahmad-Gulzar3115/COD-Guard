using CODGuard.Core.Helpers;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Services;
using CODGuard.Web.ViewModels.Disputes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CODGuard.Web.Controllers;

/// <summary>
/// R7 public dispute page: the ONLY anonymous page with data. It is protected by the token itself
/// (32 random bytes, only its SHA-256 hash stored, single use, 48 h expiry) and by per-IP rate limiting.
/// It shows the order number and a masked phone only.
/// </summary>
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.Dispute)]
[Route("dispute")]
public class DisputeController : Controller
{
    private readonly IDisputeService _disputes;

    public DisputeController(IDisputeService disputes) => _disputes = disputes;

    [HttpGet("{token}")]
    public async Task<IActionResult> Index(string token)
    {
        NoLeakHeaders();
        var lookup = await _disputes.LookupAsync(token);
        return View(BuildPage(token, lookup));
    }

    [HttpPost("{token}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Answer(string token, DisputeAnswerViewModel form)
    {
        NoLeakHeaders();
        if (!ModelState.IsValid || form.Answer is not ("refused" or "notcame"))
        {
            var page = BuildPage(token, await _disputes.LookupAsync(token));
            page.Comment = form.Comment;
            ModelState.AddModelError(string.Empty, "Please press one of the two buttons.");
            return View(nameof(Index), page);
        }

        var result = await _disputes.AnswerByTokenAsync(token, form.Answer == "refused", form.Comment);
        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Index), new { token });
        }

        return RedirectToAction(nameof(Thanks), new { answer = form.Answer });
    }

    [HttpGet("thanks")]
    public IActionResult Thanks(string? answer)
    {
        NoLeakHeaders();
        ViewData["Denied"] = answer == "notcame";
        return View();
    }

    private static DisputePageViewModel BuildPage(string token, DisputeLookupResult lookup) => new()
    {
        Status = lookup.Status,
        Token = token,
        OrderNo = lookup.View?.OrderNo,
        PhoneMasked = lookup.View?.PhoneMasked,
        RefusedAtLocal = lookup.View is null ? null : PakistanTime.FromUtc(lookup.View.RefusedAt),
        RiderReason = lookup.View?.RiderReason,
        ExpiresAtLocal = lookup.View is null ? null : PakistanTime.FromUtc(lookup.View.ExpiresAt),
        Message = lookup.Status == DisputeLookup.Open ? string.Empty : DisputeService.MessageFor(lookup.Status),
    };

    /// <summary>The token is in the URL: never send it to other sites (Referer) or keep it in caches.</summary>
    private void NoLeakHeaders()
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers.CacheControl = "no-cache, no-store"; // same values antiforgery wants, so it does not warn
        Response.Headers.Pragma = "no-cache";
        Response.Headers["X-Robots-Tag"] = "noindex";
    }
}
