using System.Text.Json;
using MarketEra.Economy.Trading;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Data;

internal static class LivingRuntimeRows
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<LivingWorldRow>(e =>
        {
            e.ToTable("living_world");
            e.HasKey(x => x.WorldId);
            e.Property(x => x.WorldId).ValueGeneratedNever();
            e.HasOne<TradingWorldRow>().WithOne().HasForeignKey<LivingWorldRow>(x => x.WorldId);
        });
        model.Entity<LivingFloatingGoodRow>(e =>
        {
            e.ToTable("living_floating_goods");
            e.HasKey(x => new { x.WorldId, x.Item });
            e.HasOne<TradingWorldRow>().WithMany().HasForeignKey(x => x.WorldId);
        });
        model.Entity<LivingHumanMetaRow>(e =>
        {
            e.ToTable("living_human_meta");
            e.HasKey(x => new { x.WorldId, x.PlayerId });
            e.HasOne<TradingWorldRow>().WithMany().HasForeignKey(x => x.WorldId);
        });
        model.Entity<LivingBatchRow>(e =>
        {
            e.ToTable("living_batches");
            e.HasKey(x => new { x.WorldId, x.PlayerId, x.BatchId });
            e.HasIndex(x => new { x.WorldId, x.PlayerId, x.Position });
            e.HasOne<TradingWorldRow>().WithMany().HasForeignKey(x => x.WorldId);
        });
        model.Entity<LivingAssetRow>(e =>
        {
            e.ToTable("living_assets");
            e.HasKey(x => new { x.WorldId, x.PlayerId, x.Position });
            e.HasOne<TradingWorldRow>().WithMany().HasForeignKey(x => x.WorldId);
        });
        model.Entity<LivingWorkQueueRow>(e =>
        {
            e.ToTable("living_work_queue");
            e.HasKey(x => new { x.WorldId, x.PlayerId, x.Position });
            e.HasOne<TradingWorldRow>().WithMany().HasForeignKey(x => x.WorldId);
        });
        model.Entity<LivingWorkFailureRow>(e =>
        {
            e.ToTable("living_work_failures");
            e.HasKey(x => new { x.WorldId, x.PlayerId, x.Position });
            e.HasOne<TradingWorldRow>().WithMany().HasForeignKey(x => x.WorldId);
        });
        model.Entity<LivingSkillRow>(e =>
        {
            e.ToTable("living_skills");
            e.HasKey(x => new { x.WorldId, x.PlayerId, x.Item });
            e.HasOne<TradingWorldRow>().WithMany().HasForeignKey(x => x.WorldId);
        });
    }

    internal static async Task ApplyAsync(WorldDbContext db, LivingSnapshot? next, LivingSnapshot? previous)
    {
        db.Sync(World(next), World(previous), row => row.WorldId);
        db.Sync(Floating(next), Floating(previous), row => (row.WorldId, row.Item));
        db.Sync(HumanMeta(next), HumanMeta(previous), row => (row.WorldId, row.PlayerId));
        await SyncBatchesAsync(db, Batches(next));
        db.Sync(Assets(next), Assets(previous), row => (row.WorldId, row.PlayerId, row.Position));
        db.Sync(Failures(next), Failures(previous), row => (row.WorldId, row.PlayerId, row.Position));
        db.Sync(Skills(next), Skills(previous), row => (row.WorldId, row.PlayerId, row.Item));
    }

    private static async Task SyncBatchesAsync(WorldDbContext db, IEnumerable<LivingBatchRow> next)
    {
        var nextRows = next.ToArray();
        var nextIds = nextRows.Select(row => row.BatchId).ToHashSet();
        var existing = await db.Set<LivingBatchRow>().Where(row => row.WorldId == TradingWorldRow.SingletonId).ToListAsync();
        var set = db.Set<LivingBatchRow>();
        foreach (var row in nextRows)
        {
            var dbRow = existing.Find(stored => stored.BatchId == row.BatchId);
            if (dbRow is null)
            {
                set.Add(row);
                continue;
            }

            if (EqualityComparer<LivingBatchRow>.Default.Equals(dbRow, row)) continue;
            if (dbRow.WorldId != row.WorldId || dbRow.PlayerId != row.PlayerId || dbRow.Position != row.Position)
            {
                set.Remove(dbRow);
                set.Add(row);
                continue;
            }

            db.Entry(dbRow).CurrentValues.SetValues(row);
        }

        foreach (var dbRow in existing)
        {
            if (!nextIds.Contains(dbRow.BatchId))
                set.Remove(dbRow);
        }
    }

    internal static async Task<LivingRuntime?> ReadAsync(WorldDbContext db, int worldId, IReadOnlyList<Guid> botPlayerIds)
    {
        var world = await db.Set<LivingWorldRow>().AsNoTracking().SingleOrDefaultAsync(row => row.WorldId == worldId);
        if (world is null) return null;
        var floating = await db.Set<LivingFloatingGoodRow>().AsNoTracking().Where(row => row.WorldId == worldId)
            .OrderBy(row => row.Position).ToArrayAsync();
        var meta = await db.Set<LivingHumanMetaRow>().AsNoTracking().Where(row => row.WorldId == worldId).ToArrayAsync();
        var metaLookup = meta.ToDictionary(row => row.PlayerId);
        var batches = (await db.Set<LivingBatchRow>().AsNoTracking().Where(row => row.WorldId == worldId)
            .OrderBy(row => row.Position).ToArrayAsync()).ToLookup(row => row.PlayerId);
        var assets = (await db.Set<LivingAssetRow>().AsNoTracking().Where(row => row.WorldId == worldId)
            .OrderBy(row => row.Position).ToArrayAsync()).ToLookup(row => row.PlayerId);
        var failures = (await db.Set<LivingWorkFailureRow>().AsNoTracking().Where(row => row.WorldId == worldId)
            .OrderBy(row => row.Position).ToArrayAsync()).ToLookup(row => row.PlayerId);
        var skills = (await db.Set<LivingSkillRow>().AsNoTracking().Where(row => row.WorldId == worldId)
            .OrderBy(row => row.Position).ToArrayAsync()).ToLookup(row => row.PlayerId);

        LivingAccountSnapshot Account(Guid playerId, bool isHuman)
        {
            metaLookup.TryGetValue(playerId, out var actor);
            var batchArray = batches[playerId].Select(ToLivingBatch).ToArray();
            return new(
                batchArray,
                null,
                assets[playerId].Select(row => new LivingAsset(row.AssetId, row.Item, row.RemainingHours, row.DesignHours,
                    row.AskingPrice)).ToArray(),
                isHuman && skills[playerId].Any() ? skills[playerId].Select(row => new LivingSkill(row.Item, row.Level)).ToArray() : null,
                actor?.LastWorkId ?? 0,
                isHuman && actor?.KeepWorkFailures == true
                    ? failures[playerId].Select(row => new LivingWorkFailure(row.WorkId, row.Item, row.RemainingBatches, row.Reason)).ToArray()
                    : null,
                actor?.OmittedWorkFailures ?? 0,
                null, false, null, 0, null, false);
        }

        var players = meta.OrderBy(row => row.Position).Select(row => new LivingPlayerSnapshot(row.PlayerId, Account(row.PlayerId, true))).ToArray();
        var botSnapshots = botPlayerIds.Select(id => Account(id, false)).ToArray();
        var city = world.HasCity ? new CityConsumptionSnapshot(world.CityPopulation, world.CityRationsNeeded, world.CityClothesNeeded,
            world.CityRationsConsumed, world.CityClothesConsumed, world.ClothesCycleAnchorHour, world.FloatingDemandAnchorHour,
            floating.Length == 0 ? null : floating.Select(row => new CityFloatingDemandState(row.Item, row.Needed, row.Consumed, row.RemainderMilli)).ToArray()) : null;
        var opening = world.HasOpening ? new CityWarehouseOpening(world.OpenRations, world.OpenClothes, world.OpenRationsConsumed,
            world.OpenClothesConsumed, world.OpenFineRation, world.OpenFineClothes, world.OpenJewelry, world.OpenDecoration,
            world.OpenFineFurnishing, world.OpenFineRationConsumed, world.OpenFineClothesConsumed, world.OpenJewelryConsumed,
            world.OpenDecorationConsumed, world.OpenFineFurnishingConsumed) : null;
        var housing = world.HousingJson is null ? null : JsonSerializer.Deserialize<HousingSnapshot>(world.HousingJson, Json);
        return new(players, botSnapshots, world.LastBatchId, world.LastAssetId, housing, city, opening, world.BotTarget,
            world.ResidentRatioTenThousandths);
    }

    private static LivingBatch ToLivingBatch(LivingBatchRow row) => new(row.BatchId, row.Item, row.Quantity,
        row.CreatedHour, row.StartedHour, row.FinishedHour, (LivingProductionStatus)row.Status, row.QueuePosition,
        row.PlannedEndHour, row.WorkId, row.FailureReason);

    private static LivingWorldRow[] World(LivingSnapshot? living)
    {
        if (living is null) return [];
        var city = living.City;
        var opening = living.CityOpening;
        return [new(TradingWorldRow.SingletonId, living.LastBatchId, living.LastAssetId, living.BotTarget,
            living.ResidentRatioTenThousandths, living.Housing is null ? null : JsonSerializer.Serialize(living.Housing, Json),
            city is not null, city?.Population ?? 0, city?.RationsNeeded ?? 0, city?.ClothesNeeded ?? 0,
            city?.RationsConsumed ?? 0, city?.ClothesConsumed ?? 0, city?.ClothesCycleAnchorHour, city?.FloatingDemandAnchorHour,
            opening is not null, opening?.Rations ?? 0, opening?.Clothes ?? 0, opening?.RationsConsumed ?? 0, opening?.ClothesConsumed ?? 0,
            opening?.FineRation ?? 0, opening?.FineClothes ?? 0, opening?.Jewelry ?? 0, opening?.Decoration ?? 0,
            opening?.FineFurnishing ?? 0, opening?.FineRationConsumed ?? 0, opening?.FineClothesConsumed ?? 0,
            opening?.JewelryConsumed ?? 0, opening?.DecorationConsumed ?? 0, opening?.FineFurnishingConsumed ?? 0)];
    }

    private static IEnumerable<LivingFloatingGoodRow> Floating(LivingSnapshot? living) =>
        (living?.City?.FloatingGoods ?? []).Select((good, position) => new LivingFloatingGoodRow(TradingWorldRow.SingletonId,
            good.Item, position, good.Needed, good.Consumed, good.RemainderMilli));

    private static IEnumerable<LivingHumanMetaRow> HumanMeta(LivingSnapshot? living)
    {
        if (living is null) yield break;
        for (var i = 0; i < living.Players.Length; i++)
        {
            var player = living.Players[i];
            var state = player.State;
            yield return new(TradingWorldRow.SingletonId, player.PlayerId, i, state.LastWorkId, state.OmittedWorkFailures,
                false, state.WorkFailures is not null);
        }
    }

    private static IEnumerable<LivingBatchRow> Batches(LivingSnapshot? living)
    {
        if (living is null) yield break;
        foreach (var player in living.Players)
        foreach (var (batch, position) in player.State.Batches.Select((batch, position) => (batch, position)))
            yield return ToBatchRow(player.PlayerId, batch, position);
        for (var index = 0; index < living.Bots.Length; index++)
        foreach (var (batch, position) in living.Bots[index].Batches.Select((batch, position) => (batch, position)))
            yield return ToBatchRow(TradingParticipantIds.BotPlayerId(index), batch, position);
    }

    private static LivingBatchRow ToBatchRow(Guid playerId, LivingBatch batch, int position) => new(
        TradingWorldRow.SingletonId, playerId, batch.Id, position, batch.Item, batch.Quantity, batch.CreatedHour,
        batch.StartedHour, batch.FinishedHour, (int)batch.Status, batch.QueuePosition, batch.PlannedEndHour, batch.WorkId,
        batch.FailureReason);

    private static IEnumerable<LivingAssetRow> Assets(LivingSnapshot? living)
    {
        if (living is null) yield break;
        foreach (var player in living.Players)
        foreach (var (asset, position) in player.State.Assets.Select((asset, position) => (asset, position)))
            yield return new LivingAssetRow(TradingWorldRow.SingletonId, player.PlayerId, asset.Id, position, asset.Item,
                asset.Id, asset.RemainingHours, asset.DesignHours, asset.AskingPrice);
        for (var index = 0; index < living.Bots.Length; index++)
        foreach (var (asset, position) in living.Bots[index].Assets.Select((asset, position) => (asset, position)))
            yield return new LivingAssetRow(TradingWorldRow.SingletonId, TradingParticipantIds.BotPlayerId(index),
                asset.Id, position, asset.Item, asset.Id, asset.RemainingHours, asset.DesignHours, asset.AskingPrice);
    }

    private static IEnumerable<LivingWorkFailureRow> Failures(LivingSnapshot? living) =>
        (living?.Players ?? []).SelectMany(player =>
            (player.State.WorkFailures ?? []).Select((failure, position) => new LivingWorkFailureRow(TradingWorldRow.SingletonId,
                player.PlayerId, position, failure.Id, failure.Item, failure.RemainingBatches, failure.Reason)));

    private static IEnumerable<LivingSkillRow> Skills(LivingSnapshot? living) =>
        (living?.Players ?? []).SelectMany(player =>
            (player.State.Skills ?? []).Select((skill, position) => new LivingSkillRow(TradingWorldRow.SingletonId,
                player.PlayerId, skill.Item, skill.Level, position)));
}

