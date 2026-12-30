using System.Globalization;
using bento_order.Models;
using ClosedXML.Excel;

namespace bento_order.Services;

// 便當登記表（Excel）：每年一個檔案，每個結算週期（SettlementPeriod）一張工作表，
// 版面沿用公司原本手動填寫的登記表。
// 每月 26 日由 BentoRegisterBackgroundService 加入剛結束的週期，也可在 /admin/stats 重新產生。
// 重新產生只會取代該週期的工作表，其他月份維持原樣（各月的廠商與單價可能不同）。
public class BentoRegisterService
{
    public const string DefaultVendor = "周媽媽";
    public const int DefaultLunchPrice = 80;
    // 系統沒有加班便當的訂單，「加班」欄留空供人工填寫，只保留單價公式
    private const int OvertimePrice = 70;

    private const int FirstDayRow = 5;
    private const string FilePrefix = "35路廠(新技術)便當登記表";
    private const string DateFormat = "yyyy/m/d;@";
    private const string FontName = "新細明體";

    private static readonly XLColor HeaderColor = XLColor.Yellow;
    private static readonly XLColor TotalColor = XLColor.FromHtml("#F8CBAD");
    private static readonly XLColor SummaryColor = XLColor.FromHtml("#A9D08E");

    // 避免排程與手動產生同時寫入同一個檔案
    private static readonly SemaphoreSlim Lock = new(1, 1);

    public record RegisterFile(int Year, string Name, DateTime UpdatedAt);

    private readonly AppPaths _appPaths;
    private readonly BentoDbService _dbService;

    public BentoRegisterService(AppPaths appPaths, BentoDbService dbService)
    {
        _appPaths = appPaths;
        _dbService = dbService;
    }

    public static string FileName(int year) => $"{FilePrefix}{year}.xlsx";

    public static string SheetName(SettlementPeriod period) =>
        $"{period.Year}-35路新技術{period.Month}月便當";

    // 現有的登記表（新到舊）
    public List<RegisterFile> List()
    {
        if (!Directory.Exists(_appPaths.RegisterDirectory))
        {
            return [];
        }

        return Directory.GetFiles(_appPaths.RegisterDirectory, FilePrefix + "*.xlsx")
            .Select(path => int.TryParse(
                Path.GetFileNameWithoutExtension(path)[FilePrefix.Length..],
                NumberStyles.None, CultureInfo.InvariantCulture, out var year)
                ? new RegisterFile(year, Path.GetFileName(path),
                    AppTime.FromUtc(File.GetLastWriteTimeUtc(path)))
                : null)
            .OfType<RegisterFile>()
            .OrderByDescending(f => f.Year)
            .ToList();
    }

    // 登記表的完整路徑，不存在時回傳 null
    public string? GetPath(int year)
    {
        var path = PathOf(year);
        return File.Exists(path) ? path : null;
    }

    // 這個週期的工作表是否已經產生
    public async Task<bool> ExistsAsync(SettlementPeriod period)
    {
        await Lock.WaitAsync();
        try
        {
            var path = GetPath(period.Year);
            if (path == null)
            {
                return false;
            }

            using var workbook = new XLWorkbook(path);
            return workbook.Worksheets.Contains(SheetName(period));
        }
        finally
        {
            Lock.Release();
        }
    }

