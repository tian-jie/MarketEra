namespace MarketEra.Economy.Trading;

public enum LivingProductionStatus
{
    Done = 0,
    Queued = 1,
    Running = 2,
    Failed = 3,
}

public sealed record LivingBatch(
    long Id, string Item, int Quantity, long CreatedHour, long? StartedHour, long? FinishedHour,
    LivingProductionStatus Status = LivingProductionStatus.Done,
    int? QueuePosition = null,
    long? PlannedEndHour = null,
    int WorkId = 0,
    string? FailureReason = null)
{
    public static LivingBatch Completed(long id, string item, int quantity, long hour) =>
        new(id, item, quantity, hour, hour, hour, LivingProductionStatus.Done);

    public static LivingBatch InProgress(long id, string item, int quantity, long startedHour, long plannedEndHour) =>
        new(id, item, quantity, startedHour, startedHour, null, LivingProductionStatus.Running,
            null, plannedEndHour);

    public static LivingBatch Queued(long id, string item, int outputQuantity, long createdHour, int queuePosition, int workId) =>
        new(id, item, outputQuantity, createdHour, null, null, LivingProductionStatus.Queued, queuePosition, null, workId);

    public static LivingBatch Legacy(long id, string item, int quantity, long producedHour, Guid? producerId = null,
        int? producerBotIndex = null, string? origin = null, LivingBatchInput[]? inputs = null, int durabilityHours = 0) =>
        Completed(id, item, quantity, producedHour);

    public bool IsActiveProduction => Status is LivingProductionStatus.Running
        || (StartedHour is not null && FinishedHour is null && Status is not LivingProductionStatus.Failed);
}

public sealed record LivingJob(string Item, int Quantity, long StartedHour, long CompletesHour, long Fee,
    long? ToolId, int DurabilityHours, LivingRecipe? HousingRecipe = null, LivingItem? HousingItem = null,
    long? LedgerBatchId = null);

public sealed record LivingWork(int Id, string Item, int RemainingBatches);
public sealed record LivingWorkFailure(int Id, string Item, int RemainingBatches, string Reason);
public sealed record LivingAsset(long Id, string Item, int RemainingHours, int DesignHours,
    long? AskingPrice = null);
public sealed record LivingListing(LivingAsset Asset, Guid? SellerId, int? SellerBotIndex);
public sealed record LivingSkill(string Item, int Level);
public sealed record LivingInventory(string Item, int Quantity, int AvailableQuantity, int? RemainingDurabilityHours = null);
public sealed record LivingView(long Hour, long Cash, long AvailableCash, LivingItem[] Catalog, LivingRecipe[] Recipes,
    LivingInventory[] Inventory, LivingBatch[] Batches, LivingJob? Job, LivingAsset[] Assets,
    LivingListing[] Listings, LivingHouseView[] Houses,
    LivingHousePlan[] HouseRules, Guid PlayerId = default,
    LivingWorkFailure[]? WorkFailures = null,
    long OmittedWorkFailures = 0, long? ServerTime = null, long? WorkCompletesAt = null);
public sealed record LivingHouseView(HousingUnit Unit, HousingRentQuote? Rent, HousingRepairQuote? Repair);
public sealed record LivingHousePlan(HousingKind Kind, HousingPlan Plan, int DaysPerMonth, string? Item = null, string? Name = null);

public sealed record LivingAccountSnapshot(LivingBatch[] Batches, LivingJob? Job, LivingAsset[] Assets,
    LivingSkill[]? Skills = null,
    int LastWorkId = 0,
    LivingWorkFailure[]? WorkFailures = null, long OmittedWorkFailures = 0, string? BotProductionTarget = null,
    bool BotFunding = false, BotQuoteStreak[]? BotQuoteStreaks = null, int BotFundingIdleHours = 0,
    int? BotFundingStockMark = null, bool Dormant = false);

public sealed record BotQuoteStreak(string Item, int Hours);
public sealed record LivingPlayerSnapshot(Guid PlayerId, LivingAccountSnapshot State);
public sealed record CityFloatingDemandState(string Item, int Needed, long Consumed, int RemainderMilli);
public sealed record CityConsumptionSnapshot(int Population, int RationsNeeded, int ClothesNeeded,
    long RationsConsumed, long ClothesConsumed, long? ClothesCycleAnchorHour = null,
    long? FloatingDemandAnchorHour = null, CityFloatingDemandState[]? FloatingGoods = null);
public sealed record TradingCityOverview(long Hour, int Population, CityWarehouseStock[] Warehouse,
    int BotTarget = 160, string ResidentRatio = "1", int ActiveBots = 0, int DormantBots = 0,
    string CityId = "00000000-0000-0000-0000-000000000001");
public sealed record CityWarehouseStock(string Item, int Quantity, decimal DailyDemand, int PendingDemand, int ReserveTarget);
public sealed record CityWarehouseOpening(int Rations, int Clothes, long RationsConsumed, long ClothesConsumed,
    int FineRation = 0, int FineClothes = 0, int Jewelry = 0, int Decoration = 0, int FineFurnishing = 0,
    long FineRationConsumed = 0, long FineClothesConsumed = 0, long JewelryConsumed = 0,
    long DecorationConsumed = 0, long FineFurnishingConsumed = 0);
public sealed record CityWarehouseFlows(long RationsReceived, long RationsIssued, long ClothesReceived, long ClothesIssued,
    long? FineRationReceived = null, long? FineRationIssued = null, long? FineClothesReceived = null, long? FineClothesIssued = null,
    long? JewelryReceived = null, long? JewelryIssued = null, long? DecorationReceived = null, long? DecorationIssued = null,
    long? FineFurnishingReceived = null, long? FineFurnishingIssued = null);
public sealed record LivingSnapshot(LivingRules Rules, LivingPlayerSnapshot[] Players, LivingAccountSnapshot[] Bots,
    long LastBatchId, long LastAssetId, HousingSnapshot? Housing = null, CityConsumptionSnapshot? City = null,
    CityWarehouseOpening? CityOpening = null, int BotTarget = 160, int ResidentRatioTenThousandths = 10_000);