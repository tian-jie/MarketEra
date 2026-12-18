using System.Text.Json.Serialization;

namespace MarketEra.Economy.Trading;

public enum HousingKind { Plain, Luxury }
public enum HousingWorkKind { Construction, Repair }

public readonly record struct HousingOwner(Guid? PlayerId)
{
    public static HousingOwner System => default;
    [JsonIgnore] public bool IsSystem => PlayerId is null;
}

public readonly record struct HousingMaterials(int Wood, int Iron, int Cloth);
public readonly record struct HousingRecipe(HousingMaterials Materials, int ConstructionDays, int DesignLifetimeDays,
    LivingIngredient[]? Inputs = null, int? ConstructionHours = null, int? DesignLifetimeHours = null);
public readonly record struct HousingPlan(HousingRecipe Recipe, long BaselineCostFen);
// The lower duration segment joins the upper segment at ThresholdBps and reaches ZeroDurabilityDurationBps at zero.
public sealed record HousingRepairCurve(int ThresholdBps = 5_000, int MaterialMultiplierBps = 20_000,
    int UpperDurationMultiplierBps = 5_000, int ZeroDurabilityDurationBps = 10_000);

public sealed record HousingConfig(HousingPlan Plain, HousingPlan Luxury, int DaysPerMonth = 30)
{
    public HousingRepairCurve RepairCurve { get; init; } = new();

    // Baseline costs are supplied by the host, not inferred from market or asking prices.
    public static HousingConfig Defaults(long plainBaselineCostFen, long luxuryBaselineCostFen, int daysPerMonth = 30) => new(
        new(new(new(100, 10, 5), 30, 3_650), plainBaselineCostFen),
        new(new(new(1_000, 100, 50), 90, 7_300), luxuryBaselineCostFen), daysPerMonth);
}

public sealed record HousingWork(HousingWorkKind Kind, long CompletesOnDay, long? CompletesAtHour = null);
public sealed record HousingLease(Guid TenantId, long EndsOnDay, long RentFen);
public sealed record HousingUnit(long Id, HousingKind Kind, HousingOwner Owner, HousingRecipe Recipe,
    int RemainingDurabilityDays, long? AskingPriceFen = null, HousingLease? Lease = null, HousingWork? Work = null,
    long? RemainingDurabilityHours = null, string? Item = null)
{
    [JsonIgnore] public bool IsHabitable => Work is null && (RemainingDurabilityHours ?? (long)RemainingDurabilityDays * 24) > 0;
}

public sealed record HousingSnapshot(long Day, HousingUnit[] Houses, long? Hour = null);
public readonly record struct HousingRepairQuote(HousingMaterials Materials, int DurationDays, long DurationHours = 0,
    LivingIngredient[]? Inputs = null);
public readonly record struct HousingRentQuote(long RentFen, int DurationDays);

// Consume materials from PayerId and debit CashFen. For positive cash, a null PayeeId means a currency sink.
public readonly record struct HousingSettlement(Guid PayerId, long CashFen, Guid? PayeeId, HousingMaterials Materials,
    LivingIngredient[]? Inputs = null);

// The host serializes calls and supplies an atomic settlement callback: true commits every effect;
// false or an exception must leave all external accounts unchanged. Check spendable assets, not totals.
public sealed class HousingRules
{
    private const int BasisPoints = 10_000;
    private readonly HousingConfig _config;
    private readonly Func<HousingSettlement, bool> _trySettle;
    private readonly IReadOnlyDictionary<string, LivingItem> _products;
    private readonly Dictionary<long, HousingUnit> _houses = new();
    private long _lastId;
    private bool _settling;

