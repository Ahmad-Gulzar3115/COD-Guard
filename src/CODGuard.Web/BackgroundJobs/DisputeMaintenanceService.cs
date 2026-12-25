using CODGuard.Core.Interfaces;
using CODGuard.Core.Options;
using Microsoft.Extensions.Options;

namespace CODGuard.Web.BackgroundJobs;

/// <summary>
/// Runs on start and then every Dispute:MaintenanceIntervalMinutes:
/// expires unanswered refusal disputes (R7) and returns parcels not reattempted within the window (R6).
/// The work itself is in IDisputeService; this class only schedules it in its own DI scope.
/// </summary>
public sealed class DisputeMaintenanceService : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IOptionsMonitor<DisputeOptions> _options;
    private readonly ILogger<DisputeMaintenanceService> _logger;

    public DisputeMaintenanceService(
        IServiceScopeFactory scopes,
        IOptionsMonitor<DisputeOptions> options,
        ILogger<DisputeMaintenanceService> logger)
    {
        _scopes = scopes;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopes.CreateAsyncScope();
                var disputes = scope.ServiceProvider.GetRequiredService<IDisputeService>();
                await disputes.RunMaintenanceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Never let one failed run stop the job; it tries again next interval.
                _logger.LogError(ex, "Dispute maintenance run failed");
            }

            var minutes = Math.Max(1, _options.CurrentValue.MaintenanceIntervalMinutes);
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(minutes), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
