using CODGuard.Core.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CODGuard.Web.Controllers;

/// <summary>Public landing page. Signed-in users are sent straight to their role's dashboard.</summary>
[Authorize]
public class HomeController : Controller
{
    /// <summary>Anonymous so visitors see the landing page with Log in / Register; it shows no data.</summary>
    [AllowAnonymous]
    [HttpGet]
    public IActionResult Index()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            var role = Roles.All.FirstOrDefault(User.IsInRole);
            if (role is not null)
            {
                return RedirectToAction("Index", "Dashboard", new { area = role });
            }
        }

        return View();
    }
}
