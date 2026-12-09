using System.Globalization;
using MarketEra.Economy.Trading;

namespace MarketEra.Api.Admin;

internal static class EconomyAdminTables
{
    internal static readonly (string Id, string Title, string Description)[] Sections =
    [
        ("settings", "生活参数", "管理用餐预算、频率及身份状态周期。"),
        ("catalog", "商品目录", "新增商品或修改名称、初始参考价和耐久。参考价不改变已有行情。"),
        ("recipes", "生产配方", "管理产出数量、工时、费用，以及工具与技能要求。"),
        ("inputs", "配方耗材", "按产出商品查看并管理配方中的耗材及用量。"),
        ("housing", "住房", "管理每月游戏天数；住房商品、配方、耐久和造价在商品目录与生产配方中配置。"),
    ];

    internal sealed record Row(string Key, string[] Cells, string? Parent = null);
    internal sealed record Field(string Name, string Label, string Value, bool Numeric = false,
        bool Optional = false, (string Value, string Label)[]? Options = null, bool Locked = false);
    internal sealed record Table(string[] Headers, IEnumerable<Row> Rows, string? AddLabel = null);

    internal static Table Describe(string table, LivingRules rules) => table switch
    {
        "settings" => new(["用餐预算（分）", "用餐间隔（小时）", "晋升周期（天）", "宽限期（天）"],
            [new("settings", Cells(rules.MealBudget, rules.MealEveryHours, rules.StatusPromotionDays, rules.StatusGraceDays))]),
        "catalog" => new(["商品 ID", "名称", "类别", "初始参考价（分）", "耐久（小时）", "等级"],
            rules.Catalog.Select(x => new Row(x.Id, Cells(x.Id, x.Name, KindLabel(x.Kind), x.InitialPrice, x.DurabilityHours, x.Tier))), "新增商品"),
        "recipes" => new(["产出商品", "产量", "工时", "费用（分）", "工具", "最低技能", "技能来源"],
            rules.Recipes.Select(x => new Row(x.Item, Cells(x.Item, x.Quantity, x.Hours, x.Fee, x.Tool, x.MinimumSkill, x.SkillItem))),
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
            Number("minimumSkill", "最低技能", r?.MinimumSkill ?? 0), Choice("skillItem", "技能来源", r?.SkillItem, catalog, optional: true),
        ];
        switch (table)
        {
            case "settings": return [Number("mealBudget", "用餐预算（分）", rules.MealBudget), Number("mealEveryHours", "用餐间隔（游戏小时）", rules.MealEveryHours),
                Number("promotion", "晋升周期（游戏天）", rules.StatusPromotionDays), Number("grace", "宽限期（游戏天）", rules.StatusGraceDays)];
            case "catalog":
                var item = rules.Catalog.FirstOrDefault(i => i.Id == key);
                return [new("item", "商品 ID（小写字母开头，可包含数字和连字符）", key ?? "", Locked: !adding), new("name", "商品名称", item?.Name ?? ""),
                    Choice("kind", "类别", item?.Kind.ToString() ?? nameof(LivingItemKind.Commodity),
                        Enum.GetValues<LivingItemKind>().Select(k => (k.ToString(), KindLabel(k))).ToArray(), locked: !adding),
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

    internal static LivingRules RemoveInput(LivingRules rules, string key, string parent)
    {
        _ = Editor("inputs", rules, key, parent);
        return rules with { Recipes = rules.Recipes.Select(recipe => recipe.Item == parent
            ? recipe with { Inputs = recipe.Inputs.Where(input => input.Item != key).ToArray() } : recipe).ToArray() };
    }

    internal static LivingRules Apply(string table, string? key, string? parent, IFormCollection form, LivingRules rules)
    {
        var fields = Editor(table, rules, key, parent).ToDictionary(f => f.Name);
        var adding = key is null;
        string? Get(string field)
        {
            var spec = fields[field];
            if (spec.Locked) return spec.Value;
            var values = form[field];
            // Older edit forms submitted only the quantity because the ingredient was locked.
            if (table == "inputs" && !adding && field == "item" && values.Count == 0) return spec.Value;
            if (values.Count != 1) throw Invalid($"请填写：{spec.Label}。");
            var value = values[0]?.Trim() ?? "";
            if (value.Length == 0 && spec.Optional) return null;
            if (value.Length == 0 || (spec.Options is { } options && !options.Any(o => o.Value == value)))
                throw Invalid($"请选择或填写有效的{spec.Label}。");
            return value;
        }
        int Int(string field) => int.TryParse(Get(field), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value : throw Invalid($"{fields[field].Label}必须是有效整数。");
        long Long(string field) => long.TryParse(Get(field), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value : throw Invalid($"{fields[field].Label}必须是有效整数。");
        LivingRecipe Recipe(string output, LivingIngredient[] inputs) => new(output, Int("output"), Int("hours"), Long("fee"), inputs,
            Get("tool"), Int("minimumSkill"), Get("skillItem"));
        LivingIngredient[] FirstInput() => Get("ingredient") is { } item ? [new(item, Int("inputQuantity"))] : [];
        switch (table)
        {
            case "settings": return rules with { MealBudget = Long("mealBudget"), MealEveryHours = Int("mealEveryHours"),
                StatusPromotionDays = Int("promotion"), StatusGraceDays = Int("grace") };
            case "catalog":
                var kind = Enum.Parse<LivingItemKind>(Get("kind")!);
                var durability = Int("durability");
                var item = new LivingItem(Get("item")!, Get("name")!, kind, Long("price"),
                    kind == LivingItemKind.Luxury && durability == 0 ? LivingRules.DefaultLuxuryDurabilityHours : durability, Int("tier"));
                if (!adding) return rules with { Catalog = rules.Catalog.Select(i => i.Id == key ? item : i).ToArray() };
                // Luxury items must have a valid recipe before the catalog row can go live.
                var recipes = item.Kind == LivingItemKind.Luxury || form["withRecipe"] == "1"
                    ? (LivingRecipe[])[.. rules.Recipes, Recipe(item.Id, FirstInput())] : rules.Recipes;
                return rules with { Catalog = [.. rules.Catalog, item], Recipes = recipes };
            case "recipes":
                if (adding) return rules with { Recipes = [.. rules.Recipes, Recipe(Get("item")!, FirstInput())] };
                return rules with { Recipes = rules.Recipes.Select(r => r.Item == key ? Recipe(r.Item, r.Inputs) : r).ToArray() };
            case "inputs":
                var recipe = Get("recipe");
                var ingredient = new LivingIngredient(Get("item")!, Int("quantity"));
                return rules with { Recipes = rules.Recipes.Select(r => r.Item != recipe ? r : r with
                {
                    Inputs = adding ? [.. r.Inputs, ingredient] : r.Inputs.Select(i => i.Item == key ? ingredient : i).ToArray(),
                }).ToArray() };
            case "housing":
                return rules with { Housing = (rules.Housing ?? HousingConfig.Defaults(32_500, 325_000)) with
                {
                    DaysPerMonth = Int("month"),
                } };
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
