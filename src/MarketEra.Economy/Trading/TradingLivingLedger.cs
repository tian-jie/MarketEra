namespace MarketEra.Economy.Trading;

public sealed partial class TradingWorld
{
    private bool TracksDurability(string item) => _livingItems[item].DurabilityHours > 0;

    private int DesignDurability(string item) => _livingItems[item].DurabilityHours;

    private static bool IsClothingHourInput(string item) => item == "clothes";

    private static int TradableUnits(Account account, string item) =>
        account.Holdings.GetValueOrDefault(item).Quantity;

    private static int AvailableUnits(Account account, string item) =>
        TradableUnits(account, item) - account.ReservedSells.GetValueOrDefault(item);

    private long UnfrozenDurabilityHours(Account account, string item)
    {
        var life = account.Living!;
        var design = DesignDurability(item);
        var fromAssets = life.Assets.Values.Where(asset => asset.Item == item && asset.AskingPrice is null)
            .Sum(asset => (long)asset.RemainingHours);
        return fromAssets + (long)AvailableUnits(account, item) * design;
    }

    private int? InventoryRemainingHours(Account account, string item)
    {
        if (!TracksDurability(item)) return null;
        var hours = UnfrozenDurabilityHours(account, item);
        return hours == 0 ? null : checked((int)Math.Min(hours, int.MaxValue));
    }

    private bool IsFullyWornAsset(LivingAsset asset) => asset.RemainingHours < asset.DesignHours;

    private void RecordLedgerBatch(Account account, string item, int quantity, long createdHour, long? startedHour, long? finishedHour)
    {
        account.Living!.Ledger.Add(new(checked(++_lastBatchId), item, quantity, createdHour, startedHour, finishedHour));
    }

    private void FinishLedgerBatch(Account account, long ledgerBatchId, long finishedHour)
    {
        var life = account.Living!;
        var index = life.Ledger.FindIndex(batch => batch.Id == ledgerBatchId);
        if (index < 0) return;
        var batch = life.Ledger[index];
        life.Ledger[index] = batch with { FinishedHour = finishedHour };
    }

    private void CreditHolding(Account owner, string item, int quantity)
    {
        var held = owner.Holdings.GetValueOrDefault(item).Quantity;
        owner.Holdings[item] = (checked(held + quantity), null);
    }

    private void DeductHolding(Account account, string item, int quantity)
    {
        var (held, basis) = account.Holdings[item];
        var remaining = held - quantity;
        if (remaining == 0) account.Holdings.Remove(item);
        else account.Holdings[item] = (remaining, basis is { } cost ? ProportionalCost(cost, remaining, held) : null);
    }

    private bool HasDurabilityHours(Account account, string item, long required)
    {
        var life = account.Living!;
        required -= life.Assets.Values.Where(asset => asset.Item == item && asset.AskingPrice is null)
            .Sum(asset => (long)asset.RemainingHours);
        if (required <= 0) return true;
        var design = DesignDurability(item);
        required -= (long)AvailableUnits(account, item) * design;
        return required <= 0;
    }

    private long? SpendDurabilityHours(Account account, string item, long required) =>
        SpendDurabilityHours(account, item, required, lockRemainingTool: false);

    private long? SpendDurabilityHours(Account account, string item, long required, bool lockRemainingTool)
    {
        var life = account.Living!;
        var used = life.Assets.Values.Where(asset => asset.Item == item && asset.AskingPrice is null)
            .OrderBy(asset => asset.RemainingHours).ThenBy(asset => asset.Id).ToArray();
        foreach (var asset in used)
        {
            var spend = (int)Math.Min(required, asset.RemainingHours);
            var keepPartial = lockRemainingTool && required > spend && spend < asset.RemainingHours;
            Wear(life, asset, spend, keepPartial);
            required -= spend;
            if (required == 0)
                return lockRemainingTool && life.Assets.ContainsKey(asset.Id) ? asset.Id : null;
        }
        while (required > 0)
        {
            var asset = OpenDurabilityAsset(account, item);
            var wear = (int)Math.Min(required, asset.RemainingHours);
            var keepPartial = lockRemainingTool && required > wear && wear < asset.RemainingHours;
            Wear(life, asset, wear, keepPartial);
            required -= wear;
            if (required == 0 && lockRemainingTool && life.Assets.ContainsKey(asset.Id))
                return asset.Id;
        }
        return null;
    }

    private LivingAsset OpenDurabilityAsset(Account account, string item)
    {
        DeductHolding(account, item, 1);
        var design = DesignDurability(item);
        var asset = new LivingAsset(checked(++_lastAssetId), item, design, design);
        account.Living!.Assets.Add(asset.Id, asset);
        return asset;
    }

    private static bool Wear(LivingAccount life, LivingAsset asset, int hours, bool keep = false)
    {
        if (asset.RemainingHours <= hours && !keep)
        {
            life.Assets.Remove(asset.Id);
            return false;
        }
        life.Assets[asset.Id] = asset with { RemainingHours = Math.Max(0, asset.RemainingHours - hours) };
        return keep || asset.RemainingHours > hours;
    }

    private void RecordTradeLedger(Account account, string item, int quantity, long hour) =>
        RecordLedgerBatch(account, item, quantity, hour, hour, hour);

    private static void ClearLegacyListings(LivingAccount life)
    {
        foreach (var (id, asset) in life.Assets.ToArray())
            if (asset.AskingPrice is not null)
                life.Assets[id] = asset with { AskingPrice = null };
    }

    private void EnsureJobLedger(Account account, LivingJob job)
    {
        if (job.LedgerBatchId is not null) return;
        var id = checked(++_lastBatchId);
        account.Living!.Ledger.Add(new(id, job.Item, job.Quantity, job.StartedHour, job.StartedHour, null));
        account.Living.Job = job with { LedgerBatchId = id };
    }

    private sealed class LivingAccount
    {
        public List<LivingBatch> Ledger { get; } = [];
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