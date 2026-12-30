namespace bento_order.Models;

// 飯量選項（存在 Orders 的 BentoOption / AddBentoOption 欄位）
public static class RiceOptions
{
    // 正常存成空字串，與沒有飯量功能時的訂單相同
    public const string Normal = "";
    public const string NoRice = "不要飯";
    public const string More = "飯多";
    public const string Less = "飯少";

    // 「正常」在選單上的顯示文字
    public const string NormalLabel = "正常";

    private static readonly string[] All = [Normal, NoRice, More, Less];

    // 選單項目，依顯示順序
    public static IReadOnlyList<string> Labels { get; } =
        [NormalLabel, NoRice, More, Less];

    public static bool IsValid(string option) => All.Contains(option);

    // 統計的排列順序，不認得的值排最後
    public static int SortOrder(string option)
    {
        var index = Array.IndexOf(All, option);
        return index < 0 ? All.Length : index;
    }

    // 轉成標準值：接受選單文字，以及早期訂單的「普、多、少、無」；
    // 不認得的值原樣傳回
    public static string Normalize(string? option) => option switch
    {
        null or "" or NormalLabel or "普" => Normal,
        "無" => NoRice,
        "多" => More,
        "少" => Less,
        _ => option
    };

    public static string ToLabel(string? option)
    {
        var normalized = Normalize(option);
        return normalized == Normal ? NormalLabel : normalized;
    }

    // 顯示用名稱：正常只顯示餐點，其他加上飯量，例如「A餐(飯多)」
    public static string Format(string mealName, string? option)
    {
        var normalized = Normalize(option);
        return mealName.Length == 0 || normalized == Normal
            ? mealName
            : $"{mealName}({normalized})";
    }

    public static string Format(BentoItem? item) =>
        item == null ? string.Empty : Format(item.Name, item.Option);
}
