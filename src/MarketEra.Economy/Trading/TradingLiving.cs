namespace MarketEra.Economy.Trading;

public sealed partial class TradingWorld
{
    private const int LivingBotCount = 100;
    private LivingRules? _livingRules;
    private long _lastBatchId;
    private long _lastAssetId;
    private Dictionary<string, LivingItem> _livingItems = new(StringComparer.Ordinal);
    private Dictionary<string, LivingRecipe> _livingRecipes = new(StringComparer.Ordinal);

    public TradingWorld(LivingRules rules)
    {
        SetLivingRules(rules);
        _markets = _livingRules!.Catalog.Select(NewLivingMarket).ToArray();
        _bots = Enumerable.Range(0, LivingBotCount).Select(index =>
        {
            var bot = new Account(10_000 + index % 10 * 2_000) { BotIndex = index };
            InitializeLiving(bot);
            foreach (var raw in _livingRules.Catalog.Where(item => item.Kind == LivingItemKind.Raw))
                if ((index + raw.Id.Length) % 3 == 0) CreditBatch(bot, raw.Id, 2, "startup", [], 0);
            if (index % 5 == 0)
                CreditBatch(bot, "farm-tool", 1, "startup", [], _livingItems["farm-tool"].DurabilityHours);
            return bot;
        }).ToArray();
    }

    public LivingRules? LivingRules => _livingRules?.Copy();

    public void UpdateLivingRules(LivingRules rules)
    {
        RequireLiving();
        if (rules is null) throw LivingError("invalid_living_rules", "Living rules are required.");
        rules = UpgradeLegacyLuxuryDurability(rules);
        rules.Validate(allowLegacyBatchOutput: true);
        foreach (var recipe in rules.Recipes.Where(recipe => recipe.Quantity > 100))
            if (!_livingRecipes.TryGetValue(recipe.Item, out var previous) || previous.Quantity != recipe.Quantity)
                throw LivingError("invalid_living_rules", "A batch may produce at most 100 items.");
        var catalog = rules.Catalog.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var recipes = rules.Recipes.Select(recipe => recipe.Item).ToHashSet(StringComparer.Ordinal);
        if (_livingItems.Values.Any(item => !catalog.TryGetValue(item.Id, out var next) ||
                next.Kind != item.Kind || next.Tier != item.Tier) || _livingRecipes.Keys.Any(item => !recipes.Contains(item)) ||
            (_housing is not null && rules.Housing is null))
            throw LivingError("invalid_living_rules", "Published items and recipes cannot be removed; item kind and tier cannot change.");
        var added = rules.Catalog.Where(item => !_livingItems.ContainsKey(item.Id)).Select(NewLivingMarket).ToArray();
        SetLivingRules(rules, allowLegacyBatchOutput: true);
        _markets = [.. _markets, .. added];
    }

    public LivingView GetLiving(Guid playerId)
    {
        RequireLiving();
        var account = GetPlayer(playerId);
        var life = account.Living!;
        var rules = _livingRules!.Copy();
        var status = life.Status;
        return new(Hour, account.Cash, account.AvailableCash, rules.Catalog, rules.Recipes,
            rules.Catalog.Select(item => new LivingInventory(item.Id,
                account.Holdings.GetValueOrDefault(item.Id).Quantity, AvailableUnits(account, item.Id))).ToArray(),
            life.Batches.Values.SelectMany(batches => batches).Select(CopyBatch).OrderBy(batch => batch.Id).ToArray(),
            CopyJob(life.Job), life.Assets.Values.OrderBy(asset => asset.Id).Select(CopyAsset).ToArray(), life.EquippedClothingId,
            LivingAccounts().SelectMany(owner => owner.Living!.Assets.Values.Where(asset => asset.AskingPrice is not null)
                .Select(asset => new LivingListing(CopyAsset(asset), owner.PlayerId, owner.BotIndex))).OrderBy(listing => listing.Asset.Id).ToArray(),
            Skills(life), status, (LivingBatchInput[])life.LastMealBatches.Clone(), new(rules.MealBudget, rules.MealEveryHours),
            HousesFor(playerId), HousingPlans(rules), playerId, life.LastLuxuryUse,
            life.ActiveWork, life.WorkQueue.ToArray(), life.WorkFailures.ToArray(), life.OmittedWorkFailures);
    }

