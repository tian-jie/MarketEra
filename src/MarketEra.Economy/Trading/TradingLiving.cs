namespace MarketEra.Economy.Trading;

public sealed partial class TradingWorld
{
    private const int CityBotCount = 160;
    private const int DefaultResidentRatioTenThousandths = 10_000;
    private int _botTarget = CityBotCount;
    private int _residentRatioTenThousandths = DefaultResidentRatioTenThousandths;
    private const int StandaloneBotCount = 100;
    private LivingRules _livingRules = null!;
    private long _lastBatchId;
    private long _lastAssetId;
    private Dictionary<string, LivingItem> _livingItems = new(StringComparer.Ordinal);
    private Dictionary<string, LivingRecipe> _livingRecipes = new(StringComparer.Ordinal);

    public TradingWorld(LivingRules rules) : this(rules, cityLaunch: false) { }

    private TradingWorld(LivingRules rules, bool cityLaunch)
    {
        SetLivingRules(rules);
        _markets = _livingRules.Catalog.Select(NewLivingMarket).ToArray();
        _bots = Enumerable.Range(0, cityLaunch ? CityBotCount : StandaloneBotCount)
            .Select(index => CreateLivingBot(index, cityLaunch)).ToArray();
    }

    public bool ExpandCityBots() => AlignBotsToTarget();

    private bool AlignBotsToTarget()
    {
        if (_city is null) return false;
        var changed = false;
        if (_bots.Length < _botTarget)
        {
            var recruits = Enumerable.Range(_bots.Length, _botTarget - _bots.Length)
                .Select(index => CreateLivingBot(index, cityLaunch: true));
            _bots = [.. _bots, .. recruits];
            changed = true;
        }
        for (var index = 0; index < _bots.Length; index++)
        {
            var dormant = index >= _botTarget;
            var life = _bots[index].Living!;
            if (life.Dormant == dormant) continue;
            if (dormant)
                foreach (var order in _bots[index].Orders.Values.ToArray()) Cancel(order);
            life.Dormant = dormant;
            changed = true;
        }
        return changed;
    }

    private Account CreateLivingBot(int index, bool cityLaunch)
    {
        var bot = new Account(cityLaunch ? 300_000 : 10_000 + index % 10 * 2_000) { BotIndex = index };
        InitializeLiving(bot);
        foreach (var raw in _livingRules.Catalog.Where(item => item.Kind == LivingItemKind.Raw))
            if ((index + raw.Id.Length) % 3 == 0) CreditBatch(bot, raw.Id, 2, "startup", [], 0);
        if (index % 5 == 0)
            CreditBatch(bot, "farm-tool", 1, "startup", [], _livingItems["farm-tool"].DurabilityHours);
        return bot;
    }

    public LivingRules LivingRules => _livingRules.Copy();

    public void UpdateLivingRules(LivingRules rules)
    {
        if (rules is null) throw LivingError("invalid_living_rules", "Living rules are required.");
        rules = UpgradeLegacyLuxuryDurability(rules);
        rules.Validate(allowLegacyBatchOutput: true);
        foreach (var recipe in rules.Recipes.Where(recipe => recipe.Quantity > 100))
            if (!_livingRecipes.TryGetValue(recipe.Item, out var previous) || previous.Quantity != recipe.Quantity)
                throw LivingError("invalid_living_rules", "A batch may produce at most 100 items.");
        var catalog = rules.Catalog.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var recipes = rules.Recipes.Select(recipe => recipe.Item).ToHashSet(StringComparer.Ordinal);
        if (_city is not null && (rules.Housing is not null || rules.Catalog.Any(item =>
                item.Kind == LivingItemKind.Housing || (item.Kind == LivingItemKind.Tool && item.Id is not ("farm-tool" or "work-tool")))))
            throw LivingError("invalid_living_rules", "This release only supports farm tools and work tools as unique assets; housing is disabled.");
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
        var account = GetPlayer(playerId);
        var life = account.Living!;
        var rules = _livingRules.Copy();
        return new(Hour, account.Cash, account.AvailableCash, rules.Catalog, rules.Recipes,
            rules.Catalog.Select(item => new LivingInventory(item.Id,
                account.Holdings.GetValueOrDefault(item.Id).Quantity, AvailableUnits(account, item.Id))).ToArray(),
            life.Batches.Values.SelectMany(batches => batches).Select(CopyBatch).OrderBy(batch => batch.Id).ToArray(),
            CopyJob(life.Job), life.Assets.Values.OrderBy(asset => asset.Id).ToArray(),
            LivingAccounts().SelectMany(owner => owner.Living!.Assets.Values.Where(asset => asset.AskingPrice is not null)
                .Select(asset => new LivingListing(asset, owner.PlayerId, owner.BotIndex))).OrderBy(listing => listing.Asset.Id).ToArray(),
            HousesFor(playerId), HousingPlans(rules), playerId,
            life.ActiveWork, life.WorkQueue.ToArray(), life.WorkFailures.ToArray(), life.OmittedWorkFailures);
    }

    public LivingView ActLiving(Guid playerId, string action, string? item, string? reference, int quantity, long? limitPrice)
    {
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
        account.Living = new();
    }

