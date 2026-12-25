using System.Globalization;
using ClosedXML.Excel;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Core.Options;
using Microsoft.Extensions.Options;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace CODGuard.Services.Export;

/// <summary>PDF (QuestPDF, Community license) and Excel (ClosedXML) exports of a report section.</summary>
public class ExportService : IExportService
{
    private const string NoData = "No data for these filters.";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static ExportService()
    {
        // QuestPDF Community license: free for this non-commercial university project.
        QuestPDF.Settings.License = LicenseType.Community;
    }

    private readonly string _shopName;

    public ExportService(IOptions<BusinessOptions> business) => _shopName = business.Value.ShopName;

    // ------------------------------------------------------------------ PDF

    public byte[] ToPdf(ReportData data, ReportSection section, ExportHeader header)
    {
        var tables = ReportTables.For(data, section);

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(1.2f, Unit.Centimetre);
            page.DefaultTextStyle(t => t.FontSize(9));

            page.Header().PaddingBottom(8).Column(col =>
            {
                col.Item().Text(_shopName).FontSize(9).FontColor(Colors.Grey.Darken1);
                col.Item().Text(header.Title).FontSize(16).SemiBold();
                col.Item().Text("Filters: " + header.FilterSummary);
                col.Item().Text($"Generated {header.GeneratedAtLocal.ToString("dd MMM yyyy, h:mm tt", Inv)} (PKT)")
                    .FontColor(Colors.Grey.Darken1);
            });

            page.Content().Column(col =>
            {
                col.Spacing(14);
                foreach (var table in tables)
                {
                    col.Item().Column(block =>
                    {
                        block.Item().PaddingBottom(4).Text(table.Title).FontSize(11).SemiBold();
                        if (table.Rows.Count == 0)
                        {
                            block.Item().Text(NoData).Italic().FontColor(Colors.Grey.Darken1);
                            return;
                        }
                        block.Item().Table(t => PdfTable(t, table));
                    });
                }
            });

            page.Footer().AlignCenter().Text(t =>
            {
                t.Span("CODGuard · page ");
                t.CurrentPageNumber();
                t.Span(" of ");
                t.TotalPages();
            });
        })).GeneratePdf();
    }

    private static void PdfTable(TableDescriptor t, ExportTable table)
    {
        t.ColumnsDefinition(c =>
        {
            c.RelativeColumn(2.2f);
            for (var i = 1; i < table.Headers.Length; i++) c.RelativeColumn();
        });

        // Text and date columns are left-aligned (header too); numbers and percentages right-aligned.
        var left = Enumerable.Range(0, table.Headers.Length)
            .Select(i => i == 0 || table.Rows.Any(r => r[i] is string or DateOnly))
            .ToArray();

        t.Header(h =>
        {
            for (var i = 0; i < table.Headers.Length; i++)
            {
                var cell = h.Cell().Background(Colors.Grey.Lighten3).Padding(4);
                (left[i] ? cell : cell.AlignRight()).Text(table.Headers[i]).SemiBold();
            }
        });

        foreach (var row in table.Rows)
        {
            for (var i = 0; i < row.Length; i++)
            {
                var cell = t.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4);
                (left[i] ? cell : cell.AlignRight()).Text(Format(row[i]));
            }
        }
    }

    private static string Format(object? v) => v switch
    {
        null => "",
        Pct p => p.Value is double d ? d.ToString("0.#", Inv) + "%" : "–",
        Money m => "Rs " + m.Value.ToString("N0", Inv),
        int n => n.ToString("N0", Inv),
        DateOnly day => day.ToString("dd MMM yyyy", Inv),
        _ => Convert.ToString(v, Inv) ?? "",
    };

    // ------------------------------------------------------------------ Excel

    public byte[] ToExcel(ReportData data, ReportSection section, ExportHeader header)
    {
        using var wb = new XLWorkbook();

        var info = wb.Worksheets.Add("Info");
        info.Cell(1, 1).Value = header.Title;
        info.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);
        info.Cell(2, 1).Value = "Shop";
        info.Cell(2, 2).Value = _shopName;
        info.Cell(3, 1).Value = "Filters";
        info.Cell(3, 2).Value = header.FilterSummary;
        info.Cell(4, 1).Value = "Generated (PKT)";
        info.Cell(4, 2).Value = header.GeneratedAtLocal;
        info.Cell(4, 2).Style.DateFormat.Format = "dd mmm yyyy, h:mm AM/PM";
        info.Range(2, 1, 4, 1).Style.Font.SetBold();
        info.Columns().AdjustToContents();

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Info" };
        foreach (var table in ReportTables.For(data, section))
        {
            var ws = wb.Worksheets.Add(SheetName(table.Title, used));
            for (var c = 0; c < table.Headers.Length; c++)
            {
                ws.Cell(1, c + 1).Value = table.Headers[c];
            }
            var head = ws.Range(1, 1, 1, table.Headers.Length);
            head.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#E9ECEF"));
            ws.SheetView.FreezeRows(1);

            if (table.Rows.Count == 0)
            {
                ws.Cell(2, 1).Value = NoData;
                ws.Cell(2, 1).Style.Font.SetItalic();
            }

            for (var r = 0; r < table.Rows.Count; r++)
            {
                for (var c = 0; c < table.Rows[r].Length; c++)
                {
                    SetCell(ws.Cell(r + 2, c + 1), table.Rows[r][c]);
                }
            }
            ws.Columns().AdjustToContents();
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void SetCell(IXLCell cell, object? v)
    {
        switch (v)
        {
            case null:
                break;
            case Pct p:
                if (p.Value is double d)
                {
                    // Stored as a real fraction so it can be used in Excel formulas.
                    cell.Value = d / 100;
                    cell.Style.NumberFormat.Format = "0.0%";
                }
                break;
            case Money m:
                cell.Value = (double)m.Value;
                cell.Style.NumberFormat.Format = "\"Rs \"#,##0";
                break;
            case int n:
                cell.Value = n;
                break;
            case DateOnly day:
                cell.Value = day.ToDateTime(TimeOnly.MinValue);
                cell.Style.DateFormat.Format = "dd mmm yyyy";
                break;
            default:
                cell.Value = Convert.ToString(v, Inv);
                break;
        }
    }

    /// <summary>Excel sheet names: at most 31 characters, no []:*?/\ and unique.</summary>
    private static string SheetName(string title, HashSet<string> used)
    {
        var clean = new string(title.Where(ch => "[]:*?/\\".IndexOf(ch) < 0).ToArray());
        var name = clean.Length > 31 ? clean[..31] : clean;
        var n = 2;
        while (!used.Add(name))
        {
            var suffix = $" {n++}";
            name = (clean.Length + suffix.Length > 31 ? clean[..(31 - suffix.Length)] : clean) + suffix;
        }
        return name;
    }
}