    // 產生（或取代）一個週期的工作表。只接受已經結束的週期，避免把未完成的數量當成結算結果
    public async Task GenerateAsync(SettlementPeriod period)
    {
        if (period.End >= AppTime.Today)
        {
            throw new InvalidOperationException(
                $"{period.Year} 年 {period.Month} 月的週期尚未結束（{period.End:yyyy/MM/dd} 截止）。");
        }

        var counts = await _dbService.GetDailyMealCountsAsync(
            period.Start, period.End);
        var holidays = await _dbService.GetLockedDaysAsync(
            period.Start, period.End);
        var vendor = await _dbService.GetConfigValueAsync(
            ConfigKeys.RegisterVendor);
        var price = await _dbService.GetConfigValueAsync(
            ConfigKeys.RegisterLunchPrice);

        await Lock.WaitAsync();
        try
        {
            Directory.CreateDirectory(_appPaths.RegisterDirectory);
            var path = PathOf(period.Year);
            using var workbook = File.Exists(path)
                ? new XLWorkbook(path)
                : new XLWorkbook();

            var name = SheetName(period);
            if (workbook.Worksheets.Contains(name))
            {
                workbook.Worksheets.Delete(name);
            }

            // 依月份排序插入
            var position = 1 + Enumerable.Range(1, period.Month - 1).Count(m =>
                workbook.Worksheets.Contains(
                    SheetName(new SettlementPeriod(period.Year, m))));
            var sheet = workbook.Worksheets.Add(name, position);

            FillSheet(sheet, period, counts, holidays,
                vendor.Length > 0 ? vendor : DefaultVendor,
                TryParsePrice(price, out var value) ? value : DefaultLunchPrice);
            sheet.SetTabActive();

            // 先寫暫存檔再取代，中途失敗時不會損壞原檔
            var temp = path + ".tmp";
            try
            {
                await using (var stream = File.Create(temp))
                {
                    workbook.SaveAs(stream, new SaveOptions
                    {
                        EvaluateFormulasBeforeSaving = true
                    });
                }
                File.Move(temp, path, overwrite: true);
            }
            finally
            {
                File.Delete(temp);
            }
        }
        finally
        {
            Lock.Release();
        }
    }

