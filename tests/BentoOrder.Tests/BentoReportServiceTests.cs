using bento_order.Models;
using bento_order.Services;

namespace BentoOrder.Tests;

public class BentoReportServiceTests
{
    private static readonly DateTime Date = new(2026, 12, 30);

    [Fact]
    public void 統計訊息_每種餐點一行_附小計與飯量()
    {
        var message = BentoReportService.BuildReportMessage("午餐統計", Date,
        [
            new() { MealName = "A餐", Count = 5 },
            new() { MealName = "A餐", Option = RiceOptions.NoRice, Count = 1 },
            new() { MealName = "A餐", Option = RiceOptions.More, Count = 2 },
            new() { MealName = "B餐", Count = 3 },
            new() { MealName = "素食", Option = RiceOptions.Less, Count = 1 }
        ]);

        Assert.Equal(
            "午餐統計 (12/30): \n" +
            "A餐x8（不要飯x1、飯多x2）\n" +
            "B餐x3\n" +
            "素食x1（飯少x1）\n" +
            "----------------\n" +
            "總計: 12 份", message);
    }

    [Fact]
    public void 統計訊息_沒有訂單()
    {
        var message = BentoReportService.BuildReportMessage("午餐統計", Date, []);

        Assert.Contains("今日無人訂餐", message);
        Assert.EndsWith("總計: 0 份", message);
    }
}