    public LivingView ActLiving(Guid playerId, string action, string? item, string? reference, int quantity, long? limitPrice)
    {
        RequireLiving();
        var account = GetPlayer(playerId);
        if (quantity <= 0) throw LivingError("invalid_input", "Quantity must be positive.");
        if (action is not ("produce" or "craft") && quantity != 1)
            throw LivingError("invalid_input", "This action requires quantity one.");
        switch (action)
        {
            case "produce":
            case "craft":
                if (item is null || !_livingRecipes.TryGetValue(item, out var recipe) ||
                    (_livingItems[item].Kind == LivingItemKind.Raw) != (action == "produce"))
                    throw LivingError("invalid_input", "Choose a raw item to produce or a manufactured item to craft.");
                EnqueueWork(account, recipe, quantity);
                break;
            case "cancel-work":
                CancelWork(account, reference);
                break;
            case "clear-work-failures":
                account.Living!.WorkFailures.Clear();
                account.Living.OmittedWorkFailures = 0;
                break;
            case "equip": EquipClothing(account, item, reference); break;
            case "unequip": SetClothing(account, null); break;
            case "eat":
                if (item is null || !_livingItems.TryGetValue(item, out var food) || food.Kind != LivingItemKind.Food || food.Tier < 2)
                    throw LivingError("invalid_input", "Use a higher-tier food for a bonus meal; basic rations are eaten automatically.");
                EatBonus(account, food);
                break;
            case "use-luxury":
                if (item is null || !_livingItems.TryGetValue(item, out var luxury) || luxury.Kind != LivingItemKind.Luxury)
                    throw LivingError("invalid_input", "Choose a luxury item to use.");
                UseLuxury(account, luxury.Id);
                break;
            case "stop-luxury": StopLuxury(account); break;
            case "list-used":
            case "unlist-used":
            case "buy-used":
                ActOnUsedAsset(account, action, ReadAssetId(reference), limitPrice);
                break;
            case "build-house":
            case "repair-house":
            case "list-house":
            case "unlist-house":
            case "buy-house":
            case "rent-house":
                ActOnHouse(playerId, action, item, reference, limitPrice);
                break;
            default: throw LivingError("invalid_input", "Unknown living action.");
        }
        return GetLiving(playerId);
    }

    private static TradingException LivingError(string code, string message) => new(code, message);

    private void RequireLiving()
    {
        if (_livingRules is null) throw LivingError("living_disabled", "This world does not have the living economy enabled.");
    }

    private void SetLivingRules(LivingRules rules, bool allowLegacyBatchOutput = false)
    {
        if (rules is null) throw LivingError("invalid_living_rules", "Living rules are required.");
        rules = UpgradeLegacyLuxuryDurability(rules);
        rules.Validate(allowLegacyBatchOutput);
        var housing = CreateHousing(rules, _housing?.Capture());
        _livingRules = rules.Copy();
        _housing = housing;
        _livingItems = _livingRules.Catalog.ToDictionary(item => item.Id, StringComparer.Ordinal);
        _livingRecipes = _livingRules.Recipes.ToDictionary(recipe => recipe.Item, StringComparer.Ordinal);
    }

    private static LivingRules UpgradeLegacyLuxuryDurability(LivingRules rules)
    {
        if (rules.Catalog is null || rules.Recipes is null) return rules;
        rules = rules with { Catalog = rules.Catalog.Select(item =>
            item is { Kind: LivingItemKind.Luxury, DurabilityHours: 0 }
                ? item with { DurabilityHours = LivingRules.DefaultLuxuryDurabilityHours } : item).ToArray() };
        if (rules.Housing is not { } housing || rules.Catalog.Any(item => item is { Kind: LivingItemKind.Housing })) return rules;
        const string plain = "house-plain", luxury = "house-luxury";
        if (rules.Catalog.Any(item => item?.Id is plain or luxury))
            throw LivingError("invalid_living_rules", "Cannot migrate housing because a housing product ID is already in use.");
        if (housing.Plain.Recipe.DesignLifetimeDays > int.MaxValue / 24 ||
            housing.Luxury.Recipe.DesignLifetimeDays > int.MaxValue / 24 ||
            housing.Plain.Recipe.ConstructionDays > int.MaxValue / 24 ||
            housing.Luxury.Recipe.ConstructionDays > int.MaxValue / 24)
            throw LivingError("invalid_living_rules", "Cannot migrate housing whose duration exceeds the supported game hours.");
        LivingItem Product(string id, string name, int tier, HousingPlan plan) =>
            new(id, name, LivingItemKind.Housing, plan.BaselineCostFen, checked(plan.Recipe.DesignLifetimeDays * 24), tier);
        LivingRecipe Recipe(string id, HousingPlan plan) => new(id, 1, checked(plan.Recipe.ConstructionDays * 24), 0,
            new[] { new LivingIngredient("wood", plan.Recipe.Materials.Wood), new("iron", plan.Recipe.Materials.Iron),
                new("cloth", plan.Recipe.Materials.Cloth) }.Where(input => input.Quantity > 0).ToArray());
        return rules with { Catalog = [.. rules.Catalog, Product(plain, "普通木屋", 1, housing.Plain),
                Product(luxury, "豪华大房子", 2, housing.Luxury)],
            Recipes = [.. rules.Recipes, Recipe(plain, housing.Plain), Recipe(luxury, housing.Luxury)] };
    }

