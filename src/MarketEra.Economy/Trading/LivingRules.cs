namespace MarketEra.Economy.Trading;

public enum LivingItemKind { Raw, Food, Tool, Clothing, Commodity, Luxury, Housing }

public sealed record LivingItem(string Id, string Name, LivingItemKind Kind, long InitialPrice,
    int DurabilityHours = 0, int Tier = 0);
public sealed record LivingIngredient(string Item, int Quantity);
public sealed record LivingRecipe(string Item, int Quantity, int Hours, long Fee, LivingIngredient[] Inputs,
    string? Tool = null, int MinimumSkill = 0, string? SkillItem = null);

// Money is in fen; durations are game hours.
public sealed record LivingRules(LivingItem[] Catalog, LivingRecipe[] Recipes,
    int StatusPromotionDays = 3, int StatusGraceDays = 3, HousingConfig? Housing = null,
    CityDemandConfig? City = null)
{
    public const int DefaultLuxuryDurabilityHours = 3_250 * 24;

    public static LivingRules Default => new(
        [new("grain", "粮食", LivingItemKind.Raw, 100), new("wood", "木料", LivingItemKind.Raw, 200),
         new("cloth", "布匹", LivingItemKind.Raw, 500), new("iron", "铁料", LivingItemKind.Raw, 1_000),
         new("ration", "基础口粮", LivingItemKind.Food, 800, Tier: 1),
         new("fine-ration", "高级口粮", LivingItemKind.Food, 9_500, Tier: 2),
         new("farm-tool", "农具", LivingItemKind.Tool, 2_500, 100),
         new("clothes", "普通衣服", LivingItemKind.Clothing, 2_200, 100, 1),
         new("fine-clothes", "华丽衣服", LivingItemKind.Clothing, 13_600, 100, 2),
         new("jewelry", "首饰", LivingItemKind.Luxury, 8_000, DefaultLuxuryDurabilityHours),
         new("decoration", "装饰品", LivingItemKind.Luxury, 6_000, DefaultLuxuryDurabilityHours),
         new("fine-furnishing", "精致家具", LivingItemKind.Luxury, 10_000, DefaultLuxuryDurabilityHours)],
        [new("grain", 8, 1, 0, []), new("wood", 6, 1, 0, []), new("cloth", 4, 1, 0, []),
         new("iron", 3, 1, 0, []), new("ration", 1, 1, 500, [new("grain", 2)], "farm-tool"),
         new("fine-ration", 1, 2, 5_000, [new("ration", 5)], MinimumSkill: 1, SkillItem: "ration"),
         new("farm-tool", 1, 2, 1_000, [new("iron", 1), new("wood", 1)]),
         new("clothes", 1, 1, 1_000, [new("cloth", 2)]),
         new("fine-clothes", 1, 2, 10_000, [new("cloth", 5), new("iron", 1)], MinimumSkill: 1, SkillItem: "clothes"),
         new("jewelry", 1, 3, 4_000, [new("iron", 3), new("cloth", 1)], MinimumSkill: 1, SkillItem: "farm-tool"),
         new("decoration", 1, 2, 3_000, [new("wood", 3), new("cloth", 3)], MinimumSkill: 1, SkillItem: "clothes"),
         new("fine-furnishing", 1, 4, 5_000, [new("wood", 8), new("iron", 2), new("cloth", 2)], MinimumSkill: 1, SkillItem: "farm-tool")])
    {
        City = CityDemandConfig.Default,
    };

    public void Validate() => Validate(allowLegacyBatchOutput: false);

    internal void Validate(bool allowLegacyBatchOutput)
    {
        static void Invalid(string message) => throw new TradingException("invalid_living_rules", message);
        if (Catalog is null || Recipes is null || StatusPromotionDays <= 0 || StatusGraceDays <= 0)
            Invalid("Catalog, recipes and valid living parameters are required.");
        if (Housing is { } housing)
        {
            try { _ = new HousingRules(housing, _ => false); }
            catch (ArgumentException) { Invalid("Invalid housing configuration."); }
            // Rule edits can change the baseline cost while older houses retain their original design lifetime.
            if ((Int128)Math.Max(housing.Plain.BaselineCostFen, housing.Luxury.BaselineCostFen) * 2 * housing.DaysPerMonth > long.MaxValue)
                Invalid("Housing rent exceeds the supported cash range.");
        }
        var items = new Dictionary<string, LivingItem>(StringComparer.Ordinal);
        foreach (var item in Catalog!)
        {
            if (item is null || !ValidId(item.Id) || string.IsNullOrWhiteSpace(item.Name) || item.InitialPrice <= 0 ||
                !Enum.IsDefined(item.Kind) || item.Tier is < 0 or > 2 || item.DurabilityHours < 0 ||
                (item.DurabilityHours > 0) != (item.Kind is LivingItemKind.Tool or LivingItemKind.Clothing or LivingItemKind.Luxury or LivingItemKind.Housing) ||
                (item.Tier > 0) != (item.Kind is LivingItemKind.Food or LivingItemKind.Clothing or LivingItemKind.Housing) ||
                !items.TryAdd(item.Id, item))
                Invalid("Invalid or duplicate catalog item.");
            if (item is { Kind: LivingItemKind.Housing } && Housing is { } config &&
                (Int128)item.InitialPrice * 2 * config.DaysPerMonth * 24 > long.MaxValue)
                Invalid("Housing rent exceeds the supported cash range.");
            if (item is { Kind: LivingItemKind.Housing } && Housing is null)
                Invalid("Housing products require enabled housing.");
        }
        var defaults = Default;
        // New default luxuries must not invalidate catalogs already published by an older world.
        var originalItems = defaults.Catalog.Where(item => item.Kind != LivingItemKind.Luxury).ToArray();
        foreach (var required in originalItems)
            if (!items.TryGetValue(required.Id, out var item) || item.Kind != required.Kind || item.Tier != required.Tier)
                Invalid($"The required item '{required.Id}' must keep its kind and tier.");

        var outputs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var recipe in Recipes!)
        {
            if (recipe is null || recipe.Item is null || !items.TryGetValue(recipe.Item, out var item) ||
                !outputs.Add(recipe.Item) || recipe.Quantity <= 0 || recipe.Hours <= 0 || recipe.Fee < 0 ||
                recipe.MinimumSkill < 0 || recipe.Inputs is null)
                throw new TradingException("invalid_living_rules", "Invalid or duplicate recipe.");
            if (recipe.Quantity > 100 && !allowLegacyBatchOutput)
                Invalid("A batch may produce at most 100 items.");
            if (item.Kind == LivingItemKind.Raw &&
                (recipe.Fee != 0 || recipe.MinimumSkill != 0 || recipe.Inputs.Length != 0 || recipe.Tool is not null || recipe.SkillItem is not null))
                Invalid("Raw production cannot have fees, inputs, skill requirements or tools.");
            if (item.Kind == LivingItemKind.Luxury && (recipe.MinimumSkill == 0 || recipe.Inputs.Length == 0))
                Invalid("A luxury recipe must require a learned skill and materials.");
            if (item.Kind == LivingItemKind.Housing && Housing is null)
                Invalid("Housing requires enabled housing.");
            if (item.Kind == LivingItemKind.Housing && recipe.Quantity != 1)
                Invalid("A housing batch must produce exactly one house.");
            if (recipe.SkillItem is { } skill && (recipe.MinimumSkill == 0 || !items.ContainsKey(skill) || skill == recipe.Item))
                Invalid("Choose a distinct, known skill predecessor and a positive minimum skill level.");
            if (recipe.Tool is { } tool && (!items.TryGetValue(tool, out var toolItem) ||
                toolItem.Kind != LivingItemKind.Tool || toolItem.DurabilityHours < recipe.Hours || tool == recipe.Item))
                Invalid("The required tool must be different from the output and last for the job duration.");
            var inputs = new HashSet<string>(StringComparer.Ordinal);
            foreach (var input in recipe.Inputs)
                if (input is null || input.Item is null || (input.Item == recipe.Item || input.Item == recipe.Tool) ||
                    !items.TryGetValue(input.Item, out var ingredient) || ingredient.Kind == LivingItemKind.Housing ||
                    input.Quantity <= 0 || !inputs.Add(input.Item))
                    Invalid("Recipe inputs must be distinct, known, non-housing items with positive quantities.");
        }
        foreach (var item in items.Values.Where(item => item.Kind == LivingItemKind.Luxury ||
                     originalItems.Any(original => original.Id == item.Id)))
            if (!outputs.Contains(item.Id)) Invalid($"Missing required recipe '{item.Id}'.");
        if (City is { } city)
        {
            try { city.Validate(); }
            catch (TradingException error) { Invalid(error.Message); }
            foreach (var rule in city.Consumption!)
                if (!items.TryGetValue(rule.Item, out var consumed) || consumed.Kind is LivingItemKind.Housing)
                    Invalid($"City consumption must reference a known non-housing item '{rule.Item}'.");
        }

        // Every recipe needs a path from ungated production, including a path to gain each skill.
        var reachable = new HashSet<string>(StringComparer.Ordinal);
        var pending = Recipes!.ToList();
        while (pending.RemoveAll(recipe =>
            (recipe.MinimumSkill == 0 || reachable.Contains(SkillFor(recipe))) &&
            (recipe.Tool is null || reachable.Contains(recipe.Tool)) &&
            recipe.Inputs.All(input => reachable.Contains(input.Item)) && reachable.Add(recipe.Item)) > 0) { }
        if (pending.Count != 0) Invalid("Every recipe must have an ungated path to its ingredients, tools and skills.");
    }

    internal static string SkillFor(LivingRecipe recipe) => recipe.SkillItem ?? (recipe.Item switch
    {
        "fine-ration" => "ration", "fine-clothes" => "clothes", _ => recipe.Item
    });

    internal LivingRules Copy() => this with
    {
        Catalog = (LivingItem[])Catalog.Clone(),
        Recipes = Recipes.Select(recipe => recipe with { Inputs = (LivingIngredient[])recipe.Inputs.Clone() }).ToArray(),
        City = City is null ? null : City with
        {
            Consumption = City.Consumption?.Select(rule => rule).ToArray()
        }
    };

    private static bool ValidId(string? id) => id is { Length: > 0 and <= 64 } &&
        id[0] is >= 'a' and <= 'z' && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');
}
