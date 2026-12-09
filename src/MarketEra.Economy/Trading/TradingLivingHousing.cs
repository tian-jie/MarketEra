namespace MarketEra.Economy.Trading;

public sealed partial class TradingWorld
{
    private HousingRules? _housing;

    public HousingUnit AddSystemHouse(HousingKind kind, int? remainingDurabilityDays = null, long? askingPriceFen = null) =>
        RequireHousing().AddSystemHouse(kind, remainingDurabilityDays, askingPriceFen);

    private HousingRules RequireHousing() => _housing ?? throw LivingError("housing_disabled", "Housing is not configured.");

    private HousingRules? CreateHousing(LivingRules rules, HousingSnapshot? snapshot)
    {
        if (rules.Housing is not { } config) return null;
        var housing = new HousingRules(config, SettleHousing, snapshot,
            rules.Catalog.Where(item => item.Kind == LivingItemKind.Housing).ToDictionary(item => item.Id, StringComparer.Ordinal));
        housing.AdvanceToHour(Hour);
        return housing;
    }

    private bool SettleHousing(HousingSettlement settlement)
    {
        if (!_players.TryGetValue(settlement.PayerId, out var payer) || settlement.CashFen > payer.AvailableCash) return false;
        Account? payee = null;
        if (settlement.PayeeId is { } recipient && (!_players.TryGetValue(recipient, out payee) ||
            (Int128)payee.Cash + payee.ReservedProceeds + settlement.CashFen > long.MaxValue)) return false;
        var materials = settlement.Materials;
        var inputs = settlement.Inputs?.Select(input => (input.Item, input.Quantity)).ToArray()
            ?? [("wood", materials.Wood), ("iron", materials.Iron), ("cloth", materials.Cloth)];
        if (inputs.Any(input => AvailableUnits(payer, input.Item) < input.Quantity)) return false;
        foreach (var input in inputs)
            if (input.Quantity > 0) UseUnits(payer, input.Item, input.Quantity);
        payer.Cash -= settlement.CashFen;
        if (payee is not null) payee.Cash += settlement.CashFen;
        return true;
    }

    private static LivingHousePlan[] HousingPlans(LivingRules rules) => rules.Housing is not { } config ? [] :
        rules.Catalog.Where(item => item.Kind == LivingItemKind.Housing)
            .Select(item => (Item: item, Recipe: rules.Recipes.FirstOrDefault(recipe => recipe.Item == item.Id)))
            .Where(entry => entry.Recipe is not null)
            .Select(entry => new LivingHousePlan(entry.Item.Tier == 2 ? HousingKind.Luxury : HousingKind.Plain,
                new(HousingRules.ProductRecipe(entry.Item, entry.Recipe!), entry.Item.InitialPrice), config.DaysPerMonth,
                entry.Item.Id, entry.Item.Name)).ToArray();

    private LivingHouseView[] HousesFor(Guid playerId)
    {
        if (_housing is not { } housing) return [];
        return housing.Capture().Houses.Where(house => house.Owner.PlayerId == playerId || house.Lease?.TenantId == playerId ||
            house.AskingPriceFen is not null || (house.IsHabitable && house.Lease is null))
            .Select(house => new LivingHouseView(house,
                house.IsHabitable && house.Lease is null && house.AskingPriceFen is null && house.Owner.PlayerId != playerId
                    ? housing.QuoteRent(house.Id) : null,
                house.Owner.PlayerId == playerId && house.Work is null && house.Lease is null && house.AskingPriceFen is null &&
                    (Int128)(house.RemainingDurabilityHours ?? (long)house.RemainingDurabilityDays * 24) * 2 <
                        (house.Recipe.DesignLifetimeHours ?? (long)house.Recipe.DesignLifetimeDays * 24)
                    ? housing.QuoteRepair(house.Id) : null))
            .ToArray();
    }

    private void ActOnHouse(Guid playerId, string action, string? item, string? reference, long? limitPrice)
    {
        var housing = RequireHousing();
        if (action == "build-house")
        {
            var product = item switch
            {
                "plain" => "house-plain",
                "luxury" => "house-luxury",
                _ => item
            };
            if (product is null || !_livingRecipes.TryGetValue(product, out var recipe) ||
                _livingItems[product].Kind != LivingItemKind.Housing)
                throw LivingError("invalid_input", "Choose a housing product with a recipe.");
            EnqueueWork(GetPlayer(playerId), recipe, 1);
            return;
        }
        var id = ReadAssetId(reference);
        long Price() => limitPrice is > 0 ? limitPrice.Value : throw LivingError("invalid_input", "Supply a positive price.");
        switch (action)
        {
            case "repair-house": housing.Repair(playerId, id); break;
            case "list-house": housing.ListForSale(playerId, id, Price()); break;
            case "unlist-house": housing.Delist(playerId, id); break;
            case "buy-house": housing.Buy(playerId, id, Price()); break;
            case "rent-house": housing.Rent(playerId, id, Price()); break;
        }
    }

    partial void AdvanceHousingHour()
    {
        _housing?.AdvanceToHour(Hour);
    }

    partial void AssessHousing(Account account, ref int tier, ref int mood)
    {
        if (_housing is not { } housing) return;
        if (account.PlayerId is { } playerId)
            foreach (var house in housing.Capture().Houses)
                if (house.IsHabitable && (house.Lease?.TenantId == playerId ||
                    (house.Owner.PlayerId == playerId && house.Lease is null && house.AskingPriceFen is null)))
                    tier = Math.Max(tier, house.Kind == HousingKind.Luxury ? 2 : 1);
        if (tier == 0 && mood > 10) mood = Math.Max(10, mood - (mood > 50 ? 10 : 5));
        else if (tier == 1 && mood < 70) mood = Math.Min(70, mood + (mood < 50 ? 12 : 4));
        else if (tier == 2) mood = Math.Min(100, mood + (mood < 50 ? 15 : mood < 70 ? 7 : 3));
    }
}
