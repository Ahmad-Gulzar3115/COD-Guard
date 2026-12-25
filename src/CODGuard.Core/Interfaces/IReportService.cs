using CODGuard.Core.Models;

namespace CODGuard.Core.Interfaces;

/// <summary>Reporting and analytics (CLAUDE.md "Metrics"). One call returns every section for a filter.</summary>
public interface IReportService
{
    Task<ReportData> GetReportAsync(ReportFilter filter);
}