    public HousingRules(HousingConfig config, Func<HousingSettlement, bool> trySettle, HousingSnapshot? snapshot = null,
        IReadOnlyDictionary<string, LivingItem>? products = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(trySettle);
        if (config.DaysPerMonth <= 0 || !ValidPlan(config.Plain) || !ValidPlan(config.Luxury))
            throw new ArgumentException("Invalid housing configuration.", nameof(config));
        if (!ValidRepairCurve(config.RepairCurve))
            throw new ArgumentException("Invalid housing repair curve.", nameof(config));
        _config = config;
        _trySettle = trySettle;
        _products = products ?? new Dictionary<string, LivingItem>();
        if (snapshot is null) return;
        if (snapshot.Day < 0 || snapshot.Houses is null)
            throw new ArgumentException("Invalid housing snapshot.", nameof(snapshot));
        Hour = snapshot.Hour ?? checked(snapshot.Day * 24);
        if (Hour < 0 || Hour / 24 != snapshot.Day)
            throw new ArgumentException("Invalid housing snapshot hour.", nameof(snapshot));
        foreach (var house in snapshot.Houses)
        {
            if (!ValidHouse(house, Hour) || house.Item is { } item && (!_products.TryGetValue(item, out var product) ||
                    product.Kind != LivingItemKind.Housing) || !_houses.TryAdd(house.Id, CopyHouse(house)))
                throw new ArgumentException("Invalid or duplicate house in snapshot.", nameof(snapshot));
            _lastId = Math.Max(_lastId, house.Id);
        }
    }

    public long Hour { get; private set; }
    public long Day => Hour / 24;
    public HousingSnapshot Capture() => new(Day, _houses.Values.OrderBy(house => house.Id).Select(CopyHouse).ToArray(), Hour);
    public HousingUnit Get(long id) => _houses.TryGetValue(id, out var house) ? CopyHouse(house)
        : throw new TradingException("housing_not_found", "No house has that ID.");

    public HousingUnit AddSystemHouse(HousingKind kind, int? remainingDurabilityDays = null, long? askingPriceFen = null)
    {
        EnsureNotSettling();
        var recipe = Plan(kind).Recipe;
        int remaining = remainingDurabilityDays ?? recipe.DesignLifetimeDays;
        Require(remaining >= 0 && remaining <= recipe.DesignLifetimeDays,
            "housing_invalid_durability", "Remaining durability must be within the design lifetime.");
        Require(askingPriceFen is null or > 0, "housing_invalid_price", "The asking price must be positive.");
        return Add(new(checked(_lastId + 1), kind, HousingOwner.System, recipe, remaining, askingPriceFen));
    }

    internal HousingUnit AddSystemHouse(LivingItem item, LivingRecipe recipe, long? askingPriceFen)
    {
        EnsureNotSettling();
        var design = ProductRecipe(item, recipe);
        return Add(new(checked(_lastId + 1), item.Tier == 2 ? HousingKind.Luxury : HousingKind.Plain,
            HousingOwner.System, design, design.DesignLifetimeDays, askingPriceFen,
            RemainingDurabilityHours: item.DurabilityHours, Item: item.Id));
    }

    public HousingUnit Construct(Guid ownerId, HousingKind kind)
    {
        EnsureNotSettling();
        RequirePlayer(ownerId);
        var recipe = Plan(kind).Recipe;
        var completes = checked(Hour + (long)recipe.ConstructionDays * 24);
        var house = new HousingUnit(checked(_lastId + 1), kind, new(ownerId), recipe, 0,
            Work: new(HousingWorkKind.Construction, checked((long)CeilingDivide(completes, 24)), completes));
        Settle(new(ownerId, 0, null, recipe.Materials));
        return Add(house);
    }

    public HousingUnit AddCompleted(Guid ownerId, LivingItem item, LivingRecipe recipe)
    {
        EnsureNotSettling();
        RequirePlayer(ownerId);
        Require(item.Kind == LivingItemKind.Housing && recipe.Item == item.Id && recipe.Quantity == 1,
            "housing_invalid_kind", "A housing batch must produce one house.");
        var original = ProductRecipe(item, recipe);
        return Add(new HousingUnit(checked(_lastId + 1), item.Tier == 2 ? HousingKind.Luxury : HousingKind.Plain,
            new(ownerId), original, original.DesignLifetimeDays, RemainingDurabilityHours: item.DurabilityHours, Item: item.Id));
    }

