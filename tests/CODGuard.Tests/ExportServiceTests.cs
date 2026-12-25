using System.Text;
using ClosedXML.Excel;
using CODGuard.Core.Enums;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Core.Options;
using CODGuard.Services.Export;
using Microsoft.Extensions.Options;

namespace CODGuard.Tests;

/// <summary>Step 12: exports contain exactly the report rows (no database needed).</summary>
public class ExportServiceTests
{
    private static readonly ExportService Export = new(Options.Create(new BusinessOptions { ShopName = "Test Shop" }));
    private static readonly ExportHeader Header = new("Rider performance report", "01 Dec 2026 to 18 Dec 2026 · Risk: High", new DateTime(2026, 12, 18, 16, 30, 0));

    private static ReportData Sample(bool empty = false)
    {
        var filter = new ReportFilter(new DateTime(2026, 11, 30, 19, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 18, 19, 0, 0, DateTimeKind.Utc));
        var summary = new ReportSummary(8, 7, 6, 5, 1, 3, 2, 300m);
        if (empty)
        {
            return new ReportData(filter, new ReportSummary(0, 0, 0, 0, 0, 0, 0, 300m), [], [], [], [], []);
        }
        return new ReportData(filter, summary,
            [new TrendPoint(new DateOnly(2026, 12, 18), 5, 1, 3)],
            [new AreaReportRow(2, "DHA", "Lahore", 6, 5, 1, 3)],
            [new RiderReportRow("r1", "Usman Ali", 5, 1, 3, 6, 2), new RiderReportRow("r2", "Hamza Iqbal", 0, 0, 0, 0, 0)],
            [new AgentReportRow("a1", "Bilal Ahmed", 8, 7, 6, 13, 7)],
            [new SourceReportRow(OrderSource.WhatsApp, 7, 5, 1, 3)]);
    }

    private static XLWorkbook Open(byte[] bytes) => new(new MemoryStream(bytes));

    [Theory]
    [InlineData(ReportSection.Analytics)]
    [InlineData(ReportSection.Riders)]
    [InlineData(ReportSection.Agents)]
    [InlineData(ReportSection.Areas)]
    public void Pdf_is_a_real_pdf_for_every_section(ReportSection section)
    {
        var pdf = Export.ToPdf(Sample(), section, Header);

        Assert.True(pdf.Length > 1000);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [Fact]
    public void Pdf_works_with_no_data()
    {
        var pdf = Export.ToPdf(Sample(empty: true), ReportSection.Analytics, Header);

        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [Fact]
    public void Excel_rider_sheet_matches_the_report_rows()
    {
        using var wb = Open(Export.ToExcel(Sample(), ReportSection.Riders, Header));

        Assert.Equal(["Info", "Rider performance"], wb.Worksheets.Select(w => w.Name).ToArray());
        var ws = wb.Worksheet("Rider performance");
        Assert.Equal("Rider", ws.Cell(1, 1).GetString());
        Assert.Equal("Reliability", ws.Cell(1, 10).GetString());

        // Usman: 5 dispatched, 1 delivered, 3 returned, 20%, 60%, 6 refusals, 2 disputed, 33.3%, 66.7%
        Assert.Equal("Usman Ali", ws.Cell(2, 1).GetString());
        Assert.Equal([5d, 1d, 3d], new[] { 2, 3, 4 }.Select(c => ws.Cell(2, c).GetDouble()).ToArray());
        Assert.Equal(0.2, ws.Cell(2, 5).GetDouble(), 3);
        Assert.Equal(0.6, ws.Cell(2, 6).GetDouble(), 3);
        Assert.Equal(6, ws.Cell(2, 7).GetDouble());
        Assert.Equal(2, ws.Cell(2, 8).GetDouble());
        Assert.Equal(0.333, ws.Cell(2, 9).GetDouble(), 3);
        Assert.Equal(0.667, ws.Cell(2, 10).GetDouble(), 3);
        Assert.Equal("0.0%", ws.Cell(2, 5).Style.NumberFormat.Format);

        // Hamza: no dispatches → percentages left blank, not 0%.
        Assert.Equal("Hamza Iqbal", ws.Cell(3, 1).GetString());
        Assert.True(ws.Cell(3, 5).IsEmpty());
        Assert.Equal(3, ws.LastRowUsed()!.RowNumber());
    }

    [Fact]
    public void Excel_info_sheet_has_title_filters_and_time()
    {
        using var wb = Open(Export.ToExcel(Sample(), ReportSection.Agents, Header));
        var info = wb.Worksheet("Info");

        Assert.Equal("Rider performance report", info.Cell(1, 1).GetString());
        Assert.Equal("Test Shop", info.Cell(2, 2).GetString());
        Assert.Equal(Header.FilterSummary, info.Cell(3, 2).GetString());
        Assert.Equal(Header.GeneratedAtLocal, info.Cell(4, 2).GetDateTime());
    }

    [Fact]
    public void Excel_analytics_has_summary_trend_areas_sources()
    {
        using var wb = Open(Export.ToExcel(Sample(), ReportSection.Analytics, Header));

        Assert.Equal(["Info", "Summary", "Daily trend (by order day)", "Areas", "Order sources"], wb.Worksheets.Select(w => w.Name).ToArray());
        var s = wb.Worksheet("Summary");
        Assert.Equal("Confirmation rate", s.Cell(5, 1).GetString());
        Assert.Equal(0.857, s.Cell(5, 2).GetDouble(), 3);
        Assert.Equal("Estimated savings", s.Cell(14, 1).GetString());
        Assert.Equal(600, s.Cell(14, 2).GetDouble());
    }

    [Fact]
    public void Excel_with_no_rows_says_no_data()
    {
        using var wb = Open(Export.ToExcel(Sample(empty: true), ReportSection.Riders, Header));

        Assert.Equal("No data for these filters.", wb.Worksheet("Rider performance").Cell(2, 1).GetString());
    }
}
