using CODGuard.Infrastructure.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CODGuard.Web.HealthChecks;

/// <summary>
/// Makes GET /health answer 503 "Unhealthy" when the database is missing or unreachable, not only
/// when the app is down. The reason goes to the log; the public answer is a single word.
/// </summary>
public class DatabaseHealthCheck : IHealthCheck
{
    private readonly AppDbContext _db;

    public DatabaseHealthCheck(AppDbContext db) => _db = db;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await _db.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy(
                "Cannot open the database. If it was deleted, restart the app to create it again.");
}