    public static HousingRecipe ProductRecipe(LivingItem item, LivingRecipe recipe) =>
        new(new(recipe.Inputs.Where(input => input.Item == "wood").Sum(input => input.Quantity),
                recipe.Inputs.Where(input => input.Item == "iron").Sum(input => input.Quantity),
                recipe.Inputs.Where(input => input.Item == "cloth").Sum(input => input.Quantity)),
            checked((int)CeilingDivide(recipe.Hours, 24)), checked((int)CeilingDivide(item.DurabilityHours, 24)),
            (LivingIngredient[])recipe.Inputs.Clone(), recipe.Hours, item.DurabilityHours);

    public HousingUnit ListForSale(Guid ownerId, long id, long askingPriceFen)
    {
        EnsureNotSettling();
        var house = OwnedBy(ownerId, id);
        Require(askingPriceFen > 0, "housing_invalid_price", "The asking price must be positive.");
        Require(house.Lease is null && house.Work is null, "housing_unavailable", "A leased house or a house under work cannot be listed.");
        return Save(house with { AskingPriceFen = askingPriceFen });
    }

    public HousingUnit Delist(Guid ownerId, long id)
    {
        EnsureNotSettling();
        var house = OwnedBy(ownerId, id);
        Require(house.AskingPriceFen.HasValue, "housing_not_listed", "The house is not for sale.");
        return Save(house with { AskingPriceFen = null });
    }

    public HousingUnit Buy(Guid buyerId, long id, long expectedPriceFen)
    {
        EnsureNotSettling();
        RequirePlayer(buyerId);
        var house = Get(id);
        var price = house.AskingPriceFen ?? throw new TradingException("housing_not_listed", "The house is not for sale.");
        Require(house.Owner.PlayerId != buyerId, "housing_same_party", "The owner cannot buy their own house.");
        Require(price == expectedPriceFen, "housing_price_changed", "The asking price has changed.");
        var purchased = house with { Owner = new(buyerId), AskingPriceFen = null };
        Settle(new(buyerId, price, house.Owner.PlayerId, default));
        return Save(purchased);
    }

    public HousingRentQuote QuoteRent(long id)
    {
        var house = Get(id);
        var item = house.Item ?? (house.Kind == HousingKind.Plain ? "house-plain" : "house-luxury");
        var cost = _products.TryGetValue(item, out var product) ? product.InitialPrice
            : house.Item is null ? Plan(house.Kind).BaselineCostFen
            : throw new TradingException("housing_invalid_kind", "The housing product is unavailable.");
        var rent = CeilingDivide((Int128)cost * 2 * _config.DaysPerMonth * 24, DesignHours(house.Recipe));
        Require(rent <= long.MaxValue, "housing_invalid_price", "The monthly rent exceeds the supported cash range.");
        return new((long)rent, _config.DaysPerMonth);
    }

    public HousingUnit Rent(Guid tenantId, long id, long maxRentFen = long.MaxValue)
    {
        EnsureNotSettling();
        RequirePlayer(tenantId);
        var house = Get(id);
        Require(house.Owner.PlayerId != tenantId, "housing_same_party", "The owner cannot rent their own house.");
        Require(house.IsHabitable && house.Lease is null && house.AskingPriceFen is null,
            "housing_unavailable", "Only a habitable, vacant, unlisted house can be rented.");
        var quote = QuoteRent(id);
        Require(quote.RentFen <= maxRentFen, "housing_price_changed", "Rent exceeds the authorized amount.");
        var rented = house with { Lease = new(tenantId, checked(Day + quote.DurationDays), quote.RentFen) };
        Settle(new(tenantId, quote.RentFen, house.Owner.PlayerId, default));
        return Save(rented);
    }

    public HousingRepairQuote QuoteRepair(long id)
    {
        var house = Get(id);
        return QuoteRepairHours(house.Recipe, RemainingHours(house));
    }

    public static HousingRepairQuote QuoteRepair(HousingRecipe recipe, int remainingDurabilityDays, HousingRepairCurve? curve = null)
    {
        if (curve is not null && !ValidRepairCurve(curve)) throw new ArgumentException("Invalid housing repair curve.", nameof(curve));
        return QuoteRepairHours(recipe, (long)remainingDurabilityDays * 24);
    }

