namespace CODGuard.Core.Options;

/// <summary>
/// Demo account passwords, bound from the "Seed" configuration section
/// (appsettings.Development.json locally, User Secrets or Azure App Settings later). Never hard-coded.
/// </summary>
public class SeedOptions
{
    public const string SectionName = "Seed";

    public string AdminPassword { get; set; } = string.Empty;
    public string StaffPassword { get; set; } = string.Empty;
    public string CustomerPassword { get; set; } = string.Empty;
}
