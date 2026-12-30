using bento_order.Models;
using bento_order.Services;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;

namespace BentoOrder.Tests;

public class BentoRegisterServiceTests : IDisposable
{
    private static readonly SettlementPeriod Period = new(2026, 11);

    private readonly string _root = Directory.CreateTempSubdirectory("bento-register-").FullName;
    private readonly TestDb _db = new();
    private readonly BentoDbService _dbService;
    private readonly BentoRegisterService _register;

    public BentoRegisterServiceTests()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DataDirectory"] = Path.Combine(_root, "data")
            })
            .Build();
        _dbService = _db.CreateService();
        _register = new BentoRegisterService(
            new AppPaths(config, new FakeEnv(_root)), _dbService);
    }

    public void Dispose()
    {
        _db.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private void AddOrder(int userId, DateTime date, string meal, string second = "")
    {
        using var db = _db.CreateDbContext();
        db.Orders.Add(new Order
        {
            UserId = userId,
            OrderDate = date,
            BentoItem = new BentoItem { Name = meal },
            AdditionalBentoItem = new BentoItem { Name = second }
        });
        db.SaveChanges();
    }

    private XLWorkbook Open(int year = 2026) => new(_register.GetPath(year)!);

    [Theory]
    [InlineData("2026-12-25", 2026, 12, 2026, 11)]
    [InlineData("2026-12-26", 2027, 1, 2026, 12)]
    [InlineData("2027-01-25", 2027, 1, 2026, 12)]
    [InlineData("2027-01-31", 2027, 2, 2027, 1)]
    public void 結算週期_26日換到下一期(string today, int year, int month,
        int closedYear, int closedMonth)
    {
        var date = DateTime.Parse(today);
        Assert.Equal(new SettlementPeriod(year, month), SettlementPeriod.Current(date));
        Assert.Equal(new SettlementPeriod(closedYear, closedMonth),
            SettlementPeriod.LastClosed(date));
    }

    [Fact]
    public void 結算週期_一月從去年12月26日開始()
    {
        var period = new SettlementPeriod(2027, 1);
        Assert.Equal(new DateTime(2026, 12, 26), period.Start);
        Assert.Equal(new DateTime(2027, 1, 25), period.End);
    }

    [Fact]
    public async Task 產生登記表_份數與金額正確_不含期間外的訂單()
    {
        AddOrder(1, Period.Start, "A餐", "素食");
        AddOrder(2, Period.Start, "A餐");
        AddOrder(3, Period.Start, "");
        AddOrder(1, Period.End, "A餐");
        AddOrder(1, Period.Start.AddDays(-1), "A餐");
        AddOrder(1, Period.End.AddDays(1), "A餐");

        await _register.GenerateAsync(Period);

        using var workbook = Open();
        var sheet = workbook.Worksheet("2026-35路新技術11月便當");
        Assert.Equal("11月-35路廠", sheet.Cell("A1").GetString());
        Assert.Equal("廠商名稱: 周媽媽", sheet.Cell("C1").GetString());
        // 10/26～11/25 共 31 天：第 5～35 列，合計在第 36 列（與原本的登記表相同）
        Assert.Equal(Period.Start, sheet.Cell("A5").GetDateTime());
        Assert.Equal(Period.End, sheet.Cell("A35").GetDateTime());
        Assert.Equal(3, sheet.Cell("C5").GetDouble());
        Assert.Equal("-", sheet.Cell("C6").GetString());
        Assert.Equal(1, sheet.Cell("C35").GetDouble());
        Assert.Equal("SUM(C5:C35)", sheet.Cell("C36").FormulaA1);
        Assert.Equal(4, sheet.Cell("C36").Value.GetNumber());
        Assert.Equal("C39*80", sheet.Cell("C40").FormulaA1);
        Assert.Equal(320, sheet.Cell("C40").Value.GetNumber());
        Assert.Equal(4, sheet.Cell("C43").Value.GetNumber());
        Assert.Equal(320, sheet.Cell("C44").Value.GetNumber());
    }

    [Fact]
    public async Task 重新產生_只取代該月_其他月份的廠商與單價不變()
    {
        await _register.GenerateAsync(Period);
        await _dbService.SaveConfigAsync(new SystemConfig
            { Key = ConfigKeys.RegisterVendor, Value = "新廠商" });
        await _dbService.SaveConfigAsync(new SystemConfig
            { Key = ConfigKeys.RegisterLunchPrice, Value = "90" });

        await _register.GenerateAsync(new SettlementPeriod(2026, 10));
        await _register.GenerateAsync(new SettlementPeriod(2026, 10));

        using var workbook = Open();
        Assert.Equal(["2026-35路新技術10月便當", "2026-35路新技術11月便當"],
            workbook.Worksheets.Select(s => s.Name));
        Assert.Equal("廠商名稱: 新廠商", workbook.Worksheet(1).Cell("C1").GetString());
        // 10 月（9/26～10/25）30 天，比 11 月少一列
        Assert.Equal("C38*90", workbook.Worksheet(1).Cell("C39").FormulaA1);
        Assert.Equal("廠商名稱: 周媽媽", workbook.Worksheet(2).Cell("C1").GetString());
        Assert.Equal("C39*80", workbook.Worksheet(2).Cell("C40").FormulaA1);
        Assert.Single(_register.List());
    }

    [Fact]
    public async Task 週末與鎖定的平日用紅字()
    {
        // 2026/10/26 是星期一
        await _dbService.SaveLockedDateAsync(new LockedDate
            { Date = Period.Start, IsLocked = true, Note = "補假" });

        await _register.GenerateAsync(Period);

        using var workbook = Open();
        var sheet = workbook.Worksheet(1);
        Assert.Equal(XLColor.Red, sheet.Cell("B5").Style.Font.FontColor);
        Assert.NotEqual(XLColor.Red, sheet.Cell("B6").Style.Font.FontColor);
        Assert.Equal(XLColor.Red, sheet.Cell("B10").Style.Font.FontColor);
    }

    [Fact]
    public async Task 是否已產生()
    {
        Assert.False(await _register.ExistsAsync(Period));
        await _register.GenerateAsync(Period);
        Assert.True(await _register.ExistsAsync(Period));
        Assert.False(await _register.ExistsAsync(new SettlementPeriod(2026, 10)));
    }

    [Fact]
    public async Task 尚未結束的週期_拒絕產生()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _register.GenerateAsync(SettlementPeriod.Current(AppTime.Today)));
        Assert.Empty(_register.List());
    }

    [Theory]
    [InlineData("80", true)]
    [InlineData("0", false)]
    [InlineData("-5", false)]
    [InlineData("80.5", false)]
    [InlineData("", false)]
    public void 單價必須是正整數(string text, bool expected)
    {
        Assert.Equal(expected, BentoRegisterService.TryParsePrice(text, out _));
    }

    private sealed class FakeEnv(string root) : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = Path.Combine(root, "wwwroot");
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ApplicationName { get; set; } = "test";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = root;
        public string EnvironmentName { get; set; } = "Test";
    }
}