    private static HousingRepairQuote QuoteRepairHours(HousingRecipe recipe, long remaining)
    {
        if (!ValidRecipe(recipe)) throw new ArgumentException("Invalid housing recipe.", nameof(recipe));
        long design = DesignHours(recipe);
        if (remaining < 0 || remaining > design) throw new ArgumentOutOfRangeException(nameof(remaining));
        Require((Int128)remaining * 2 < design, "housing_repair_threshold", "Repair requires remaining durability below 50%.");
        long missing = design - remaining;
        int Material(int amount) => (int)CeilingDivide((Int128)amount * missing, design);
        var hours = (long)CeilingDivide((Int128)ConstructionHours(recipe) * (4 * (Int128)design - 6 * (Int128)remaining), 4 * design);
        var inputs = recipe.Inputs?.Select(input => input with { Quantity = Material(input.Quantity) }).ToArray();
        return new(new(Material(recipe.Materials.Wood), Material(recipe.Materials.Iron), Material(recipe.Materials.Cloth)),
            checked((int)CeilingDivide(hours, 24)), hours, inputs);
    }

    public HousingUnit Repair(Guid ownerId, long id)
    {
        EnsureNotSettling();
        var house = OwnedBy(ownerId, id);
        Require(house.Work is null && house.AskingPriceFen is null && house.Lease is null,
            "housing_unavailable", "Only a vacant, unlisted house with no work in progress can be repaired.");
        var quote = QuoteRepair(id);
        var completes = checked(Hour + quote.DurationHours);
        var repairing = house with { Work = new(HousingWorkKind.Repair, checked((long)CeilingDivide(completes, 24)), completes) };
        Settle(new(ownerId, 0, null, quote.Materials, quote.Inputs));
        return Save(repairing);
    }

    // A lease is prepaid for one month, with no automatic renewal or early eviction on wear-out.
    // Completed houses age every game hour (even when vacant); work pauses wear until completion.
    public void AdvanceTo(long day)
    {
        AdvanceToHour(checked(day * 24));
    }

    public void AdvanceToHour(long hour)
    {
        EnsureNotSettling();
        Require(hour >= Hour, "housing_invalid_day", "Housing time cannot move backwards.");
        if (hour == Hour) return;
        foreach (var current in _houses.Values.ToArray())
        {
            var house = current;
            long wearFrom = Hour;
            if (house.Work is { } work)
            {
                var completes = work.CompletesAtHour ?? checked(work.CompletesOnDay * 24);
                if (completes > hour) continue;
                house = house with { Work = null, RemainingDurabilityDays = house.Recipe.DesignLifetimeDays,
                    RemainingDurabilityHours = DesignHours(house.Recipe) };
                wearFrom = completes;
            }
            var lease = house.Lease is { } active && active.EndsOnDay <= hour / 24 ? null : house.Lease;
            var remaining = Math.Max(0, RemainingHours(house) - (hour - wearFrom));
            Save(house with { Lease = lease, RemainingDurabilityDays = checked((int)CeilingDivide(remaining, 24)),
                RemainingDurabilityHours = remaining });
        }
        Hour = hour;
    }

    private HousingPlan Plan(HousingKind kind) => kind switch
    {
        HousingKind.Plain => _config.Plain,
        HousingKind.Luxury => _config.Luxury,
        _ => throw new TradingException("housing_invalid_kind", "Unknown house kind.")
    };

    private HousingUnit OwnedBy(Guid playerId, long id)
    {
        RequirePlayer(playerId);
        var house = Get(id);
        Require(house.Owner.PlayerId == playerId, "housing_not_owner", "Only the player who owns this house may do that.");
        return house;
    }

    private HousingUnit Add(HousingUnit house)
    {
        _houses.Add(house.Id, CopyHouse(house));
        _lastId = house.Id;
        return CopyHouse(house);
    }

    private HousingUnit Save(HousingUnit house)
    {
        _houses[house.Id] = CopyHouse(house);
        return CopyHouse(house);
    }