internal readonly record struct LivingRuntime(LivingPlayerSnapshot[] Players, LivingAccountSnapshot[] BotSnapshots,
    long LastBatchId, long LastAssetId, HousingSnapshot? Housing, CityConsumptionSnapshot? City,
    CityWarehouseOpening? CityOpening, int BotTarget, int ResidentRatioTenThousandths);

internal sealed record LivingWorldRow(int WorldId, long LastBatchId, long LastAssetId, int BotTarget, int ResidentRatioTenThousandths,
    string? HousingJson, bool HasCity, int CityPopulation, int CityRationsNeeded, int CityClothesNeeded, long CityRationsConsumed,
    long CityClothesConsumed, long? ClothesCycleAnchorHour, long? FloatingDemandAnchorHour, bool HasOpening, int OpenRations,
    int OpenClothes, long OpenRationsConsumed, long OpenClothesConsumed, int OpenFineRation, int OpenFineClothes, int OpenJewelry,
    int OpenDecoration, int OpenFineFurnishing, long OpenFineRationConsumed, long OpenFineClothesConsumed, long OpenJewelryConsumed,
    long OpenDecorationConsumed, long OpenFineFurnishingConsumed);

internal sealed record LivingFloatingGoodRow(int WorldId, string Item, int Position, int Needed, long Consumed, int RemainderMilli);

internal sealed record LivingHumanMetaRow(int WorldId, Guid PlayerId, int Position, int LastWorkId, long OmittedWorkFailures,
    bool KeepWorkQueue, bool KeepWorkFailures);

internal sealed record LivingBatchRow(int WorldId, Guid PlayerId, long BatchId, int Position, string Item, int Quantity,
    long CreatedHour, long? StartedHour, long? FinishedHour, int Status, int? QueuePosition, long? PlannedEndHour,
    int WorkId, string? FailureReason);

internal sealed record LivingAssetRow(int WorldId, Guid PlayerId, long AssetId, int Position, string Item, long BatchId,
    int RemainingHours, int DesignHours, long? AskingPrice);

internal sealed record LivingWorkQueueRow(int WorldId, Guid PlayerId, int Position, int WorkId, string Item, int RemainingBatches);

internal sealed record LivingWorkFailureRow(int WorldId, Guid PlayerId, int Position, int WorkId, string Item, int RemainingBatches,
    string Reason);

internal sealed record LivingSkillRow(int WorldId, Guid PlayerId, string Item, int Level, int Position);