    private Market NewLivingMarket(LivingItem item) => new(new TradingMarketSnapshot(
        item.Id, item.InitialPrice, 0, 0, 0, []), Hour);

    private IEnumerable<Account> LivingAccounts() => _players.Values.Concat(_bots);

    private void InitializeLiving(Account account)
    {
        // Align the first meal to a trading hour, then preserve the configured cadence.
        var due = NextContinuousHour(checked(Hour + _livingRules!.MealEveryHours));
        account.Living = new(new(55, 0, 0, 0, 1, 0, 0, 0, 0, due, null, null));
    }

    private LivingSnapshot? CaptureLiving() => _livingRules is null ? null : new(_livingRules.Copy(),
        _players.Select(player => new LivingPlayerSnapshot(player.Key, CaptureLivingAccount(player.Value.Living!))).ToArray(),
        _bots.Select(bot => CaptureLivingAccount(bot.Living!)).ToArray(), _lastBatchId, _lastAssetId, _housing?.Capture());

    private void RestoreLiving(LivingSnapshot snapshot)
    {
        SetLivingRules(snapshot.Rules, allowLegacyBatchOutput: true);
        _housing = CreateHousing(_livingRules!, snapshot.Housing);
        _lastBatchId = snapshot.LastBatchId;
        _lastAssetId = snapshot.LastAssetId;
        foreach (var player in snapshot.Players) RestoreLivingAccount(_players[player.PlayerId], player.State);
        for (var i = 0; i < _bots.Length; i++) RestoreLivingAccount(_bots[i], snapshot.Bots[i]);
    }

    private static LivingAccountSnapshot CaptureLivingAccount(LivingAccount life) => new(
        life.Batches.Values.SelectMany(batches => batches).Select(CopyBatch).ToArray(), CopyJob(life.Job),
        life.Assets.Values.Select(CopyAsset).ToArray(), life.EquippedClothingId, Skills(life), life.Status, life.BonusFoodTier,
        (LivingBatchInput[])life.LastMealBatches.Clone(), life.LastLuxuryUse, life.ActiveWork,
        life.WorkQueue.ToArray(), life.LastWorkId, life.WorkFailures.ToArray(), life.OmittedWorkFailures);

    private static void RestoreLivingAccount(Account account, LivingAccountSnapshot snapshot)
    {
        var life = new LivingAccount(snapshot.Status)
        {
            Job = CopyJob(snapshot.Job), EquippedClothingId = snapshot.EquippedClothingId,
            BonusFoodTier = snapshot.BonusFoodTier, LastMealBatches = snapshot.LastMealBatches?.ToArray() ?? [],
            LastLuxuryUse = snapshot.LastLuxuryUse, ActiveWork = snapshot.ActiveWork,
            LastWorkId = snapshot.LastWorkId, OmittedWorkFailures = snapshot.OmittedWorkFailures
        };
        account.Living = life;
        life.WorkQueue.AddRange(snapshot.WorkQueue ?? []);
        life.WorkFailures.AddRange(snapshot.WorkFailures ?? []);
        foreach (var batch in snapshot.Batches) AddBatch(account, CopyBatch(batch));
        foreach (var asset in snapshot.Assets) life.Assets.Add(asset.Id, CopyAsset(asset));
        foreach (var skill in snapshot.Skills) life.Skills.Add(skill.Item, skill.Level);
    }