    private void EnsureNotSettling() => Require(!_settling, "housing_settling", "Cannot mutate housing during settlement.");

    private void Settle(HousingSettlement settlement)
    {
        _settling = true;
        try
        {
            Require(_trySettle(settlement), "housing_settlement_rejected", "Housing settlement was rejected.");
        }
        finally { _settling = false; }
    }

    private static void RequirePlayer(Guid id) => Require(id != Guid.Empty, "housing_invalid_player", "A player ID is required.");

    private static void Require(bool condition, string code, string message)
    {
        if (!condition) throw new TradingException(code, message);
    }

    private static Int128 CeilingDivide(Int128 numerator, long denominator) => (numerator + denominator - 1) / denominator;

    private static HousingUnit CopyHouse(HousingUnit house) => house with
    {
        Recipe = house.Recipe with { Inputs = house.Recipe.Inputs is { } inputs ? (LivingIngredient[])inputs.Clone() : null }
    };
    private static long DesignHours(HousingRecipe recipe) => recipe.DesignLifetimeHours ?? (long)recipe.DesignLifetimeDays * 24;
    private static long ConstructionHours(HousingRecipe recipe) => recipe.ConstructionHours ?? (long)recipe.ConstructionDays * 24;

    private static bool ValidRecipe(HousingRecipe recipe) => recipe.ConstructionDays > 0 && recipe.DesignLifetimeDays > 0 &&
        ConstructionHours(recipe) > 0 && DesignHours(recipe) > 0 &&
        recipe.Materials is { Wood: >= 0, Iron: >= 0, Cloth: >= 0 } &&
        (recipe.Inputs is null || recipe.Inputs.All(input => input is { Quantity: > 0 } && !string.IsNullOrWhiteSpace(input.Item)) &&
            recipe.Inputs.Select(input => input.Item).Distinct(StringComparer.Ordinal).Count() == recipe.Inputs.Length);

    private static bool ValidPlan(HousingPlan plan) => plan.BaselineCostFen > 0 && ValidRecipe(plan.Recipe);

    private static bool ValidRepairCurve(HousingRepairCurve? curve) => curve is
        { ThresholdBps: > 0 and < BasisPoints, MaterialMultiplierBps: > 0,
          UpperDurationMultiplierBps: > 0 and <= BasisPoints, ZeroDurabilityDurationBps: > 0 and <= BasisPoints } &&
        curve.ZeroDurabilityDurationBps * BasisPoints >= (BasisPoints - curve.ThresholdBps) * curve.UpperDurationMultiplierBps;

    private static long RemainingHours(HousingUnit house) => house.RemainingDurabilityHours ?? (long)house.RemainingDurabilityDays * 24;

    private static bool ValidHouse(HousingUnit house, long hour)
    {
        if (house is null || house.Id <= 0 || house.Kind is not (HousingKind.Plain or HousingKind.Luxury) ||
            house.Owner.PlayerId == Guid.Empty || !ValidRecipe(house.Recipe) || house.RemainingDurabilityDays < 0 ||
            house.RemainingDurabilityDays > house.Recipe.DesignLifetimeDays || RemainingHours(house) < 0 ||
            RemainingHours(house) > DesignHours(house.Recipe) ||
            house.RemainingDurabilityDays != (int)CeilingDivide(RemainingHours(house), 24))
            return false;
        if (house.AskingPriceFen is { } price && (price <= 0 || house.Lease is not null || house.Work is not null))
            return false;
        if (house.Lease is { } lease && (lease.TenantId == Guid.Empty || lease.TenantId == house.Owner.PlayerId ||
            lease.EndsOnDay <= hour / 24 || lease.RentFen <= 0 || house.Work is not null))
            return false;
        if (house.Work is not { } work) return true;
        return !house.Owner.IsSystem && (work.CompletesAtHour ?? work.CompletesOnDay * 24) > hour && (work.Kind switch
        {
            HousingWorkKind.Construction => house.RemainingDurabilityDays == 0,
            HousingWorkKind.Repair => house.RemainingDurabilityDays < house.Recipe.DesignLifetimeDays,
            _ => false
        });
    }
}
