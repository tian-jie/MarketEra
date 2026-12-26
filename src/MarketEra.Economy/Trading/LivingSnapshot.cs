namespace MarketEra.Economy.Trading;

public sealed record LivingBatch(long Id, string Item, int Quantity, long ProducedHour,
    Guid? ProducerId, int? ProducerBotIndex, string Origin, LivingBatchInput[] Inputs, int DurabilityHours = 0);
public sealed record LivingBatchInput(long BatchId, string Item, int Quantity, Guid? ProducerId = null,
    int? ProducerBotIndex = null, long? ProducedHour = null, string? Origin = null);
public sealed record LivingJob(string Item, int Quantity, long StartedHour, long CompletesHour, long Fee,
    LivingBatchInput[] Inputs, long? ToolId, int DurabilityHours, LivingRecipe? HousingRecipe = null, LivingItem? HousingItem = null);
public sealed record LivingWork(int Id, string Item, int RemainingBatches);
public sealed record LivingWorkFailure(int Id, string Item, int RemainingBatches, string Reason);
public sealed record LivingAsset(long Id, string Item, long BatchId, int RemainingHours, int DesignHours,
    long? AskingPrice = null, LivingBatchInput? Source = null);
public sealed record LivingListing(LivingAsset Asset, Guid? SellerId, int? SellerBotIndex);
public sealed record LivingSkill(string Item, int Level);
public sealed record LivingInventory(string Item, int Quantity, int AvailableQuantity);
public sealed record LivingView(long Hour, long Cash, long AvailableCash, LivingItem[] Catalog, LivingRecipe[] Recipes,
    LivingInventory[] Inventory, LivingBatch[] Batches, LivingJob? Job, LivingAsset[] Assets,
    LivingListing[] Listings, LivingHouseView[] Houses,
    LivingHousePlan[] HouseRules, Guid PlayerId = default,
    LivingWork? ActiveWork = null, LivingWork[]? WorkQueue = null, LivingWorkFailure[]? WorkFailures = null,
    long OmittedWorkFailures = 0, long? ServerTime = null, long? WorkCompletesAt = null);
public sealed record LivingHouseView(HousingUnit Unit, HousingRentQuote? Rent, HousingRepairQuote? Repair);
public sealed record LivingHousePlan(HousingKind Kind, HousingPlan Plan, int DaysPerMonth, string? Item = null, string? Name = null);

public sealed record LivingAccountSnapshot(LivingBatch[] Batches, LivingJob? Job, LivingAsset[] Assets,
    LivingSkill[]? Skills = null,
    LivingWork? ActiveWork = null, LivingWork[]? WorkQueue = null, int LastWorkId = 0,
    LivingWorkFailure[]? WorkFailures = null, long OmittedWorkFailures = 0, string? BotProductionTarget = null,
    bool BotFunding = false, BotQuoteStreak[]? BotQuoteStreaks = null, int BotFundingIdleHours = 0,
    int? BotFundingStockMark = null, bool Dormant = false);
public sealed record BotQuoteStreak(string Item, int Hours);
public sealed record LivingPlayerSnapshot(Guid PlayerId, LivingAccountSnapshot State);
public sealed record CityConsumptionSnapshot(int Population, int RationsNeeded, int ClothesNeeded,
    long RationsConsumed, long ClothesConsumed, long? ClothesCycleAnchorHour = null);
public sealed record TradingCityOverview(long Hour, int Population, CityWarehouseStock[] Warehouse,
    int BotTarget = 160, string ResidentRatio = "1", int ActiveBots = 0, int DormantBots = 0);
public sealed record CityWarehouseStock(string Item, int Quantity, int DailyDemand, int PendingDemand, int ReserveTarget);
public sealed record CityWarehouseOpening(int Rations, int Clothes, long RationsConsumed, long ClothesConsumed);
public sealed record CityWarehouseFlows(long RationsReceived, long RationsIssued, long ClothesReceived, long ClothesIssued);
public sealed record LivingSnapshot(LivingRules Rules, LivingPlayerSnapshot[] Players, LivingAccountSnapshot[] Bots,
    long LastBatchId, long LastAssetId, HousingSnapshot? Housing = null, CityConsumptionSnapshot? City = null,
    CityWarehouseOpening? CityOpening = null, int BotTarget = 160, int ResidentRatioTenThousandths = 10_000);
