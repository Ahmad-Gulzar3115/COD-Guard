using Microsoft.AspNetCore.Identity;

namespace CODGuard.Core.Entities;

/// <summary>Login account for every role (Admin, Agent, Rider, Customer).</summary>
public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;

    /// <summary>Areas this user covers when they are a Rider (R4).</summary>
    public ICollection<RiderArea> RiderAreas { get; set; } = new List<RiderArea>();
}
