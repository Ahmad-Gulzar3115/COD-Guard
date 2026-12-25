using System.ComponentModel.DataAnnotations;
using CODGuard.Web.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CODGuard.Web.ViewModels.Admin;

public class StaffListItemViewModel
{
    public string Id { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string Role { get; set; } = string.Empty;
    public bool IsRider { get; set; }
    public bool IsLockedOut { get; set; }
    public List<string> Areas { get; set; } = new();

    // R12 rider reliability over the configured period.
    public int Refusals { get; set; }
    public int DeniedDisputes { get; set; }
    public double? Reliability { get; set; }

    public string ReliabilityCss => Reliability switch
    {
        null => "text-bg-light border",
        >= 0.9 => "text-bg-success",
        >= 0.7 => "text-bg-warning",
        _ => "text-bg-danger",
    };
}

public class StaffCreateViewModel
{
    [Required(ErrorMessage = "Enter the full name.")]
    [StringLength(100, MinimumLength = 3, ErrorMessage = "Name must be 3 to 100 characters.")]
    [Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter the email used to log in.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256)]
    [Display(Name = "Email (login)")]
    public string Email { get; set; } = string.Empty;

    [PakistaniPhone]
    [Display(Name = "Mobile number (optional)")]
    public string? Phone { get; set; }

    [Required(ErrorMessage = "Choose Agent or Rider.")]
    [RegularExpression("^(Agent|Rider)$", ErrorMessage = "Choose Agent or Rider.")]
    [Display(Name = "Role")]
    public string Role { get; set; } = string.Empty;

    [Required(ErrorMessage = "Set an initial password.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters.")]
    [DataType(DataType.Password)]
    [Display(Name = "Initial password")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirm the password.")]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;

    public static IEnumerable<SelectListItem> RoleOptions => new[]
    {
        new SelectListItem("Agent (verifies orders by phone)", "Agent"),
        new SelectListItem("Rider (delivers parcels)", "Rider"),
    };
}

public class RiderAreaItemViewModel
{
    public int AreaId { get; set; }
    public string AreaName { get; set; } = string.Empty;
    public string CityName { get; set; } = string.Empty;
}

public class RiderAreasViewModel
{
    public string RiderId { get; set; } = string.Empty;
    public string RiderName { get; set; } = string.Empty;
    public List<RiderAreaItemViewModel> Areas { get; set; } = new();

    [Required(ErrorMessage = "Choose an area to add.")]
    [Display(Name = "Area")]
    public int? AreaId { get; set; }

    public List<SelectListItem> AreaOptions { get; set; } = new();
}
