namespace CODGuard.Web;

/// <summary>Names of the rate limiter policies registered in Program.cs.</summary>
public static class RateLimitPolicies
{
    /// <summary>Public /dispute/{token} page: requests per minute per client IP (Dispute:RateLimitPerMinute).</summary>
    public const string Dispute = "dispute";
}
