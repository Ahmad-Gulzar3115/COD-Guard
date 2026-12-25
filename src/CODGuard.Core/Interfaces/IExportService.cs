using CODGuard.Core.Models;

namespace CODGuard.Core.Interfaces;

/// <summary>One report tab: what an export contains.</summary>
public enum ReportSection { Analytics, Riders, Agents, Areas }

/// <summary>Header information printed on every export.</summary>
public sealed record ExportHeader(string Title, string FilterSummary, DateTime GeneratedAtLocal);

/// <summary>
/// Renders report data to PDF (QuestPDF) or Excel (ClosedXML). It never queries the database:
/// callers pass the same ReportData the screen shows, so exported rows always match the screen.
/// </summary>
public interface IExportService
{
    byte[] ToPdf(ReportData data, ReportSection section, ExportHeader header);

    byte[] ToExcel(ReportData data, ReportSection section, ExportHeader header);
}
