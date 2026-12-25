namespace CODGuard.Core.Constants;

/// <summary>Role names used in [Authorize(Roles = ...)] and by the seeder.</summary>
public static class Roles
{
    public const string Admin = "Admin";
    public const string Agent = "Agent";
    public const string Rider = "Rider";
    public const string Customer = "Customer";

    public static readonly string[] All = { Admin, Agent, Rider, Customer };
}
