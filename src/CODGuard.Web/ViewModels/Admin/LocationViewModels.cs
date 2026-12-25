using System.ComponentModel.DataAnnotations;

namespace CODGuard.Web.ViewModels.Admin;

public class CityCardViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public List<AreaItemViewModel> Areas { get; set; } = new();
}

public class AreaItemViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int OrderCount { get; set; }
    public string Riders { get; set; } = string.Empty;
}

public class CityFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Enter the city name.")]
    [StringLength(60, MinimumLength = 2, ErrorMessage = "City name must be 2 to 60 characters.")]
    [Display(Name = "City name")]
    public string Name { get; set; } = string.Empty;
}

public class AreaFormViewModel
{
    public int? Id { get; set; }

    [Required]
    public int CityId { get; set; }

    public string CityName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter the area name.")]
    [StringLength(80, MinimumLength = 2, ErrorMessage = "Area name must be 2 to 80 characters.")]
    [Display(Name = "Area name")]
    public string Name { get; set; } = string.Empty;
}

/// <summary>Shared confirmation page for deletes (GET shows it, POST deletes).</summary>
public class ConfirmDeleteViewModel
{
    public int Id { get; set; }
    public string Heading { get; set; } = string.Empty;
    public string ItemName { get; set; } = string.Empty;
    /// <summary>Shown when the delete will be refused, so the admin knows before clicking.</summary>
    public string? BlockedReason { get; set; }
    public string? Note { get; set; }
    public string PostAction { get; set; } = string.Empty;
    public string CancelAction { get; set; } = "Index";
}