    private static LivingBatch CopyBatch(LivingBatch batch) => batch with { Inputs = (LivingBatchInput[])batch.Inputs.Clone() };
    private static LivingAsset CopyAsset(LivingAsset asset) => asset with
        { OriginalBatch = asset.OriginalBatch is { } batch ? CopyBatch(batch) : null };
    private static LivingJob? CopyJob(LivingJob? job) => job is null ? null : job with
    {
        Inputs = (LivingBatchInput[])job.Inputs.Clone(),
        HousingRecipe = job.HousingRecipe is { } recipe ? recipe with { Inputs = (LivingIngredient[])recipe.Inputs.Clone() } : null,
    };
    private static TradingFill CopyFill(TradingFill fill) => fill.Batches is null ? fill : fill with { Batches = (LivingBatchInput[])fill.Batches.Clone() };
    private static LivingSkill[] Skills(LivingAccount life) => life.Skills.OrderBy(entry => entry.Key, StringComparer.Ordinal)
        .Select(entry => new LivingSkill(entry.Key, entry.Value)).ToArray();

    private static int AvailableUnits(Account account, string item) =>
        account.Holdings.GetValueOrDefault(item).Quantity - account.ReservedSells.GetValueOrDefault(item);

    private static int PendingOutput(Account account, string item) =>
        account.Living?.Job is { } job && job.Item == item ? job.Quantity : 0;

    private void CreditBatch(Account owner, string item, int quantity, string origin, LivingBatchInput[] inputs, int durability)
    {
        var held = owner.Holdings.GetValueOrDefault(item).Quantity;
        // Production inputs are tracked as batches, not valued as an estimated acquisition cost.
        owner.Holdings[item] = (checked(held + quantity), null);
        AddBatch(owner, new(checked(++_lastBatchId), item, quantity, Hour,
            origin == "production" ? owner.PlayerId : null, origin == "production" ? owner.BotIndex : null,
            origin, inputs, durability));
    }

    private static void AddBatch(Account owner, LivingBatch batch)
    {
        var inventory = owner.Living!.Batches;
        if (!inventory.TryGetValue(batch.Item, out var batches)) inventory.Add(batch.Item, batches = new());
        // Adjacent slices of the same production batch can be recombined without changing FIFO order.
        if (batches.Last is { } last && last.Value.Id == batch.Id)
            last.Value = last.Value with { Quantity = checked(last.Value.Quantity + batch.Quantity) };
        else batches.AddLast(batch);
    }

    private static LivingBatch[] TakeBatches(Account owner, string item, int quantity, bool latest = false)
    {
        var inventory = owner.Living!.Batches;
        var batches = inventory[item];
        var taken = new List<LivingBatch>();
        while (quantity != 0)
        {
            var node = (latest ? batches.Last : batches.First)!;
            var measured = Math.Min(quantity, node.Value.Quantity);
            taken.Add(node.Value with { Quantity = measured });
            if (measured == node.Value.Quantity) batches.Remove(node);
            else node.Value = node.Value with { Quantity = node.Value.Quantity - measured };
            quantity -= measured;
        }
        if (batches.Count == 0) inventory.Remove(item);
        return taken.ToArray();
    }

    private static LivingBatchInput[] BatchInputs(IEnumerable<LivingBatch> batches) => batches.Select(BatchInput).ToArray();

    private static LivingBatchInput BatchInput(LivingBatch batch) => new(batch.Id, batch.Item, batch.Quantity,
        batch.ProducerId, batch.ProducerBotIndex, batch.ProducedHour, batch.Origin);

    private static LivingBatch[] UseUnits(Account account, string item, int quantity, bool latest = false)
    {
        var (held, basis) = account.Holdings[item];
        var remaining = held - quantity;
        if (remaining == 0) account.Holdings.Remove(item);
        else account.Holdings[item] = (remaining, basis is { } cost ? ProportionalCost(cost, remaining, held) : null);
        return TakeBatches(account, item, quantity, latest);
    }

    private sealed class LivingAccount(LivingStatus status)
    {
        public Dictionary<string, LinkedList<LivingBatch>> Batches { get; } = new(StringComparer.Ordinal);
        public Dictionary<long, LivingAsset> Assets { get; } = new();
        public Dictionary<string, int> Skills { get; } = new(StringComparer.Ordinal);
        public LivingJob? Job { get; set; }
        public LivingWork? ActiveWork { get; set; }
        public List<LivingWork> WorkQueue { get; } = [];
        public List<LivingWorkFailure> WorkFailures { get; } = [];
        public int LastWorkId { get; set; }
        public long OmittedWorkFailures { get; set; }
        public long? EquippedClothingId { get; set; }
        public int BonusFoodTier { get; set; }
        public LivingBatchInput[] LastMealBatches { get; set; } = [];
        public LivingLuxuryUse? LastLuxuryUse { get; set; }
        public LivingStatus Status { get; set; } = status;
    }
}
