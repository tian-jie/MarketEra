using System.Globalization;
using MarketEra.Economy.Trading;

namespace MarketEra.Api.Admin;

internal static class EconomyAdminTables
{
    internal static readonly (string Id, string Title, string Description)[] Sections =
    [
        ("settings", "生活参数", "管理身份状态晋升与宽限周期。"),
        ("catalog", "商品目录", "新增商品或修改名称、初始参考价和耐久。参考价不改变已有行情。"),
        ("recipes", "生产配方", "管理产出数量、工时、费用，以及工具与技能要求。"),
        ("inputs", "配方耗材", "按产出商品查看并管理配方中的耗材及用量。"),
        ("housing", "住房", "管理每月游戏天数；住房商品、配方、耐久和造价在商品目录与生产配方中配置。"),
        ("city", "城市需求", "管理虚拟城市的居民税收、人口倍数和采购溢价。"),
        ("city-consumption", "城市消耗", "管理居民每天消耗的商品、数量与城市库存天数。"),
    ];

    internal sealed record Row(string Key, string[] Cells, string? Parent = null);
    internal sealed record Field(string Name, string Label, string Value, bool Numeric = false,
        bool Optional = false, (string Value, string Label)[]? Options = null, bool Locked = false);
    internal sealed record Table(string[] Headers, IEnumerable<Row> Rows, string? AddLabel = null);

    internal static Table Describe(string table, LivingRules rules) => table switch
    {
        "settings" => new(["晋升周期（天）", "宽限期（天）"],
            [new("settings", Cells(rules.StatusPromotionDays, rules.StatusGraceDays))]),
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
        "city" => new(["每居民每日税（分）", "每玩家居民数", "活跃窗口（现实天）", "采购溢价上限（基点）"],
            [new("city", Cells(
                (rules.City ?? CityDemandConfig.Default).TaxFenPerResidentDay,
                (rules.City ?? CityDemandConfig.Default).ResidentsPerPlayer,
                (rules.City ?? CityDemandConfig.Default).ActivePlayerWindowDays,
                (rules.City ?? CityDemandConfig.Default).ProcurementPremiumBps))]),
        "city-consumption" => new(["商品", "模式", "每人数额", "随机间隔（天）", "库存下限（天）", "库存上限（天）"],
            rules.City?.Consumption is { } consumption
                ? consumption.Select(x => new Row(x.Item, Cells(x.Item, x.Mode == CityDemandMode.Daily ? "每日" : "随机",
                    x.AmountPerResident, x.IntervalDays, x.MinStockDays, x.MaxStockDays)))
                : [], "新增消耗规则"),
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
            case "settings": return [Number("promotion", "晋升周期（游戏天）", rules.StatusPromotionDays), Number("grace", "宽限期（游戏天）", rules.StatusGraceDays)];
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
            case "city":
                var city = rules.City ?? CityDemandConfig.Default;
                return [Number("tax", "每居民每日税（分）", city.TaxFenPerResidentDay),
                    Number("residents", "每玩家居民数", city.ResidentsPerPlayer),
                    Number("window", "活跃玩家窗口（现实天）", city.ActivePlayerWindowDays),
                    Number("premium", "采购溢价上限（基点，10000 = 100%）", city.ProcurementPremiumBps)];
            case "city-consumption":
                var rule = rules.City?.Consumption?.FirstOrDefault(r => r.Item == key);
                return [adding ? Choice("item", "商品", null, catalog) : new("item", "商品", key!, Locked: true),
                    Choice("mode", "消耗模式", rule?.Mode.ToString() ?? nameof(CityDemandMode.Daily),
                        [(nameof(CityDemandMode.Daily), "每日固定"), (nameof(CityDemandMode.Random), "随机概率")]),
                    Number("amount", "每居民每次数额", (long)(rule?.AmountPerResident ?? 1)),
                    Number("interval", "随机间隔（天，随机模式下平均每隔几天一次）", rule?.IntervalDays ?? 30),
                    Number("minDays", "库存下限（天）", rule?.MinStockDays ?? 10),
                    Number("maxDays", "库存上限（天）", rule?.MaxStockDays ?? 30)];
            default: throw Invalid("未知的配置表。");
        }
    }

    internal static LivingRules RemoveRow(string table, LivingRules rules, string key, string? parent)
    {
        if (table == "city-consumption")
        {
            _ = Editor("city-consumption", rules, key, null);
            var city = rules.City ?? CityDemandConfig.Default;
            return rules with { City = city with
            {
                Consumption = (city.Consumption ?? []).Where(rule => rule.Item != key).ToArray(),
            } };
        }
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
            case "settings": return rules with { StatusPromotionDays = Int("promotion"), StatusGraceDays = Int("grace") };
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
            case "city":
                return rules with { City = (rules.City ?? CityDemandConfig.Default) with
                {
                    TaxFenPerResidentDay = Long("tax"),
                    ResidentsPerPlayer = Int("residents"),
                    ActivePlayerWindowDays = Int("window"),
                    ProcurementPremiumBps = Int("premium"),
                } };
            case "city-consumption":
                var consumed = Get("item")!;
                var mode = Enum.Parse<CityDemandMode>(Get("mode")!);
                var demand = new CityConsumptionRule(consumed, mode, Int("amount"), Int("interval"), Int("minDays"), Int("maxDays"));
                var consumption = rules.City?.Consumption ?? CityDemandConfig.Default.Consumption!;
                return rules with { City = (rules.City ?? CityDemandConfig.Default) with
                {
                    Consumption = adding ? [.. consumption, demand]
                        : consumption.Select(r => r.Item == key ? demand : r).ToArray(),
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
