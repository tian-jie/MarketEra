using System.Globalization;
using System.Text.Json;
using MarketEra.Economy.Trading;

namespace MarketEra.Economy.Tests;

public sealed class LivingEconomyTests
{
    [Fact]
    public void OptInHasNewReferencePricesAndNoRetroactiveHistory()
    {
        var legacy = new TradingWorld();
        Assert.Null(legacy.LivingRules);
        Assert.Equal(10_000, legacy.BotPopulation);
        Assert.Null(new TradingWorld(legacy.Capture()).LivingRules);
        Assert.Equal("living_disabled", Assert.Throws<TradingException>(() => legacy.GetLiving(legacy.AddPlayer())).Code);

        var world = new TradingWorld(LivingRules.Default);
        Assert.Equal(100, world.BotPopulation);
        foreach (var (item, price) in new (string, long)[] { ("grain", 100), ("wood", 200), ("cloth", 500), ("iron", 1_000) })
        {
            Assert.Equal(price, world.Quotes().Single(quote => quote.Category == item).Price);
            Assert.Empty(world.History(item));
        }
        Assert.All(world.Capture().Bots, bot => Assert.InRange(bot.Cash, 10_000, 28_000));
        Assert.Equal(100, new TradingWorld(world.Capture(), replenishBots: true).BotPopulation);
    }

    [Fact]
    public void RawWorkIsUngatedAndEditsDoNotChangeExistingMarketsOrInFlightJobs()
    {
        var (world, player) = QuietWorld(cash: 0);
        var job = Assert.IsType<LivingJob>(Act(world, player, "produce", "grain").Job);
        Assert.Equal(8, job.Quantity);
        Assert.Equal(1, job.CompletesHour);
        Assert.Equal(0, Stock(world, player, "grain"));
        var queued = Assert.Single(Act(world, player, "produce", "iron").WorkQueue!);
        Act(world, player, "cancel-work", reference: queued.Id.ToString(CultureInfo.InvariantCulture));
        var quote = world.Quotes()[0];
        var rules = world.LivingRules!;
        rules.Catalog[0] = rules.Catalog[0] with { InitialPrice = 999 };
        rules.Recipes[0] = rules.Recipes[0] with { Quantity = 9, Hours = 2 };
        world.UpdateLivingRules(rules with { Catalog = [.. rules.Catalog, new("salt", "Salt", LivingItemKind.Raw, 250)],
            Recipes = [.. rules.Recipes, new("salt", 5, 1, 0, [])] });
        rules.Recipes[0] = rules.Recipes[0] with { Quantity = 100 };
        Assert.Equal(9, world.LivingRules!.Recipes[0].Quantity);
        Assert.Equal(quote.Price, world.Quotes()[0].Price);
        Assert.Equal(quote.PreviousClose, world.Quotes()[0].PreviousClose);
        Assert.Empty(world.History("salt"));
        Assert.Throws<TradingException>(() => world.UpdateLivingRules(LivingRules.Default));
        AdvanceTo(world, 1);
        Assert.Equal(8, Stock(world, player, "grain"));
        var nextJob = Assert.IsType<LivingJob>(Act(world, player, "produce", "grain").Job);
        Assert.Equal((9, 3L), (nextJob.Quantity, nextJob.CompletesHour));
    }

