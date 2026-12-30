namespace bento_order.Models;

public class OrderCount
{
    public string MealName { get; set; } = string.Empty;
    // 飯量，見 RiceOptions（空字串 = 正常）
    public string Option { get; set; } = string.Empty;
    // 顯示用名稱，例如「A餐(飯多)」
    public string DisplayName => RiceOptions.Format(MealName, Option);
    public int Count { get; set; }
}

public class UserOrderDisplay
{
    public int UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public DateTime OrderDate { get; set; }
    public Order OrderData { get; set; } = new();
    public bool HasOrdered { get; set; }
}