    public static bool TryParsePrice(string? text, out int price) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture,
            out price) && price > 0;

    private string PathOf(int year) =>
        Path.Combine(_appPaths.RegisterDirectory, FileName(year));

    private static void FillSheet(IXLWorksheet sheet, SettlementPeriod period,
        IReadOnlyDictionary<DateTime, int> counts, IReadOnlySet<DateTime> holidays,
        string vendor, int lunchPrice)
    {
        sheet.Style.Font.FontName = FontName;
        sheet.Style.Font.FontSize = 12;
        sheet.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        // 原登記表的欄寬 × 8/7：原檔以 12 級字為單位，ClosedXML 的預設字型是 11 級
        sheet.Column("A").Width = 15.1;
        sheet.Column("B").Width = 15.3;
        sheet.Column("C").Width = 20.6;
        sheet.Column("D").Width = 10.1;
        sheet.Column("E").Width = 12.9;
        sheet.Column("F").Width = 10.1;

        // --- 標題 ---
        sheet.Range("A1:B1").Merge();
        sheet.Cell("A1").Value = $"{period.Month}月-35路廠";
        sheet.Cell("A1").Style.Font.FontName = "Arial Black";
        sheet.Cell("A1").Style.Font.FontSize = 14;
        Center(sheet.Range("A1:B1"));
        sheet.Cell("C1").Value = $"廠商名稱: {vendor}";
        sheet.Range("A1:C1").Style.Font.SetBold().Font.SetFontColor(XLColor.Red);

        foreach (var (range, text) in new[]
        {
            ("A2:A4", "日期"), ("B2:B4", "星期"),
            ("C2:C3", "新技術"), ("E2:E3", "新技術"),
            ("C4:C4", "午餐"), ("E4:E4", "加班")
        })
        {
            var header = sheet.Range(range);
            if (header.RowCount() > 1)
            {
                header.Merge();
            }
            header.FirstCell().Value = text;
            header.Style.Font.Bold = true;
            Center(header);
            Box(header);
        }
        sheet.Cell("C4").Style.Fill.BackgroundColor = HeaderColor;
        sheet.Cell("E4").Style.Fill.BackgroundColor = HeaderColor;

        // --- 每一天 ---
        var row = FirstDayRow;
        for (var day = period.Start; day <= period.End; day = day.AddDays(1), row++)
        {
            sheet.Cell(row, "A").Value = day;
            sheet.Cell(row, "A").Style.NumberFormat.Format = DateFormat;
            sheet.Cell(row, "B").FormulaA1 = $"A{row}";
            sheet.Cell(row, "B").Style.NumberFormat.Format = "[$-404]aaa;@";
            Center(sheet.Range(row, 2, row, 2));
            sheet.Range(row, 1, row, 2).Style.Font.Bold = true;

            // 沒有人訂餐的日子（週末、假日）與原本的登記表一樣填「-」
            var count = counts.GetValueOrDefault(day);
            sheet.Cell(row, "C").Value = count > 0 ? count : "-";
            sheet.Cell(row, "C").Style.Alignment.Horizontal =
                XLAlignmentHorizontalValues.Right;

            // 週末與鎖定的日子（國定假日）用紅字
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ||
                holidays.Contains(day))
            {
                sheet.Range(row, 2, row, 3).Style.Font.FontColor = XLColor.Red;
            }
        }

        var lastDayRow = row - 1;
        foreach (var column in new[] { "A", "B", "C", "E" })
        {
            var days = sheet.Range($"{column}{FirstDayRow}:{column}{lastDayRow}");
            Box(days);
            days.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        }

        // --- 合計 ---
        var total = lastDayRow + 1;
        sheet.Cell(total, "A").Value = "部門帳";
        sheet.Cell(total, "C").FormulaA1 = $"SUM(C{FirstDayRow}:C{lastDayRow})";
        sheet.Cell(total, "E").FormulaA1 = $"SUM(E{FirstDayRow}:E{lastDayRow})";
        Center(sheet.Range(total, 1, total, 1));
        foreach (var range in new[] { $"A{total}:B{total}", $"C{total}", $"E{total}" })
        {
            Block(sheet.Range(range), TotalColor);
        }

        // --- 當月小計 ---
        var subtotal = total + 3;
        SummaryLabel(sheet, subtotal, "新技術\n當月小計");
        SummaryRow(sheet, subtotal, "B", "當月小記", "C", $"C{total}", SummaryColor);
        SummaryRow(sheet, subtotal + 1, "B", "當月金額", "C",
            $"C{subtotal}*{lunchPrice}", SummaryColor);
        SummaryRow(sheet, subtotal, "E", "當月小記", "F", $"E{total}", TotalColor);
        SummaryRow(sheet, subtotal + 1, "E", "當月金額", "F",
            $"F{subtotal}*{OvertimePrice}", TotalColor);

        // --- 當月總計 ---
        var grand = subtotal + 4;
        SummaryLabel(sheet, grand, "新技術\n當月總計");
        SummaryRow(sheet, grand, "B", "當月總數", "C",
            $"C{subtotal}+F{subtotal}", SummaryColor);
        SummaryRow(sheet, grand + 1, "B", "當月總額", "C",
            $"C{subtotal + 1}+F{subtotal + 1}", SummaryColor);

        // --- 列高與列印 ---
        sheet.Row(1).Height = 21.75;
        sheet.Rows(2, 3).Height = 15;
        sheet.Row(4).Height = 16.95;
        sheet.Rows(FirstDayRow, lastDayRow).Height = 18.15;
        sheet.Row(total).Height = 16.95;
        sheet.Rows(subtotal, subtotal + 1).Height = 20.1;
        sheet.Rows(grand, grand + 1).Height = 20.1;

        sheet.PageSetup.PaperSize = XLPaperSize.A4Paper;
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.Scale = 86;
        sheet.PageSetup.Margins.SetLeft(0).SetRight(0).SetTop(0.2).SetBottom(0);
        sheet.PageSetup.PrintAreas.Add($"A1:C{total}");
    }

    private static void SummaryLabel(IXLWorksheet sheet, int row, string text)
    {
        var label = sheet.Range(row, 1, row + 1, 1).Merge();
        label.FirstCell().Value = text;
        label.Style.Alignment.WrapText = true;
        Center(label);
        Block(label, SummaryColor);
    }

    private static void SummaryRow(IXLWorksheet sheet, int row,
        string labelColumn, string label, string valueColumn, string formula,
        XLColor color)
    {
        sheet.Cell(row, labelColumn).Value = label;
        sheet.Cell(row, valueColumn).FormulaA1 = formula;
        Center(sheet.Range($"{labelColumn}{row}"));
        Block(sheet.Range($"{labelColumn}{row}"), color);
        Block(sheet.Range($"{valueColumn}{row}"), color);
    }

    private static void Block(IXLRange range, XLColor color)
    {
        range.Style.Font.Bold = true;
        range.Style.Fill.BackgroundColor = color;
        Box(range);
    }

    private static void Box(IXLRange range) =>
        range.Style.Border.OutsideBorder = XLBorderStyleValues.Medium;

    private static void Center(IXLRange range) =>
        range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
}
