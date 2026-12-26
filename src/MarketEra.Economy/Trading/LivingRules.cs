namespace MarketEra.Economy.Trading;

public enum LivingItemKind { Raw, Food, Tool, Clothing, Commodity, Luxury, Housing }

public sealed record LivingItem(string Id, string Name, LivingItemKind Kind, long InitialPrice,
    int DurabilityHours = 0, int Tier = 0);
public sealed record LivingIngredient(string Item, int Quantity);
public sealed record LivingRecipe(string Item, int Quantity, int Hours, long Fee, LivingIngredient[] Inputs,
    string? Tool = null, int? ToolHours = null);

// Money is in fen; durations are game hours.
public sealed record LivingRules(LivingItem[] Catalog, LivingRecipe[] Recipes, HousingConfig? Housing = null)
{
    public const int DefaultLuxuryDurabilityHours = 3_250 * 24;
    internal const int DefaultClothingDurabilityHours = 240;

    public static LivingRules Default => new(
        [new("grain", "粮食", LivingItemKind.Raw, 100), new("wood", "木料", LivingItemKind.Raw, 125),
         new("cloth", "布匹", LivingItemKind.Raw, 125), new("iron", "铁料", LivingItemKind.Raw, 250),
         new("ration", "基础口粮", LivingItemKind.Food, 3_100, Tier: 1),
         new("fine-ration", "高级口粮", LivingItemKind.Food, 33_050, Tier: 2),
         new("farm-tool", "农具", LivingItemKind.Tool, 5_400, 100),
         new("work-tool", "工具", LivingItemKind.Tool, 5_400, 100),
         new("clothes", "普通衣服", LivingItemKind.Clothing, 30_808, DefaultClothingDurabilityHours, 1),
         new("fine-clothes", "华丽衣服", LivingItemKind.Clothing, 116_116, DefaultClothingDurabilityHours, 2),
         new("jewelry", "首饰", LivingItemKind.Luxury, 148_100, DefaultLuxuryDurabilityHours),
         new("decoration", "装饰品", LivingItemKind.Luxury, 174_516, DefaultLuxuryDurabilityHours),
         new("fine-furnishing", "精致家具", LivingItemKind.Luxury, 401_048, DefaultLuxuryDurabilityHours)],
        [new("grain", 5, 1, 0, []), new("wood", 4, 1, 0, []), new("cloth", 4, 1, 0, []),
         new("iron", 2, 1, 0, []), new("ration", 1, 2, 500, [new("grain", 12)], "farm-tool", ToolHours: 2),
         new("fine-ration", 1, 6, 5_000, [new("ration", 6)], "farm-tool", ToolHours: 6),
         new("farm-tool", 1, 4, 1_000, [new("iron", 4), new("wood", 8)]),
         new("work-tool", 1, 4, 1_000, [new("wood", 6), new("iron", 5)]),
         new("clothes", 1, 12, 10_000, [new("cloth", 36), new("iron", 10), new("ration", 2)], "work-tool", ToolHours: 2),
         new("fine-clothes", 1, 24, 50_000, [new("wood", 10), new("cloth", 70), new("iron", 30), new("ration", 4)], "work-tool", ToolHours: 4),
         new("jewelry", 1, 24, 50_000, [new("wood", 30), new("cloth", 10), new("iron", 30), new("ration", 4), new("clothes", 24)], "work-tool", ToolHours: 4),
         new("decoration", 1, 24, 70_000, [new("wood", 30), new("cloth", 30), new("iron", 40), new("ration", 4), new("clothes", 24)], "work-tool", ToolHours: 4),
         new("fine-furnishing", 1, 72, 100_000, [new("wood", 120), new("cloth", 100), new("iron", 50), new("ration", 12), new("clothes", 72), new("decoration", 2)], "work-tool", ToolHours: 12)]);

