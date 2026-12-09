using System.Text.Json;
using MarketEra.Economy.Trading;

namespace MarketEra.Economy.Tests;

public class LivingHousingTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid Buyer = Guid.NewGuid();
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly HousingConfig Config = HousingConfig.Defaults(365_000, 1_460_000);

    [Theory]
    [InlineData(HousingKind.Plain, 100, 10, 5, 30, 3_650)]
    [InlineData(HousingKind.Luxury, 1_000, 100, 50, 90, 7_300)]
    public void ConstructionConsumesRecipeAndCompletesOnItsGameDay(
        HousingKind kind, int wood, int iron, int cloth, int days, int lifetime)
    {
        List<HousingSettlement> effects = [];
        var housing = new HousingRules(Config, effect => { effects.Add(effect); return true; });
        housing.AdvanceTo(5);
        var house = housing.Construct(Owner, kind);
        Assert.Equal(new HousingSettlement(Owner, 0, null, new(wood, iron, cloth)), Assert.Single(effects));
        Assert.Equal(new HousingOwner(Owner), house.Owner);
        Assert.Equal(new HousingWork(HousingWorkKind.Construction, 5 + days, (5L + days) * 24), house.Work);
        Assert.Equal(0, house.RemainingDurabilityDays);
        Assert.False(house.IsHabitable);
        Error("housing_unavailable", () => housing.ListForSale(Owner, house.Id, 100));
        Error("housing_unavailable", () => housing.Rent(Tenant, house.Id));
        Error("housing_unavailable", () => housing.Repair(Owner, house.Id));

        housing.AdvanceTo(4 + days);
        Assert.Equal(house, housing.Get(house.Id));
        housing.AdvanceTo(5 + days);
        Assert.Equal(house with { Work = null, RemainingDurabilityDays = lifetime, RemainingDurabilityHours = lifetime * 24L }, housing.Get(house.Id));
        Assert.True(housing.Get(house.Id).IsHabitable);
        housing.AdvanceTo(7 + days);
        Assert.Equal(lifetime - 2, housing.Get(house.Id).RemainingDurabilityDays);
        Assert.Single(effects);
    }

    [Fact]
    public void SaleRequiresOwnerAndCurrentPriceAndTransfersOnlyTheListedInstance()
    {
        var ledger = new Ledger();
        ledger.Cash[Buyer] = 800;
        var housing = WithPlayerHouse(3_000, ledger.TrySettle);
        var other = housing.AddSystemHouse(HousingKind.Plain);
        Assert.NotEqual(1, other.Id);
        Error("housing_not_owner", () => housing.ListForSale(Buyer, 1, 600));
        Error("housing_not_owner", () => housing.ListForSale(Owner, other.Id, 600));
        Error("housing_invalid_price", () => housing.ListForSale(Owner, 1, 0));
        Error("housing_not_listed", () => housing.Buy(Buyer, 1, 600));
        housing.ListForSale(Owner, 1, 600);
        var listed = housing.ListForSale(Owner, 1, 700);
        Error("housing_not_owner", () => housing.Delist(Buyer, 1));
        Error("housing_unavailable", () => housing.Rent(Tenant, 1));
        Error("housing_unavailable", () => housing.Repair(Owner, 1));
        Error("housing_same_party", () => housing.Buy(Owner, 1, 700));
        Error("housing_price_changed", () => housing.Buy(Buyer, 1, 600));
        Assert.Equal(0, ledger.Attempts);

        ledger.ReservedCash[Buyer] = 150;
        Error("housing_settlement_rejected", () => housing.Buy(Buyer, 1, 700));
        Assert.Equal(800, ledger.Cash[Buyer]);
        Assert.False(ledger.Cash.ContainsKey(Owner));
        Assert.Equal(listed, housing.Get(1));
        ledger.ReservedCash.Clear();

        var purchased = housing.Buy(Buyer, 1, 700);
        Assert.Equal(listed with { Owner = new(Buyer), AskingPriceFen = null }, purchased);
        Assert.Equal(other, housing.Get(other.Id));
        Assert.Equal(100, ledger.Cash[Buyer]);
        Assert.Equal(700, ledger.Cash[Owner]);
        Assert.Equal(0, ledger.SunkCash);
        Error("housing_not_listed", () => housing.Buy(Tenant, 1, 700));
        Error("housing_not_owner", () => housing.ListForSale(Owner, 1, 700));
    }

    [Fact]
    public void SystemListingsAndPublicRentalsShareTheMarketWithoutSharingAvailability()
    {
        var world = new TradingWorld(LivingRules.Default with { Housing = Config });
        var buyer = world.AddPlayer();
        var bystander = world.AddPlayer();
        long cash = world.GetLiving(buyer).Cash;
        long bystanderCash = world.GetLiving(bystander).Cash;
        Error("housing_invalid_price", () => world.AddSystemHouse(HousingKind.Plain, askingPriceFen: 0));
        var rental = world.AddSystemHouse(HousingKind.Plain);
        var listing = world.AddSystemHouse(HousingKind.Plain, remainingDurabilityDays: 2_920, askingPriceFen: 700);
        var expensive = world.AddSystemHouse(HousingKind.Luxury, askingPriceFen: cash + 1);
        Assert.True(listing.Owner.IsSystem);

        // Restore while still listed to exercise both snapshot validation and the market read path.
        world = new TradingWorld(world.Capture());
        var market = world.GetLiving(buyer).Houses;
        Assert.NotNull(Assert.Single(market, entry => entry.Unit.Id == rental.Id).Rent);
        Assert.Null(Assert.Single(market, entry => entry.Unit == listing).Rent);
        Error("housing_unavailable", () => world.ActLiving(buyer, "rent-house", null, listing.Id.ToString(), 1, 6_000));
        Error("housing_not_listed", () => world.ActLiving(buyer, "buy-house", null, rental.Id.ToString(), 1, 700));
        Error("housing_price_changed", () => world.ActLiving(buyer, "buy-house", null, listing.Id.ToString(), 1, 699));
        Error("housing_settlement_rejected", () => world.ActLiving(buyer, "buy-house", null, expensive.Id.ToString(), 1, cash + 1));
        Assert.Equal(cash, world.GetLiving(buyer).Cash);
        Assert.Contains(world.GetLiving(buyer).Houses, entry => entry.Unit == expensive);

        var bought = world.ActLiving(buyer, "buy-house", null, listing.Id.ToString(), 1, 700);
        Assert.Equal(cash - 700, bought.Cash);
        Assert.Equal(bystanderCash, world.GetLiving(bystander).Cash);
        Assert.Equal(listing with { Owner = new(buyer), AskingPriceFen = null },
            Assert.Single(bought.Houses, entry => entry.Unit.Id == listing.Id).Unit);
        Assert.NotNull(Assert.Single(bought.Houses, entry => entry.Unit == rental).Rent);
        Error("housing_not_listed", () => world.ActLiving(bystander, "buy-house", null, listing.Id.ToString(), 1, 700));
    }

    [Fact]
    public void PublicRentIsSunkAndPrivateRentIsCreditedForIdenticalTerms()
    {
        var ledger = new Ledger();
        ledger.Cash[Tenant] = 13_000;
        var housing = WithPlayerHouse(400, ledger.TrySettle);
        var publicHouse = housing.AddSystemHouse(HousingKind.Plain);
        Assert.True(publicHouse.Owner.IsSystem);
        var quote = new HousingRentQuote(6_000, 30);
        Assert.Equal(quote, housing.QuoteRent(publicHouse.Id));
        housing.ListForSale(Owner, 1, 500_000);
        Assert.Equal(quote, housing.QuoteRent(1));
        Assert.Null(housing.Delist(Owner, 1).AskingPriceFen);
        Error("housing_same_party", () => housing.Rent(Owner, 1));
        Error("housing_price_changed", () => housing.Rent(Tenant, 1, 5_999));
        Assert.Equal(0, ledger.Attempts);

        var publicRental = housing.Rent(Tenant, publicHouse.Id);
        Assert.Equal(new HousingLease(Tenant, 30, 6_000), publicRental.Lease);
        Assert.Equal(HousingOwner.System, publicRental.Owner);
        Assert.Equal(6_000, ledger.SunkCash);
        Assert.Equal(7_000, ledger.Cash[Tenant]);

        var privateRental = housing.Rent(Tenant, 1, 6_000);
        Assert.Equal(publicRental.Lease, privateRental.Lease);
        Assert.Equal(new HousingOwner(Owner), privateRental.Owner);
        Assert.Equal(1_000, ledger.Cash[Tenant]);
        Assert.Equal(6_000, ledger.Cash[Owner]);
        Assert.Equal(6_000, ledger.SunkCash);
        Error("housing_unavailable", () => housing.Rent(Buyer, 1));
        Error("housing_unavailable", () => housing.ListForSale(Owner, 1, 1));
        Error("housing_unavailable", () => housing.Repair(Owner, 1));
        Error("housing_not_listed", () => housing.Buy(Buyer, 1, 1));
        housing.AdvanceTo(29);
        Assert.NotNull(housing.Get(1).Lease);
        housing.AdvanceTo(30);
        Assert.Null(housing.Get(1).Lease);
        Assert.Null(housing.Get(publicHouse.Id).Lease);
        Assert.Equal(1, housing.ListForSale(Owner, 1, 1).AskingPriceFen);
        Assert.Equal(2, ledger.Attempts);
    }

    [Fact]
    public void UnpaidOrWornOutHouseCannotBeRentedAndWearDoesNotEndAPaidLeaseEarly()
    {
        var ledger = new Ledger();
        var housing = WithPlayerHouse(1, ledger.TrySettle);
        Error("housing_settlement_rejected", () => housing.Rent(Tenant, 1));
        Assert.Null(housing.Get(1).Lease);
        ledger.Cash[Tenant] = 6_000;
        housing.Rent(Tenant, 1);
        housing.AdvanceTo(1);
        Assert.False(housing.Get(1).IsHabitable);
        Assert.NotNull(housing.Get(1).Lease);
        housing.AdvanceTo(30);
        Assert.Null(housing.Get(1).Lease);
        Error("housing_unavailable", () => housing.Rent(Tenant, 1));
        Assert.Equal(2, ledger.Attempts);
        Assert.Equal(0, housing.Get(1).RemainingDurabilityDays);
    }

    [Fact]
    public void RentUsesConfiguredBaselineMonthAndPinnedDesignLifeWithOneRounding()
    {
        var config = HousingConfig.Defaults(1_001, 2_001, daysPerMonth: 29);
        var housing = new HousingRules(config, _ => true);
        var plain = housing.AddSystemHouse(HousingKind.Plain, 1);
        var luxury = housing.AddSystemHouse(HousingKind.Luxury);
        Assert.Equal(new HousingRentQuote(16, 29), housing.QuoteRent(plain.Id));
        Assert.Equal(new HousingRentQuote(16, 29), housing.QuoteRent(luxury.Id));

        config = config with { Plain = new(new(new(2, 1, 1), 2, 58), 101), DaysPerMonth = 31 };
        var restored = new HousingRules(config, _ => true, housing.Capture());
        Assert.Equal(2, restored.QuoteRent(plain.Id).RentFen);
        var newHouse = restored.Construct(Owner, HousingKind.Plain);
        Assert.Equal(new HousingRecipe(new(2, 1, 1), 2, 58), newHouse.Recipe);
        Assert.Equal(new HousingRentQuote(108, 31), restored.QuoteRent(newHouse.Id));
    }

    [Theory]
    [InlineData(49, 51, 6, 3, 64)]
    [InlineData(25, 75, 8, 4, 150)]
    [InlineData(0, 100, 10, 5, 240)]
    public void RepairUsesOriginalMaterialsAndRoundsDurationToHours(
        int remaining, int wood, int iron, int cloth, int hours)
    {
        List<HousingSettlement> effects = [];
        var recipe = new HousingRecipe(new(100, 10, 5), 10, 100);
        var house = PlayerHouse(remaining) with { Recipe = recipe };
        var housing = new HousingRules(Config, effect => { effects.Add(effect); return true; }, new(0, [house]));
        var materials = new HousingMaterials(wood, iron, cloth);
        Assert.Equal(new HousingRepairQuote(materials, (hours + 23) / 24, hours), housing.QuoteRepair(1));
        Assert.Equal(housing.QuoteRepair(1), HousingRules.QuoteRepair(recipe, remaining));
        Error("housing_not_owner", () => housing.Repair(Buyer, 1));
        var repaired = housing.Repair(Owner, 1);
        Assert.Equal(new HousingSettlement(Owner, 0, null, materials), Assert.Single(effects));
        Assert.Equal(new HousingWork(HousingWorkKind.Repair, (hours + 23) / 24, hours), repaired.Work);
        Assert.Equal(remaining, repaired.RemainingDurabilityDays);
        Error("housing_unavailable", () => housing.ListForSale(Owner, 1, 1));
        Error("housing_unavailable", () => housing.Repair(Owner, 1));
        housing.AdvanceToHour(hours - 1);
        Assert.Equal(repaired, housing.Get(1));
        housing.AdvanceToHour(hours);
        Assert.Equal(repaired with { Work = null, RemainingDurabilityDays = 100, RemainingDurabilityHours = 2_400 }, housing.Get(1));
        Assert.Single(effects);
    }

    [Theory]
    [InlineData(50)]
    [InlineData(80)]
    [InlineData(100)]
    public void RepairRejectsHalfOrMoreRemainingDurability(int remaining)
    {
        var recipe = new HousingRecipe(new(100, 0, 0), 100, 100);
        var housing = new HousingRules(Config, _ => true, new(0, [PlayerHouse(remaining) with { Recipe = recipe }]));
        Error("housing_repair_threshold", () => housing.Repair(Owner, 1));
    }

    [Fact]
    public void LegacyRepairCurveRestoresButDoesNotChangeTheNewRepairFormula()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var rules = LivingRules.Default with { Housing = Config };
        var oldJson = JsonSerializer.SerializeToNode(rules, options)!;
        oldJson["housing"]!.AsObject().Remove("repairCurve");
        var legacy = oldJson.Deserialize<LivingRules>(options)!;
        Assert.Equal(new HousingRepairCurve(), legacy.Housing!.RepairCurve);
        var world = new TradingWorld(legacy);
        var buyer = world.AddPlayer();
        var listed = world.AddSystemHouse(HousingKind.Plain, 912, askingPriceFen: 1);
        var bought = world.ActLiving(buyer, "buy-house", null, listed.Id.ToString(), 1, 1);
        var quote = Assert.Single(bought.Houses).Repair;
        Assert.Equal(new HousingRepairQuote(new(76, 8, 4), 19, 451), quote);

        var curve = new HousingRepairCurve(MaterialMultiplierBps: 10_000, UpperDurationMultiplierBps: 10_000);
        var custom = world.LivingRules! with { Housing = Config with { RepairCurve = curve } };
        var payload = JsonSerializer.Serialize(custom, options);
        world.UpdateLivingRules(JsonSerializer.Deserialize<LivingRules>(payload, options)!);
        Assert.Equal(curve, world.LivingRules!.Housing!.RepairCurve);
        Assert.Equal(quote, Assert.Single(world.GetLiving(buyer).Houses).Repair);
    }

    [Fact]
    public void UpdatingTheCurveDoesNotRescheduleRepairsAlreadyPaidFor()
    {
        var housing = WithPlayerHouse(912, _ => true);
        var running = housing.Repair(Owner, 1);
        var changed = Config with { RepairCurve = new(UpperDurationMultiplierBps: 10_000) };
        var restored = new HousingRules(changed, _ => throw new InvalidOperationException("Must not settle again."), housing.Capture());
        Assert.Equal(451, restored.QuoteRepair(1).DurationHours);
        Assert.Equal(running.Work, restored.Get(1).Work);
        restored.AdvanceToHour(451);
        Assert.Equal(3_650, restored.Get(1).RemainingDurabilityDays);
        Assert.Null(restored.Get(1).Work);
    }

    [Theory]
    [InlineData(0, 20_000, 5_000, 10_000)]
    [InlineData(10_000, 20_000, 5_000, 10_000)]
    [InlineData(5_000, 0, 5_000, 10_000)]
    [InlineData(5_000, 20_000, 0, 10_000)]
    [InlineData(5_000, 20_000, 10_001, 10_000)]
    [InlineData(5_000, 20_000, 5_000, 10_001)]
    [InlineData(5_000, 20_000, 5_000, 2_499)]
    public void PublishedRulesRejectInvalidOrDecreasingRepairCurves(int threshold, int materials, int upper, int zero)
    {
        var housing = Config with { RepairCurve = new(threshold, materials, upper, zero) };
        var rules = LivingRules.Default with { Housing = housing };
        Error("invalid_living_rules", rules.Validate);
        Assert.Throws<ArgumentException>(() => new HousingRules(housing, _ => true));
    }

    [Fact]
    public void RejectedMaterialsDoNotCreateAHouseOrStartWork()
    {
        var ledger = new Ledger();
        ledger.Materials[Owner] = new(100, 10, 4);
        var housing = WithPlayerHouse(0, ledger.TrySettle);
        var before = housing.Get(1);
        Error("housing_settlement_rejected", () => housing.Construct(Owner, HousingKind.Plain));
        Error("housing_settlement_rejected", () => housing.Repair(Owner, 1));
        Assert.Equal(before, Assert.Single(housing.Capture().Houses));
        Assert.Equal(new HousingMaterials(100, 10, 4), ledger.Materials[Owner]);
        ledger.Materials[Owner] = new(100, 10, 5);
        var constructed = housing.Construct(Owner, HousingKind.Plain);
        Assert.Equal(2, constructed.Id);
        Assert.Equal(default, ledger.Materials[Owner]);
    }

    [Fact]
    public void RestoringJsonPreservesScheduleTitleLeaseAndIdsWithoutResettlement()
    {
        var housing = WithPlayerHouse(1_000, _ => true);
        var repair = housing.Repair(Owner, 1);
        var publicHouse = housing.AddSystemHouse(HousingKind.Plain);
        housing.Rent(Tenant, publicHouse.Id);
        var building = housing.Construct(Owner, HousingKind.Luxury);
        housing.AdvanceTo(1);
        var json = JsonSerializer.Serialize(housing.Capture());
        var snapshot = Assert.IsType<HousingSnapshot>(JsonSerializer.Deserialize<HousingSnapshot>(json));
        var restored = new HousingRules(Config, _ => throw new InvalidOperationException("Must not settle again."), snapshot);
        Assert.Equal(json, JsonSerializer.Serialize(restored.Capture()));
        Error("housing_invalid_day", () => restored.AdvanceTo(0));
        restored.AdvanceTo(95);
        Assert.Equal(3_650 - (95 * 24 - repair.Work!.CompletesAtHour!.Value) / 24, restored.Get(1).RemainingDurabilityDays);
        Assert.Null(restored.Get(publicHouse.Id).Lease);
        Assert.Equal(7_295, restored.Get(building.Id).RemainingDurabilityDays);
        Assert.Equal(building.Id + 1, restored.AddSystemHouse(HousingKind.Luxury).Id);
        restored.AdvanceTo(long.MaxValue / 24);
        Assert.All(restored.Capture().Houses, house => Assert.Equal(0, house.RemainingDurabilityDays));
    }

    [Fact]
    public void InvalidSnapshotCannotBypassOwnershipOrSaleAndLeaseExclusion()
    {
        var house = PlayerHouse(3_000);
        Assert.Throws<ArgumentException>(() => new HousingRules(Config, _ => true, new(0, [house, house])));
        Assert.Throws<ArgumentException>(() => new HousingRules(Config, _ => true,
            new(0, [house with { AskingPriceFen = 1, Lease = new(Tenant, 30, 1) }])));
        Assert.Throws<ArgumentException>(() => new HousingRules(Config, _ => true,
            new(0, [house with { Lease = new(Owner, 30, 1) }])));
        Assert.Throws<ArgumentException>(() => new HousingRules(Config, _ => true,
            new(0, [house with { Owner = HousingOwner.System, AskingPriceFen = 1, Lease = new(Tenant, 30, 1) }])));
    }

    private static HousingUnit PlayerHouse(int remaining) => new(1, HousingKind.Plain, new(Owner), Config.Plain.Recipe, remaining);
    private static HousingRules WithPlayerHouse(int remaining, Func<HousingSettlement, bool> settle) =>
        new(Config, settle, new(0, [PlayerHouse(remaining)]));
    private static void Error(string code, Action action) => Assert.Equal(code, Assert.Throws<TradingException>(action).Code);

    private sealed class Ledger
    {
        public Dictionary<Guid, long> Cash { get; } = new();
        public Dictionary<Guid, long> ReservedCash { get; } = new();
        public Dictionary<Guid, HousingMaterials> Materials { get; } = new();
        public long SunkCash { get; private set; }
        public int Attempts { get; private set; }

        public bool TrySettle(HousingSettlement effect)
        {
            Attempts++;
            var balance = Cash.GetValueOrDefault(effect.PayerId);
            var inventory = Materials.GetValueOrDefault(effect.PayerId);
            var cost = effect.Materials;
            if (balance - ReservedCash.GetValueOrDefault(effect.PayerId) < effect.CashFen ||
                inventory.Wood < cost.Wood || inventory.Iron < cost.Iron || inventory.Cloth < cost.Cloth)
                return false;
            if (effect.CashFen > 0)
            {
                Cash[effect.PayerId] = balance - effect.CashFen;
                if (effect.PayeeId is { } payee) Cash[payee] = Cash.GetValueOrDefault(payee) + effect.CashFen;
                else SunkCash += effect.CashFen;
            }
            Materials[effect.PayerId] = new(inventory.Wood - cost.Wood, inventory.Iron - cost.Iron, inventory.Cloth - cost.Cloth);
            return true;
        }
    }
}
