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
    long? AskingPrice = null, LivingBatchInput? Source = null, LivingBatch? OriginalBatch = null, decimal? OriginalCost = null);
public sealed record LivingListing(LivingAsset Asset, Guid? SellerId, int? SellerBotIndex);
public sealed record LivingSkill(string Item, int Level);
public sealed record LivingStatus(int Mood, int FoodTier, int ClothingTier, int HousingTier, int NeedLevel,
    int Appearance, int SocialStatus, int PromotionDays, int GraceDaysRemaining, long NextMealHour,
    long? LastMealHour, bool? LastMealSatisfied, int Esteem = 0, long? PendingMealHour = null);
public sealed record LivingInventory(string Item, int Quantity, int AvailableQuantity);
public sealed record LivingView(long Hour, long Cash, long AvailableCash, LivingItem[] Catalog, LivingRecipe[] Recipes,
    LivingInventory[] Inventory, LivingBatch[] Batches, LivingJob? Job, LivingAsset[] Assets,
    long? EquippedClothingId, LivingListing[] Listings, LivingSkill[] Skills, LivingStatus Status,
    LivingBatchInput[] LastMealBatches, LivingFoodPolicy FoodPolicy, LivingHouseView[] Houses,
    LivingHousePlan[] HouseRules, Guid PlayerId = default, LivingLuxuryUse? LastLuxuryUse = null,
    LivingWork? ActiveWork = null, LivingWork[]? WorkQueue = null, LivingWorkFailure[]? WorkFailures = null,
    long OmittedWorkFailures = 0, long? ServerTime = null, long? WorkCompletesAt = null);
public sealed record LivingLuxuryUse(long UsedHour, long ExpiresHour, LivingBatchInput Source, long? AssetId = null);
public sealed record LivingFoodPolicy(long MealBudget, int MealEveryHours = 24, string Staple = "ration");
public sealed record LivingHouseView(HousingUnit Unit, HousingRentQuote? Rent, HousingRepairQuote? Repair);
public sealed record LivingHousePlan(HousingKind Kind, HousingPlan Plan, int DaysPerMonth, string? Item = null, string? Name = null);

public sealed record LivingAccountSnapshot(LivingBatch[] Batches, LivingJob? Job, LivingAsset[] Assets,
    long? EquippedClothingId, LivingSkill[] Skills, LivingStatus Status, int BonusFoodTier = 0,
    LivingBatchInput[]? LastMealBatches = null, LivingLuxuryUse? LastLuxuryUse = null,
    LivingWork? ActiveWork = null, LivingWork[]? WorkQueue = null, int LastWorkId = 0,
    LivingWorkFailure[]? WorkFailures = null, long OmittedWorkFailures = 0);
public sealed record LivingPlayerSnapshot(Guid PlayerId, LivingAccountSnapshot State);
public sealed record LivingSnapshot(LivingRules Rules, LivingPlayerSnapshot[] Players, LivingAccountSnapshot[] Bots,
    long LastBatchId, long LastAssetId, HousingSnapshot? Housing = null);
