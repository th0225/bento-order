namespace bento_order.Models;

// 結算週期：上月 26 日～當月 25 日，以結束日所在的年月命名（例如 12 月 = 11/26～12/25）
public record SettlementPeriod(int Year, int Month)
{
    public const int EndDay = 25;

    public DateTime End => new(Year, Month, EndDay);
    public DateTime Start => End.AddMonths(-1).AddDays(1);

    public static SettlementPeriod Of(DateTime month) =>
        new(month.Year, month.Month);

    // 某一天所屬的週期；過了 25 日就是下一期
    public static SettlementPeriod Current(DateTime today) =>
        Of(today.Day > EndDay
            ? new DateTime(today.Year, today.Month, 1).AddMonths(1)
            : today);

    // 最近一個已經結束的週期
    public static SettlementPeriod LastClosed(DateTime today) =>
        Of(Current(today).End.AddMonths(-1));
}
