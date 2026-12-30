namespace bento_order.Models;

public class OrderCount
{
    public string MealName { get; set; } = string.Empty;
    // 飯量，見 RiceOptions（空字串 = 正常）
    public string Option { get; set; } = string.Empty;
    public int Count { get; set; }
}

// 一種餐點的小計：Count 是所有飯量的總份數，
// RiceDetail 是其中非正常飯量的份數（例如「不要飯x1、飯多x2」），都正常時為空字串。
// 統計頁（只顯示總份數）與 LINE 訊息（含飯量）共用，確保兩邊數字一致
public record MealSubtotal(string MealName, int Count, string RiceDetail)
{
    public static List<MealSubtotal> FromStats(IEnumerable<OrderCount> stats) =>
        stats.GroupBy(s => s.MealName)
            .Select(meal => new MealSubtotal(
                meal.Key,
                meal.Sum(s => s.Count),
                string.Join("、", meal
                    .Where(s => s.Option != RiceOptions.Normal)
                    .Select(s => $"{s.Option}x{s.Count}"))))
            .ToList();
}

public class UserOrderDisplay
{
    public int UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public DateTime OrderDate { get; set; }
    public Order OrderData { get; set; } = new();
    public bool HasOrdered { get; set; }
}