    [Fact]
    public void QueuedWorkExecutesInOrderPerBatchAndRestoresWithoutPreconsumingInputs()
    {
        var (world, player) = QuietWorld();
        var started = Act(world, player, "produce", "wood", 2);
        Assert.Equal(1, started.ActiveWork!.RemainingBatches);
        Act(world, player, "produce", "iron");
        var queued = Act(world, player, "craft", "farm-tool", 2);
        Assert.Equal(new[] { "iron", "farm-tool" }, queued.WorkQueue!.Select(work => work.Item));
        Assert.Equal(1_000_000, queued.Cash);

        var json = JsonSerializer.Serialize(world.Capture());
        world = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(json)!);
        AdvanceTo(world, 1);
        Assert.Equal(6, Stock(world, player, "wood"));
        Assert.Equal("wood", world.GetLiving(player).Job!.Item);
        AdvanceTo(world, 2);
        Assert.Equal(12, Stock(world, player, "wood"));
        Assert.Equal("iron", world.GetLiving(player).Job!.Item);
        AdvanceTo(world, 3);
        Assert.Equal("farm-tool", world.GetLiving(player).Job!.Item);
        Assert.Equal(999_000, world.GetLiving(player).Cash);
        AdvanceTo(world, 5);
        Assert.Equal(1, Stock(world, player, "farm-tool"));
        Assert.Equal(998_000, world.GetLiving(player).Cash);
        AdvanceTo(world, 7);
        var done = world.GetLiving(player);
        Assert.Null(done.Job);
        Assert.Empty(done.WorkQueue!);
        Assert.Empty(done.WorkFailures!);
        Assert.Equal(2, Stock(world, player, "farm-tool"));
    }

    [Fact]
    public void QueueSkipsFailedTasksAndCanCancelOnlyWaitingTasks()
    {
        var (world, player) = QuietWorld();
        var start = Act(world, player, "produce", "wood");
        Act(world, player, "craft", "ration", 5);
        var view = Act(world, player, "produce", "iron");
        var cancelled = Act(world, player, "produce", "cloth").WorkQueue!.Last();
        Assert.Equal("work_not_queued", Assert.Throws<TradingException>(() =>
            Act(world, player, "cancel-work", reference: start.ActiveWork!.Id.ToString(CultureInfo.InvariantCulture))).Code);
        Act(world, player, "cancel-work", reference: cancelled.Id.ToString(CultureInfo.InvariantCulture));
        AdvanceTo(world, 1);
        view = world.GetLiving(player);
        Assert.Equal("iron", view.Job!.Item);
        var failure = Assert.Single(view.WorkFailures!);
        Assert.Equal(("ration", 5, "insufficient_inventory"), (failure.Item, failure.RemainingBatches, failure.Reason));
        Assert.Empty(view.WorkQueue!);
        AdvanceTo(world, 2);
        Assert.Equal(3, Stock(world, player, "iron"));
        Assert.Equal(0, Stock(world, player, "cloth"));
        Assert.Empty(Act(world, player, "clear-work-failures").WorkFailures!);
    }

    [Fact]
    public void QueueIsBoundedAndTheCurrentTaskCanFailBetweenBatches()
    {
        var (world, player) = QuietWorld();
        Work(world, player, "produce", "cloth");
        Act(world, player, "craft", "clothes", 3);
        for (var i = 0; i < 98; i++) Act(world, player, "produce", "grain");
        Assert.Equal("work_queue_full", Assert.Throws<TradingException>(() => Act(world, player, "produce", "wood")).Code);
        AdvanceTo(world, 3);
        var view = world.GetLiving(player);
        Assert.Equal("grain", view.Job!.Item);
        Assert.Equal(("clothes", 1, "insufficient_inventory"),
            (Assert.Single(view.WorkFailures!).Item, view.WorkFailures![0].RemainingBatches, view.WorkFailures[0].Reason));
        Assert.Equal(97, view.WorkQueue!.Length);
    }

    [Fact]
    public void QueueLimitCountsWaitingBatchesNotEntriesOrTheRunningBatch()
    {
        var (world, player) = QuietWorld();
        var start = Act(world, player, "produce", "grain", 101);
        Assert.Equal(100, start.ActiveWork!.RemainingBatches);
        Assert.Equal("work_queue_full", Assert.Throws<TradingException>(() => Act(world, player, "produce", "wood")).Code);
        world.AdvanceHour();
        var appended = Act(world, player, "produce", "wood");
        Assert.Equal(99, appended.ActiveWork!.RemainingBatches);
        Assert.Equal(1, Assert.Single(appended.WorkQueue!).RemainingBatches);
        Assert.Equal("work_queue_full", Assert.Throws<TradingException>(() => Act(world, player, "produce", "grain", 2)).Code);
        var other = QuietWorld();
        Assert.Equal("work_queue_full", Assert.Throws<TradingException>(() => Act(other.World, other.Player, "produce", "grain", 102)).Code);
    }

    [Fact]
    public void LegacyRunningJobCompletesBeforeNewQueue()
    {
        var (world, player) = QuietWorld();
        Act(world, player, "produce", "grain");
        var snapshot = world.Capture();
        var living = snapshot.Living!;
        var saved = Assert.Single(living.Players);
        var legacy = saved.State with { Job = saved.State.Job! with { Quantity = 16, CompletesHour = 2 }, ActiveWork = null };
        world = new TradingWorld(snapshot with { Living = living with { Players = [saved with { State = legacy }] } });
        Act(world, player, "produce", "wood");
        AdvanceTo(world, 1);
        Assert.Equal(0, Stock(world, player, "grain"));
        AdvanceTo(world, 2);
        Assert.Equal(16, Stock(world, player, "grain"));
        Assert.Equal("wood", world.GetLiving(player).Job!.Item);
        AdvanceTo(world, 3);
        Assert.Equal(6, Stock(world, player, "wood"));
    }

    [Fact]
    public void ValidationRejectsRawGatesAndCyclicDependencies()
    {
        var rules = LivingRules.Default;
        rules.Recipes[0] = rules.Recipes[0] with { Fee = 1 };
        Assert.Equal("invalid_living_rules", Assert.Throws<TradingException>(rules.Validate).Code);
        rules = LivingRules.Default;
        var tool = Array.FindIndex(rules.Recipes, r => r.Item == "farm-tool");
        rules.Recipes[tool] = rules.Recipes[tool] with { Inputs = [new("ration", 1)] };
        Assert.Equal("invalid_living_rules", Assert.Throws<TradingException>(rules.Validate).Code);
    }

    [Fact]
    public void PartialTradeTransfersProducerBatchAndCraftRecordsItsInputsAcrossRestoration()
    {
        var (world, seller) = QuietWorld();
        var buyer = world.AddPlayer();
        Work(world, seller, "produce", "grain");
        var produced = Assert.Single(world.GetLiving(seller).Batches);
        AdvanceTo(world, 7);
        var ask = world.PlaceOrder(seller, "grain", "sell", 5, 100);
        world.PlaceOrder(buyer, "grain", "buy", 2, 100);
        Assert.Equal(3, Assert.Single(world.Orders(seller)).Remaining);
        Assert.Equal(3, world.GetLiving(seller).Inventory.Single(i => i.Item == "grain").AvailableQuantity);
        var bought = Assert.Single(world.GetLiving(buyer).Batches);
        Assert.Equal((produced.Id, seller, 2), (bought.Id, bought.ProducerId!.Value, bought.Quantity));
        Assert.Equal(produced.Id, Assert.Single(Assert.Single(world.TradeHistory(buyer, 0, 1).Trades).Batches!).BatchId);
        world.CancelOrder(seller, ask.Id);
        Work(world, buyer, "produce", "wood");
        Work(world, buyer, "produce", "iron");
        Work(world, buyer, "craft", "farm-tool");
        var job = Assert.IsType<LivingJob>(Act(world, buyer, "craft", "ration").Job);
        Assert.Equal(produced.Id, Assert.Single(job.Inputs).BatchId);
        Assert.Equal(99, Assert.Single(world.GetLiving(buyer).Assets).RemainingHours);
        var json = JsonSerializer.Serialize(world.Capture());
        var restored = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(json)!);
        Assert.Equal(world.Hour, restored.Hour);
        Assert.Equal(job.CompletesHour, restored.GetLiving(buyer).Job!.CompletesHour);
        AdvanceTo(restored, job.CompletesHour);
        var ration = Assert.Single(restored.GetLiving(buyer).Batches, batch => batch.Item == "ration");
        Assert.Equal(produced.Id, Assert.Single(ration.Inputs).BatchId);
        Assert.Equal(1, Assert.Single(restored.GetLiving(buyer).Skills, s => s.Item == "ration").Level);
    }

    [Theory]
    [InlineData(850, 1_000_000, true)]
    [InlineData(849, 1_000_000, false)]
    [InlineData(850, 849, false)]
    public void DailyMealUsesContinuousBookBudgetIncludingFeeAndNeverReplaysOnLoad(long budget, long cash, bool succeeds)
    {
        var (world, seller) = QuietWorld(LivingRules.Default with { MealBudget = budget });
        var buyer = world.AddPlayer();
        var start = world.Capture();
        world = new TradingWorld(start with { Players = start.Players.Select(player => player.Id == buyer
            ? player with { Portfolio = player.Portfolio with { Cash = cash } } : player).ToArray() });
        Work(world, seller, "produce", "grain");
        Work(world, seller, "produce", "wood");
        Work(world, seller, "produce", "iron");
        Work(world, seller, "craft", "farm-tool");
        Work(world, seller, "craft", "ration", 2);
        var due = world.GetLiving(buyer).Status.NextMealHour;
        AdvanceTo(world, due - 1);
        world.PlaceOrder(seller, "ration", "sell", 1, 800);
        var before = world.Portfolio(seller).Cash;
        var restored = new TradingWorld(world.Capture());
        Assert.Null(restored.GetLiving(buyer).Status.LastMealHour);
        restored.AdvanceHour();
        var view = restored.GetLiving(buyer);
        Assert.Equal(succeeds, view.Status.LastMealSatisfied);
        Assert.Equal(due + 24, view.Status.NextMealHour);
        Assert.Equal(succeeds ? cash - 850 : cash, view.Cash);
        Assert.Equal(succeeds ? before + 750 : before, restored.Portfolio(seller).Cash);
        Assert.Equal(succeeds ? 1 : 0, view.LastMealBatches.Length);
        Assert.Equal(0, Stock(restored, buyer, "ration"));
        Assert.Empty(restored.Orders(buyer));
    }

    [Fact]
    public void AutoMealSkipsOwnAskAndPaysTheFirstThirdPartySeller()
    {
        var (world, buyer) = QuietWorld();
        var seller = world.AddPlayer();
        var expensiveSeller = world.AddPlayer();
        MakeRations(world, buyer, 1);
        foreach (var owner in new[] { seller, expensiveSeller }) MakeRations(world, owner, 2);
        var due = world.GetLiving(buyer).Status.NextMealHour;
        AdvanceTo(world, due - 1);
        var own = world.PlaceOrder(buyer, "ration", "sell", 1, 720);
        world.PlaceOrder(expensiveSeller, "ration", "sell", 1, 820);
        world.PlaceOrder(seller, "ration", "sell", 1, 800);
        var cash = world.Portfolio(buyer).Cash;
        var sellerCash = world.Portfolio(seller).Cash;
        world.AdvanceHour();
        var view = world.GetLiving(buyer);
        Assert.True(view.Status.LastMealSatisfied);
        Assert.Equal(cash - 850, view.Cash);
        Assert.Equal(sellerCash + 750, world.Portfolio(seller).Cash);
        Assert.Equal(seller, Assert.Single(view.LastMealBatches).ProducerId);
        Assert.Equal(own.Id, Assert.Single(world.Orders(buyer)).Id);
        Assert.Equal(buyer, Assert.Single(view.Batches, batch => batch.Item == "ration").ProducerId);
        Assert.Single(world.Orders(expensiveSeller));
    }

    [Fact]
    public void CustomMealClockDefersClosedPurchaseWithoutReplayOrCadenceDrift()
    {
        var (world, buyer) = QuietWorld(LivingRules.Default with { MealEveryHours = 16 });
        var seller = world.AddPlayer();
        MakeRations(world, seller, 4);
        Assert.Equal(16, world.GetLiving(buyer).FoodPolicy.MealEveryHours);
        AdvanceTo(world, 48);
        var pending = world.GetLiving(buyer).Status;
        Assert.Equal(32, pending.LastMealHour);
        Assert.Equal(48, pending.PendingMealHour);
        Assert.Equal(64, pending.NextMealHour);
        world = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(JsonSerializer.Serialize(world.Capture()))!);
        Assert.Equal(pending, world.GetLiving(buyer).Status);
        AdvanceTo(world, 54);
        world.PlaceOrder(seller, "ration", "sell", 1, 800);
        world.AdvanceHour();
        var settled = world.GetLiving(buyer).Status;
        Assert.Equal(55, settled.LastMealHour);
        Assert.True(settled.LastMealSatisfied);
        Assert.Null(settled.PendingMealHour);
        Assert.Equal(64, settled.NextMealHour);
        Assert.Single(world.TradeHistory(buyer, 0, 10).Trades);
        world.UpdateLivingRules(world.LivingRules! with { MealEveryHours = 12 });
        Assert.Equal(64, world.GetLiving(buyer).Status.NextMealHour);
        AdvanceTo(world, 64);
        Assert.Equal(76, world.GetLiving(buyer).Status.NextMealHour);
    }

    [Fact]
    public void NewRulesFieldsAreAdditiveForOlderLivingSnapshots()
    {
        var (world, player) = QuietWorld();
        var snapshot = world.Capture();
        var defaults = world.LivingRules!;
        var luxuries = defaults.Catalog.Where(item => item.Kind == LivingItemKind.Luxury).Select(item => item.Id).ToHashSet();
        var olderRules = defaults with { Catalog = defaults.Catalog.Where(item => !luxuries.Contains(item.Id)).ToArray(),
            Recipes = defaults.Recipes.Where(recipe => !luxuries.Contains(recipe.Item)).ToArray() };
        var restoredRules = JsonSerializer.Deserialize<LivingRules>(JsonSerializer.Serialize(olderRules).Replace(",\"MealEveryHours\":24", ""))!;
        Assert.Equal(24, restoredRules.MealEveryHours);
        world = new TradingWorld(snapshot with { Markets = snapshot.Markets.Where(market => !luxuries.Contains(market.Category)).ToArray(),
            Living = snapshot.Living! with { Rules = restoredRules } });
        Assert.DoesNotContain(world.GetLiving(player).Catalog, item => item.Kind == LivingItemKind.Luxury);
        world.UpdateLivingRules(defaults);
        Assert.Equal(3, world.GetLiving(player).Catalog.Count(item => item.Kind == LivingItemKind.Luxury));
        Assert.All(luxuries, item => Assert.Empty(world.History(item)));
        Assert.Equal("invalid_living_rules", Assert.Throws<TradingException>(() => (defaults with { MealEveryHours = 0 }).Validate()).Code);
        Assert.Equal("invalid_living_rules", Assert.Throws<TradingException>(() => (defaults with { MealEveryHours = 169 }).Validate()).Code);
    }

    [Fact]
    public void LuxuryUseLocksThePurchasedUnitUntilStoppedOrExpired()
    {
        var (world, maker) = QuietWorld();
        var buyer = world.AddPlayer();
        foreach (var item in new[] { "jewelry", "decoration", "fine-furnishing" })
            Assert.Equal("insufficient_skill", Assert.Throws<TradingException>(() => Act(world, maker, "craft", item)).Code);
        Work(world, maker, "produce", "wood", 3);
        Work(world, maker, "produce", "cloth", 3);
        Work(world, maker, "produce", "iron", 2);
        Work(world, maker, "craft", "farm-tool");
        Work(world, maker, "craft", "clothes");
        Work(world, maker, "craft", "jewelry");
        Work(world, maker, "craft", "decoration", 2);
        Work(world, maker, "craft", "fine-furnishing");
        Assert.Equal(0, world.GetLiving(maker).Status.SocialStatus);
        var source = world.GetLiving(maker).Batches.First(b => b.Item == "decoration");
        Assert.Equal(2, source.Inputs.Select(input => input.Item).Distinct().Count());
        AdvanceTo(world, 31);
        world.PlaceOrder(maker, "decoration", "sell", 2, 6_000);
        world.PlaceOrder(buyer, "decoration", "buy", 2, 6_000);
        Assert.Equal(0, world.GetLiving(buyer).Status.Esteem);
        var used = Act(world, buyer, "use-luxury", "decoration");
        Assert.Equal(1, used.Status.Esteem);
        Assert.Equal(1, Stock(world, buyer, "decoration"));
        Assert.Equal((source.Id, maker, 1), (used.LastLuxuryUse!.Source.BatchId, used.LastLuxuryUse.Source.ProducerId!.Value,
            used.LastLuxuryUse.Source.Quantity));
        Assert.Equal("luxury_active", Assert.Throws<TradingException>(() => Act(world, buyer, "use-luxury", "decoration")).Code);
        Assert.Equal(1, Stock(world, buyer, "decoration"));
        Assert.Equal(source.ProducedHour + LivingRules.DefaultLuxuryDurabilityHours, used.LastLuxuryUse.ExpiresHour);
        Assert.Equal("asset_unavailable", Assert.Throws<TradingException>(() =>
            Act(world, buyer, "list-used", reference: used.LastLuxuryUse.AssetId!.Value.ToString(CultureInfo.InvariantCulture), price: 6000)).Code);
        world = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(JsonSerializer.Serialize(world.Capture()))!);
        Assert.Equal(used.LastLuxuryUse, world.GetLiving(buyer).LastLuxuryUse);
        Assert.Equal(1, world.GetLiving(buyer).Status.Esteem);
        var stopped = Act(world, buyer, "stop-luxury");
        Assert.Equal(0, stopped.Status.Esteem);
        Assert.Equal(2, Stock(world, buyer, "decoration"));
        Assert.Contains(stopped.Batches, batch => batch.Id == source.Id && batch.ProducedHour == source.ProducedHour &&
            batch.Inputs.SequenceEqual(source.Inputs));
        used = Act(world, buyer, "use-luxury", "decoration");
        AdvanceTo(world, used.LastLuxuryUse!.ExpiresHour);
        Assert.Equal(0, world.GetLiving(buyer).Status.Esteem);
        Assert.Equal(0, Stock(world, buyer, "decoration"));
        Assert.Equal("insufficient_inventory", Assert.Throws<TradingException>(() => Act(world, buyer, "use-luxury", "decoration")).Code);
    }

    [Fact]
    public void LuxuryEsteemRaisesEligibleStatusAndStoppingStartsGraceInsteadOfInstantDemotion()
    {
        var (world, player) = QuietWorld(LivingRules.Default with { StatusPromotionDays = 1, StatusGraceDays = 1 });
        MakeRations(world, player, 5);
        Work(world, player, "produce", "cloth", 2);
        Work(world, player, "craft", "clothes");
        Work(world, player, "craft", "decoration");
        var due = world.GetLiving(player).Status.NextMealHour;
        AdvanceTo(world, due - 1);
        Act(world, player, "equip", "clothes");
        Act(world, player, "use-luxury", "decoration");
        AdvanceTo(world, due + 24);
        Assert.Equal(2, world.GetLiving(player).Status.SocialStatus);
        AdvanceTo(world, due + 71);
        Act(world, player, "stop-luxury");
        AdvanceTo(world, due + 72);
        var grace = world.GetLiving(player).Status;
        Assert.Equal(0, grace.Esteem);
        Assert.Equal(2, grace.SocialStatus);
        Assert.Equal(1, grace.GraceDaysRemaining);
        AdvanceTo(world, due + 96);
        Assert.Equal(1, world.GetLiving(player).Status.SocialStatus);
        Assert.Contains(world.GetLiving(player).Skills, skill => skill.Item == "decoration");
    }

    [Fact]
    public void ExpiringLuxuryCancelsSellOrdersBeforeMatchingAndKeepsUnexpiredBatches()
    {
        var defaults = LivingRules.Default;
        var rules = defaults with { Catalog = defaults.Catalog.Select(item => item.Id == "decoration"
            ? item with { DurabilityHours = 24 } : item).ToArray() };
        var (world, player) = QuietWorld(rules);
        var buyer = world.AddPlayer();
        Work(world, player, "produce", "wood", 2);
        Work(world, player, "produce", "cloth", 2);
        Work(world, player, "craft", "clothes");
        Work(world, player, "craft", "decoration", 2);
        var batches = world.GetLiving(player).Batches.Where(batch => batch.Item == "decoration").ToArray();
        Assert.Equal(2, batches.Length);
        var firstExpiration = batches[0].ProducedHour + 24;
        Assert.Equal(7, firstExpiration % 24);
        AdvanceTo(world, firstExpiration - 1);
        world.PlaceOrder(player, "decoration", "sell", 2, 6_000);
        world.PlaceOrder(buyer, "decoration", "buy", 2, 6_000);
        world = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(JsonSerializer.Serialize(world.Capture()))!);
        world.AdvanceHour();
        Assert.Empty(world.Orders(player));
        Assert.Single(world.Orders(buyer));
        Assert.Equal(0, Stock(world, buyer, "decoration"));
        Assert.Equal(1, Stock(world, player, "decoration"));
        Assert.Equal(batches[1].Id, Assert.Single(world.GetLiving(player).Batches, batch => batch.Item == "decoration").Id);
        AdvanceTo(world, batches[1].ProducedHour + 24);
        Assert.Equal(0, Stock(world, player, "decoration"));
    }

    [Fact]
    public void AMealCannotSpendFrozenCashOrConsumeAReservedRation()
    {
        var (world, player) = QuietWorld(cash: 4_000);
        var seller = world.AddPlayer();
        MakeRations(world, player, 1);
        MakeRations(world, seller, 2);
        var due = world.GetLiving(player).Status.NextMealHour;
        AdvanceTo(world, due - 1);
        world.PlaceOrder(player, "ration", "sell", 1, 880);
        world.PlaceOrder(player, "grain", "buy", 25, 90);
        world.PlaceOrder(seller, "ration", "sell", 1, 800);
        world.AdvanceHour();
        var view = world.GetLiving(player);
        Assert.Equal(2_500, view.Cash);
        Assert.Equal(200, view.AvailableCash);
        Assert.False(view.Status.LastMealSatisfied);
        Assert.Equal(1, Stock(world, player, "ration"));
        Assert.Empty(view.LastMealBatches);
    }

    [Fact]
    public void FineClothesSkillCanBeEarnedWithoutBuyingOrWearingFineClothes()
    {
        var (world, player) = QuietWorld();
        Assert.Equal("insufficient_skill", Assert.Throws<TradingException>(() => Act(world, player, "craft", "fine-clothes")).Code);
        Work(world, player, "produce", "cloth", 2);
        Work(world, player, "produce", "iron");
        Work(world, player, "craft", "clothes");
        Work(world, player, "craft", "fine-clothes");
        Assert.Equal(2, Act(world, player, "equip", "fine-clothes").Status.ClothingTier);
    }

    [Fact]
    public void WornClothingTradesAsTheSameInstanceWithoutRestoringDurability()
    {
        var (world, seller) = QuietWorld();
        var buyer = world.AddPlayer();
        Work(world, seller, "produce", "cloth");
        Work(world, seller, "craft", "clothes");
        var id = Act(world, seller, "equip", "clothes").EquippedClothingId!.Value;
        world.AdvanceHour();
        var reference = id.ToString(CultureInfo.InvariantCulture);
        Assert.Throws<TradingException>(() => Act(world, seller, "list-used", reference: reference, price: 400));
        Act(world, seller, "unequip");
        var listing = Assert.Single(Act(world, seller, "list-used", reference: reference, price: 400).Listings);
        Assert.Equal(99, listing.Asset.RemainingHours);
        Assert.Throws<TradingException>(() => Act(world, buyer, "buy-used", reference: reference, price: 399));
        var purchased = Act(world, buyer, "buy-used", reference: reference, price: 400);
        Assert.Equal(999_600, purchased.Cash);
        Assert.Empty(purchased.Listings);
        Assert.Empty(world.GetLiving(seller).Assets);
        Assert.Equal((id, 99), (Assert.Single(purchased.Assets).Id, purchased.Assets[0].RemainingHours));
        Assert.Equal(seller, purchased.Assets[0].Source!.ProducerId);
        Assert.Equal(id, Act(world, buyer, "equip", reference: reference).EquippedClothingId);
    }

    [Fact]
    public void StatusDemotesOnlyAfterGraceAndDoesNotRemoveSkills()
    {
        var (world, player) = QuietWorld(LivingRules.Default with { StatusPromotionDays = 1, StatusGraceDays = 2 });
        Work(world, player, "produce", "grain");
        Work(world, player, "produce", "wood");
        Work(world, player, "produce", "iron");
        Work(world, player, "produce", "cloth");
        Work(world, player, "craft", "farm-tool");
        Work(world, player, "craft", "ration");
        Work(world, player, "craft", "clothes");
        Act(world, player, "equip", "clothes");
        var due = world.GetLiving(player).Status.NextMealHour;
        AdvanceTo(world, due);
        Assert.Equal(1, world.GetLiving(player).Status.SocialStatus);
        AdvanceTo(world, due + 24);
        Assert.Equal(1, world.GetLiving(player).Status.SocialStatus);
        Assert.Equal(2, world.GetLiving(player).Status.GraceDaysRemaining);
        AdvanceTo(world, due + 72);
        Assert.Equal(0, world.GetLiving(player).Status.SocialStatus);
        Assert.Contains(world.GetLiving(player).Skills, skill => skill.Item == "clothes" && skill.Level == 1);
    }

    [Fact]
    public void ConfiguredHousingSettlesAgainstPlayerAccountsAndPersistsWithTheWorld()
    {
        var (world, player) = QuietWorld(LivingRules.Default with { Housing = HousingConfig.Defaults(365_000, 730_000) });
        var house = world.AddSystemHouse(HousingKind.Plain);
        var view = Act(world, player, "rent-house", reference: house.Id.ToString(CultureInfo.InvariantCulture), price: 6_000);
        Assert.Equal(994_000, view.Cash);
        Assert.Equal(player, Assert.Single(view.Houses).Unit.Lease!.TenantId);
        world = new TradingWorld(world.Capture());
        AdvanceTo(world, view.Status.NextMealHour);
        Assert.Equal(1, world.GetLiving(player).Status.HousingTier);
    }

    [Fact]
    public void HousingProductsUseWorkQueueAndPreserveOriginalRecipeForHourlyRepair()
    {
        var defaults = LivingRules.Default;
        var rules = defaults with
        {
            Housing = HousingConfig.Defaults(32_500, 325_000),
            Catalog = [.. defaults.Catalog, new("loft", "Loft", LivingItemKind.Housing, 1_000, 100, 1)],
            Recipes = [.. defaults.Recipes, new("loft", 1, 4, 10, [new("wood", 3), new("grain", 1)])],
        };
        var (world, player) = QuietWorld(rules);
        Work(world, player, "produce", "wood");
        Work(world, player, "produce", "grain");
        var started = Act(world, player, "craft", "loft");
        Assert.Equal(4, started.Job!.CompletesHour - started.Hour);
        var changed = world.LivingRules!;
        world.UpdateLivingRules(changed with { Recipes = changed.Recipes.Select(recipe => recipe.Item == "loft"
            ? recipe with { Hours = 8, Inputs = [new("wood", 5)] } : recipe).ToArray() });
        world = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(JsonSerializer.Serialize(world.Capture()))!);
        AdvanceTo(world, started.Job.CompletesHour);
        var house = Assert.Single(world.GetLiving(player).Houses).Unit;
        Assert.Equal("loft", house.Item);
        Assert.Equal(100, house.RemainingDurabilityHours);
        Assert.Equal(new[] { new LivingIngredient("wood", 3), new("grain", 1) }, house.Recipe.Inputs);
        Assert.Equal("housing_instance_required", Assert.Throws<TradingException>(() =>
            world.PlaceOrder(player, "loft", "buy", 1, 1_000)).Code);
        var invalid = world.LivingRules!;
        Assert.Equal("invalid_living_rules", Assert.Throws<TradingException>(() => world.UpdateLivingRules(invalid with
        {
            Recipes = invalid.Recipes.Select(recipe => recipe.Item == "clothes"
                ? recipe with { Inputs = [new("loft", 1)] } : recipe).ToArray(),
        })).Code);
        AdvanceTo(world, started.Job.CompletesHour + 50);
        Assert.Null(Assert.Single(world.GetLiving(player).Houses).Repair);
        Assert.Equal("housing_repair_threshold", Assert.Throws<TradingException>(() =>
            Act(world, player, "repair-house", reference: house.Id.ToString(CultureInfo.InvariantCulture))).Code);
        world.AdvanceHour();
        var quote = Assert.Single(world.GetLiving(player).Houses).Repair!.Value;
        Assert.Equal(2, quote.DurationHours);
        Assert.Equal(new[] { new LivingIngredient("wood", 2), new("grain", 1) }, quote.Inputs);
        var repaired = Act(world, player, "repair-house", reference: house.Id.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(world.Hour + 2, Assert.Single(repaired.Houses).Unit.Work!.CompletesAtHour);
        world = new TradingWorld(JsonSerializer.Deserialize<TradingSnapshot>(JsonSerializer.Serialize(world.Capture()))!);
        world.AdvanceHour();
        Assert.NotNull(Assert.Single(world.GetLiving(player).Houses).Unit.Work);
        world.AdvanceHour();
        Assert.Equal(100, Assert.Single(world.GetLiving(player).Houses).Unit.RemainingDurabilityHours);
    }

    [Fact]
    public void BatchOutputLimitsApplyToHousingAndOtherProducts()
    {
        var defaults = LivingRules.Default;
        var rules = defaults with
        {
            Housing = HousingConfig.Defaults(32_500, 325_000),
            Catalog = [.. defaults.Catalog, new("duplex", "Duplex", LivingItemKind.Housing, 1_000, 100, 1)],
            Recipes = [.. defaults.Recipes, new("duplex", 2, 4, 0, [new("wood", 3)])],
        };
        Assert.Equal("invalid_living_rules", Assert.Throws<TradingException>(rules.Validate).Code);
        var valid = defaults with { Recipes = defaults.Recipes.Select(recipe => recipe.Item == "grain"
            ? recipe with { Quantity = 100 } : recipe).ToArray() };
        valid.Validate();
        var invalid = valid with { Recipes = valid.Recipes.Select(recipe => recipe.Item == "grain"
            ? recipe with { Quantity = 101 } : recipe).ToArray() };
        Assert.Equal("invalid_living_rules", Assert.Throws<TradingException>(invalid.Validate).Code);

        var (world, player) = QuietWorld();
        var snapshot = world.Capture();
        var oldRules = snapshot.Living!.Rules with { Recipes = snapshot.Living.Rules.Recipes.Select(recipe => recipe.Item == "grain"
            ? recipe with { Quantity = 101 } : recipe).ToArray() };
        world = new TradingWorld(snapshot with { Living = snapshot.Living with { Rules = oldRules } });
        Assert.Equal("batch_output_limit", Assert.Throws<TradingException>(() => Act(world, player, "produce", "grain")).Code);
        world.UpdateLivingRules(world.LivingRules! with { MealBudget = 2_000 });
        var corrected = world.LivingRules!;
        world.UpdateLivingRules(corrected with { Recipes = corrected.Recipes.Select(recipe => recipe.Item == "grain"
            ? recipe with { Quantity = 100 } : recipe).ToArray() });
        Assert.Equal(100, Act(world, player, "produce", "grain").Job!.Quantity);
    }

    [Fact]
    public void LegacyHousingAndLuxurySnapshotsUpgradeWithoutLosingExistingPropertyOrWork()
    {
        var (world, player) = QuietWorld(LivingRules.Default with { Housing = HousingConfig.Defaults(32_500, 325_000) });
        var listed = world.AddSystemHouse(HousingKind.Plain, 1_000, askingPriceFen: 1_000);
        Act(world, player, "buy-house", reference: listed.Id.ToString(CultureInfo.InvariantCulture), price: 1_000);
        var snapshot = world.Capture();
        var living = snapshot.Living!;
        var oldRules = living.Rules with
        {
            Catalog = living.Rules.Catalog.Where(item => item.Kind != LivingItemKind.Housing)
                .Select(item => item.Kind == LivingItemKind.Luxury ? item with { DurabilityHours = 0 } : item).ToArray(),
            Recipes = living.Rules.Recipes.Where(recipe => !recipe.Item.StartsWith("house-", StringComparison.Ordinal)).ToArray(),
        };
        var oldHouse = Assert.Single(living.Housing!.Houses) with
        {
            RemainingDurabilityHours = null,
            Work = new HousingWork(HousingWorkKind.Repair, 5),
        };
        var old = snapshot with
        {
            Markets = snapshot.Markets.Where(market => !market.Category.StartsWith("house-", StringComparison.Ordinal)).ToArray(),
            Living = living with { Rules = oldRules, Housing = new HousingSnapshot(0, [oldHouse]) },
        };
        var json = JsonSerializer.SerializeToNode(old)!;
        var savedHousing = json["Living"]!["Housing"]!;
        savedHousing.AsObject().Remove("Hour");
        var savedHouse = savedHousing["Houses"]![0]!;
        savedHouse.AsObject().Remove("RemainingDurabilityHours");
        savedHouse["Recipe"]!.AsObject().Remove("OutputQuantity");
        savedHouse["Work"]!.AsObject().Remove("CompletesAtHour");
        world = new TradingWorld(json.Deserialize<TradingSnapshot>()!);
        Assert.Equal(LivingRules.DefaultLuxuryDurabilityHours,
            world.LivingRules!.Catalog.Single(item => item.Id == "decoration").DurabilityHours);
        Assert.Equal(2, world.LivingRules.Catalog.Count(item => item.Kind == LivingItemKind.Housing));
        Assert.Equal(player, Assert.Single(world.GetLiving(player).Houses).Unit.Owner.PlayerId);
        Assert.Contains(world.Quotes(), quote => quote.Category == "house-plain");
        AdvanceTo(world, 5 * 24);
        var completed = Assert.Single(world.GetLiving(player).Houses).Unit;
        Assert.Null(completed.Work);
        Assert.Equal(3_650L * 24, completed.RemainingDurabilityHours);
    }

    [Fact]
    public void BotsProduceCraftConsumeAndTradeInLivingMarkets()
    {
        var world = new TradingWorld(LivingRules.Default);
        AdvanceTo(world, 120);
        var snapshot = world.Capture();
        Assert.Equal(100, snapshot.Bots.Length);
        var bots = snapshot.Living!.Bots;
        Assert.Contains(bots, bot => bot.Skills.Any(skill => skill.Item == "ration"));
        Assert.Contains(bots, bot => bot.Status.LastMealSatisfied == true);
        Assert.Contains(bots, bot => bot.EquippedClothingId is not null);
        Assert.Contains(world.Chart("grain").Candles, candle => candle.Turnover is { } turnover &&
            turnover.Auction + turnover.Buy + turnover.Sell > 0);
        Assert.Contains(bots, bot => bot.Batches.Any(batch =>
            batch.Origin == "production" && batch.ProducedHour > 81 &&
            batch.Item is "grain" or "wood" or "cloth" or "iron"));
        Assert.All(snapshot.Bots, bot => Assert.True(bot.Cash >= 0));
    }

    private static (TradingWorld World, Guid Player) QuietWorld(LivingRules? rules = null, long cash = 1_000_000)
    {
        var world = new TradingWorld(rules ?? LivingRules.Default);
        var player = world.AddPlayer();
        var snapshot = world.Capture();
        return (new TradingWorld(snapshot with { Bots = [], Living = snapshot.Living! with { Bots = [] },
            Players = [snapshot.Players[0] with { Portfolio = new(cash, []) }] }), player);
    }

    private static LivingView Act(TradingWorld world, Guid player, string action, string? item = null,
        int quantity = 1, string? reference = null, long? price = null) => world.ActLiving(player, action, item, reference, quantity, price);

    private static int Stock(TradingWorld world, Guid player, string item) =>
        world.GetLiving(player).Inventory.Single(inventory => inventory.Item == item).Quantity;

    private static void MakeRations(TradingWorld world, Guid player, int quantity)
    {
        Work(world, player, "produce", "grain", (quantity + 3) / 4);
        Work(world, player, "produce", "wood");
        Work(world, player, "produce", "iron");
        Work(world, player, "craft", "farm-tool");
        Work(world, player, "craft", "ration", quantity);
    }

    private static void Work(TradingWorld world, Guid player, string action, string item, int quantity = 1)
    {
        var view = Act(world, player, action, item, quantity);
        while (view.Job is { } job)
        {
            AdvanceTo(world, job.CompletesHour);
            view = world.GetLiving(player);
        }
        Assert.Empty(view.WorkFailures!);
    }

    private static void AdvanceTo(TradingWorld world, long hour)
    {
        while (world.Hour < hour) world.AdvanceHour();
    }
}
