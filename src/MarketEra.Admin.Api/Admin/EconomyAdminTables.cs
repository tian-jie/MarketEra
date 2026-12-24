using System.Globalization;
using MarketEra.Economy.Trading;

namespace MarketEra.Api.Admin;

internal static class EconomyAdminTables
{
    internal static readonly (string Id, string Title, string Description)[] Sections =
    [
        ("catalog", "商品目录", "新增商品或修改名称、初始参考价和耐久。参考价不改变已有行情。"),
        ("recipes", "生产配方", "管理产出数量、工时、费用，以及工具要求。"),
        ("inputs", "配方耗材", "按产出商品查看并管理配方中的耗材及用量。"),
        ("housing", "住房", "管理每月游戏天数；住房商品、配方、耐久和造价在商品目录与生产配方中配置。"),
    ];

    internal sealed record Row(string Key, string[] Cells, string? Parent = null);
    internal sealed record Field(string Name, string Label, string Value, bool Numeric = false,
        bool Optional = false, (string Value, string Label)[]? Options = null, bool Locked = false);
    internal sealed record Table(string[] Headers, IEnumerable<Row> Rows, string? AddLabel = null);

    internal static Table Describe(string table, LivingRules rules) => table switch
    {
        "catalog" => new(["商品 ID", "名称", "类别", "初始参考价（分）", "耐久（小时）", "等级"],
            rules.Catalog.Select(x => new Row(x.Id, Cells(x.Id, x.Name, KindLabel(x.Kind), x.InitialPrice, x.DurabilityHours, x.Tier))), "新增商品"),
        "recipes" => new(["产出商品", "产量", "工时", "费用（分）", "工具", "工具耐久消耗（小时）"],
            rules.Recipes.Select(x => new Row(x.Item, Cells(x.Item, x.Quantity, x.Hours, x.Fee, x.Tool, x.ToolHours))),
            rules.Catalog.Any(x => rules.Recipes.All(r => r.Item != x.Id)) ? "新增配方" : null),
        "inputs" => new(["配方", "耗材", "用量"], rules.Recipes.SelectMany(x => x.Inputs.Select(i =>
            new Row(i.Item, Cells(x.Item, i.Item, i.Quantity), x.Item))), "新增耗材"),
        "housing" => new(["每月（天）"],
            rules.Housing is { } h ? [new("housing", Cells(h.DaysPerMonth))] : [],
            rules.Housing is null ? "启用住房" : null),
        _ => throw Invalid("未知的配置表。"),
    };

    internal static Field[] Editor(string table, LivingRules rules, string? key, string? parent)
    {
        var adding = key is null;
        var model = Describe(table, rules);
        if (adding ? model.AddLabel is null : !model.Rows.Any(r => r.Key == key && r.Parent == parent))
            throw Invalid("该记录不存在，或此表不能新增记录。");
        if (table == "inputs" && adding && parent is not null && !rules.Recipes.Any(r => r.Item == parent))
            throw Invalid("该商品没有生产配方。");
        var catalog = rules.Catalog.Select(i => (i.Id, $"{i.Name} · {i.Id}")).ToArray();
        var tools = rules.Catalog.Where(i => i.Kind == LivingItemKind.Tool).Select(i => (i.Id, $"{i.Name} · {i.Id}")).ToArray();
        Field[] RecipeFields(LivingRecipe? r) =>
        [
            Number("output", "产出数量", r?.Quantity ?? 1), Number("hours", "工时（游戏小时）", r?.Hours ?? 1),
            Number("fee", "生产费用（分）", r?.Fee ?? 0), Choice("tool", "所需工具", r?.Tool, tools, optional: true),
            new("toolHours", "每批工具耐久小时（留空则需要单件工具承担全部工时）",
                r?.ToolHours?.ToString(CultureInfo.InvariantCulture) ?? "", Numeric: true, Optional: true),
        ];
        switch (table)
        {
            case "catalog":
                var item = rules.Catalog.FirstOrDefault(i => i.Id == key);
                return [new("item", "商品 ID（小写字母开头，可包含数字和连字符）", key ?? "", Locked: !adding), new("name", "商品名称", item?.Name ?? ""),
                    Choice("kind", "类别", item?.Kind.ToString() ?? nameof(LivingItemKind.Commodity),
                        Enum.GetValues<LivingItemKind>()
                            .Where(k => !adding || rules.Housing is not null || k is not (LivingItemKind.Housing or LivingItemKind.Tool))
                            .Select(k => (k.ToString(), KindLabel(k))).ToArray(), locked: !adding),
                    Number("price", "初始参考价（分）", item?.InitialPrice ?? 100), Number("durability", "耐久（游戏小时；奢侈品填 0 使用默认值）", item?.DurabilityHours ?? 0),
                    Number("tier", "等级（食物、衣服和住房填 1 或 2；其余填 0）", item?.Tier ?? 0, locked: !adding),
                    .. (adding ? (Field[])[.. RecipeFields(null), Choice("ingredient", "首项耗材（其他耗材在配方耗材表添加）", null, catalog, optional: true),
                        Number("inputQuantity", "首项耗材数量", 1)] : [])];
            case "recipes":
                var outputs = catalog.Where(i => rules.Recipes.All(r => r.Item != i.Id)).ToArray();
                return [adding ? Choice("item", "产出商品", null, outputs) : new("item", "产出商品", key!, Locked: true),
                    .. RecipeFields(rules.Recipes.FirstOrDefault(r => r.Item == key)),
                    .. (adding ? (Field[])[Choice("ingredient", "首项耗材", null, catalog, optional: true), Number("inputQuantity", "首项耗材数量", 1)] : [])];
            case "inputs":
                return [adding ? Choice("recipe", "所属配方", parent, rules.Recipes.Select(r => catalog.Single(i => i.Id == r.Item)).ToArray(), locked: parent is not null)
                        : new("recipe", "所属配方", parent!, Locked: true),
                    Choice("item", "耗材商品", key, catalog),
                    Number("quantity", "用量", adding ? 1 : rules.Recipes.Single(r => r.Item == parent).Inputs.Single(i => i.Item == key).Quantity)];
            case "housing":
                var h = rules.Housing ?? HousingConfig.Defaults(32_500, 325_000);
                return [Number("month", "每月（游戏天）", h.DaysPerMonth)];
            default: throw Invalid("未知的配置表。");
        }
    }

    private static string[] Cells(params object?[] values) => values.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "").ToArray();
    private static Field Number(string name, string label, long value, bool locked = false) =>
        new(name, label, value.ToString(CultureInfo.InvariantCulture), Numeric: true, Locked: locked);
    private static Field Choice(string name, string label, string? value, (string, string)[] options, bool optional = false, bool locked = false) =>
        new(name, label, value ?? "", Optional: optional, Options: options, Locked: locked);
    private static string KindLabel(LivingItemKind kind) => kind switch
    {
        LivingItemKind.Raw => "原料", LivingItemKind.Food => "食物", LivingItemKind.Tool => "工具", LivingItemKind.Clothing => "衣服",
        LivingItemKind.Commodity => "商品", LivingItemKind.Luxury => "奢侈品", LivingItemKind.Housing => "住房", _ => kind.ToString(),
    };
    private static TradingException Invalid(string message) => new("invalid_admin_row", message);
}