    public static LivingRules DefaultWithHousing
    {
        get
        {
            var rules = Default;
            var plain = new LivingItem("house-plain", "普通木屋", LivingItemKind.Housing, 5_428_480, 3_650 * 24, 1);
            var luxury = new LivingItem("house-luxury", "豪华大房子", LivingItemKind.Housing, 16_285_440, 7_300 * 24, 2);
            var plainRecipe = new LivingRecipe(plain.Id, 1, 720, 1_000_000,
                [new("wood", 1_200), new("cloth", 800), new("iron", 800), new("ration", 120)], "work-tool", ToolHours: 120);
            var luxuryRecipe = new LivingRecipe(luxury.Id, 1, 2_160, 3_000_000,
                [new("wood", 3_600), new("cloth", 2_400), new("iron", 2_400), new("ration", 360)], "work-tool", ToolHours: 360);
            return rules with
            {
                Catalog = [.. rules.Catalog, plain, luxury],
                Recipes = [.. rules.Recipes, plainRecipe, luxuryRecipe],
                Housing = new(Plan(plain, plainRecipe), Plan(luxury, luxuryRecipe)),
            };
        }
    }

    private static HousingPlan Plan(LivingItem item, LivingRecipe recipe)
    {
        var design = HousingRules.ProductRecipe(item, recipe);
        return new(new(design.Materials, design.ConstructionDays, design.DesignLifetimeDays), item.InitialPrice);
    }

    public void Validate() => Validate(allowLegacyBatchOutput: false);

    internal void Validate(bool allowLegacyBatchOutput)
    {
        static void Invalid(string message) => throw new TradingException("invalid_living_rules", message);
        if (Catalog is null || Recipes is null)
            Invalid("Catalog and recipes are required.");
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
        // New default products must not invalidate catalogs already published by an older world.
        var originalItems = defaults.Catalog.Where(item => item.Kind != LivingItemKind.Luxury &&
            (item.Id != "work-tool" || items.ContainsKey(item.Id))).ToArray();
        foreach (var required in originalItems)
            if (!items.TryGetValue(required.Id, out var item) || item.Kind != required.Kind || item.Tier != required.Tier)
                Invalid($"The required item '{required.Id}' must keep its kind and tier.");

        var outputs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var recipe in Recipes!)
        {
            if (recipe is null || recipe.Item is null || !items.TryGetValue(recipe.Item, out var item) ||
                !outputs.Add(recipe.Item) || recipe.Quantity <= 0 || recipe.Hours <= 0 || recipe.Fee < 0 ||
                recipe.Inputs is null)
                throw new TradingException("invalid_living_rules", "Invalid or duplicate recipe.");
            if (recipe.Quantity > 100 && !allowLegacyBatchOutput)
                Invalid("A batch may produce at most 100 items.");
            if (item.Kind == LivingItemKind.Raw &&
                (recipe.Fee != 0 || recipe.Inputs.Length != 0 || recipe.Tool is not null || recipe.ToolHours is not null))
                Invalid("Raw production cannot have fees, inputs or tools.");
            if (item.Kind == LivingItemKind.Luxury && recipe.Inputs.Length == 0)
                Invalid("A luxury recipe must require materials.");
            if (item.Kind == LivingItemKind.Housing && Housing is null)
                Invalid("Housing requires enabled housing.");
            if (item.Kind == LivingItemKind.Housing && recipe.Quantity != 1)
                Invalid("A housing batch must produce exactly one house.");
            if (recipe.ToolHours is <= 0 || (recipe.ToolHours is not null && recipe.Tool is null))
                Invalid("Explicit tool wear requires a tool and positive durability hours.");
            if (recipe.Tool is { } tool && (!items.TryGetValue(tool, out var toolItem) ||
                toolItem.Kind != LivingItemKind.Tool || tool == recipe.Item ||
                (recipe.ToolHours is null && toolItem.DurabilityHours < recipe.Hours)))
                Invalid("Choose a tool distinct from the output; a single-tool recipe needs one tool that lasts the job duration.");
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

        var reachable = new HashSet<string>(StringComparer.Ordinal);
        var pending = Recipes!.ToList();
        while (pending.RemoveAll(recipe =>
            (recipe.Tool is null || reachable.Contains(recipe.Tool)) &&
            recipe.Inputs.All(input => reachable.Contains(input.Item)) && reachable.Add(recipe.Item)) > 0) { }
        if (pending.Count != 0) Invalid("Every recipe must have a production path to its ingredients and tools.");
    }

    internal LivingRules Copy() => this with
    {
        Catalog = (LivingItem[])Catalog.Clone(),
        Recipes = Recipes.Select(recipe => recipe with { Inputs = (LivingIngredient[])recipe.Inputs.Clone() }).ToArray()
    };

    private static bool ValidId(string? id) => id is { Length: > 0 and <= 64 } &&
        id[0] is >= 'a' and <= 'z' && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');
}
