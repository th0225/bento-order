namespace bento_order.Models;

public class BentoItem
{
    // 餐點種類(A, B, 素)
    public string Name { get; set; } = string.Empty;
    // 飯量，見 RiceOptions（空字串 = 正常）
    public string Option { get; set; } = string.Empty;
}