    private LivingSnapshot CaptureLiving() => new(_livingRules.Copy(),
        _players.Select(player => new LivingPlayerSnapshot(player.Key, CaptureLivingAccount(player.Value.Living!))).ToArray(),
        _bots.Select(bot => CaptureLivingAccount(bot.Living!)).ToArray(), _lastBatchId, _lastAssetId, _housing?.Capture(), _city, _cityOpening, _botTarget, _residentRatioTenThousandths);

    private void RestoreLiving(LivingSnapshot snapshot)
    {
        SetLivingRules(snapshot.Rules, allowLegacyBatchOutput: true);
        _housing = CreateHousing(_livingRules, snapshot.Housing);
        _city = snapshot.City;
        _cityOpening = snapshot.CityOpening;
        _botTarget = snapshot.BotTarget;
        _residentRatioTenThousandths = snapshot.ResidentRatioTenThousandths;
        _lastBatchId = snapshot.LastBatchId;
        _lastAssetId = snapshot.LastAssetId;
        foreach (var player in snapshot.Players) RestoreLivingAccount(_players[player.PlayerId], player.State);
        for (var i = 0; i < _bots.Length; i++) RestoreLivingAccount(_bots[i], snapshot.Bots[i]);
    }

    private static LivingAccountSnapshot CaptureLivingAccount(LivingAccount life) => new(
        life.Batches.Values.SelectMany(batches => batches).Select(CopyBatch).ToArray(), CopyJob(life.Job),
        life.Assets.Values.ToArray(), life.LegacySkills?.ToArray(), life.ActiveWork,
        life.WorkQueue.ToArray(), life.LastWorkId, life.WorkFailures.ToArray(), life.OmittedWorkFailures,
        life.BotProductionTarget, life.BotFunding,
        life.BotQuoteStreaks.Select(entry => new BotQuoteStreak(entry.Key, entry.Value)).ToArray(),
        life.BotFundingIdleHours, life.BotFundingStockMark, life.Dormant);

    private static void RestoreLivingAccount(Account account, LivingAccountSnapshot snapshot)
    {
        var life = new LivingAccount
        {
            Job = CopyJob(snapshot.Job), LegacySkills = snapshot.Skills?.ToArray(), ActiveWork = snapshot.ActiveWork,
            LastWorkId = snapshot.LastWorkId, OmittedWorkFailures = snapshot.OmittedWorkFailures,
            BotProductionTarget = snapshot.BotProductionTarget, BotFunding = snapshot.BotFunding,
            BotFundingIdleHours = snapshot.BotFundingIdleHours, BotFundingStockMark = snapshot.BotFundingStockMark,
            Dormant = snapshot.Dormant
        };
        account.Living = life;
        life.WorkQueue.AddRange(snapshot.WorkQueue ?? []);
        life.WorkFailures.AddRange(snapshot.WorkFailures ?? []);
        foreach (var streak in snapshot.BotQuoteStreaks ?? []) life.BotQuoteStreaks.Add(streak.Item, streak.Hours);
        foreach (var batch in snapshot.Batches) AddBatch(account, CopyBatch(batch));
        foreach (var asset in snapshot.Assets) life.Assets.Add(asset.Id, asset);
    }

    private static LivingBatch CopyBatch(LivingBatch batch) => batch with { Inputs = (LivingBatchInput[])batch.Inputs.Clone() };
    private static LivingJob? CopyJob(LivingJob? job) => job is null ? null : job with
    {
        Inputs = (LivingBatchInput[])job.Inputs.Clone(),
        HousingRecipe = job.HousingRecipe is { } recipe ? recipe with { Inputs = (LivingIngredient[])recipe.Inputs.Clone() } : null,
    };
    private static TradingFill CopyFill(TradingFill fill) => fill.Batches is null ? fill : fill with { Batches = (LivingBatchInput[])fill.Batches.Clone() };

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

    private static LivingBatch[] TakeBatches(Account owner, string item, int quantity)
    {
        var inventory = owner.Living!.Batches;
        var batches = inventory[item];
        var taken = new List<LivingBatch>();
        while (quantity != 0)
        {
            var node = batches.First!;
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

    private static LivingBatch[] UseUnits(Account account, string item, int quantity)
    {
        var (held, basis) = account.Holdings[item];
        var remaining = held - quantity;
        if (remaining == 0) account.Holdings.Remove(item);
        else account.Holdings[item] = (remaining, basis is { } cost ? ProportionalCost(cost, remaining, held) : null);
        return TakeBatches(account, item, quantity);
    }

    private sealed class LivingAccount
    {
        public Dictionary<string, LinkedList<LivingBatch>> Batches { get; } = new(StringComparer.Ordinal);
        public Dictionary<long, LivingAsset> Assets { get; } = new();
        public LivingSkill[]? LegacySkills { get; init; }
        public LivingJob? Job { get; set; }
        public string? BotProductionTarget { get; set; }
        public bool BotFunding { get; set; }
        public int BotFundingIdleHours { get; set; }
        public int? BotFundingStockMark { get; set; }
        public bool Dormant { get; set; }
        public Dictionary<string, int> BotQuoteStreaks { get; } = new(StringComparer.Ordinal);
        public LivingWork? ActiveWork { get; set; }
        public List<LivingWork> WorkQueue { get; } = [];
        public List<LivingWorkFailure> WorkFailures { get; } = [];
        public int LastWorkId { get; set; }
        public long OmittedWorkFailures { get; set; }
    }
}
