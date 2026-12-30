using MarketEra.Economy.Trading;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Data;

internal static class TradingParticipantRows
{
    internal static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PlayerRow>(e =>
        {
            e.ToTable("trading_players");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => new { x.WorldId, x.BotIndex }).IsUnique().HasFilter("\"IsBot\" = true");
            e.HasOne<TradingWorldRow>().WithMany().HasForeignKey(x => x.WorldId);
        });
        modelBuilder.Entity<AccountRow>(e =>
        {
            e.ToTable("trading_accounts");
            e.HasKey(x => x.PlayerId);
            e.HasIndex(x => x.Username).IsUnique();
            e.HasOne<PlayerRow>().WithOne().HasForeignKey<AccountRow>(x => x.PlayerId);
        });
        modelBuilder.Entity<HolderRow>(e =>
        {
            e.ToTable("trading_holders");
            e.HasKey(x => new { x.PlayerId, x.Category });
            e.HasOne<PlayerRow>().WithMany().HasForeignKey(x => x.PlayerId);
            e.HasOne<MarketRow>().WithMany().HasForeignKey(x => x.Category).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<FillRow>(e =>
        {
            e.ToTable("trading_fills");
            e.HasKey(x => new { x.PlayerId, x.Position });
            e.HasOne<PlayerRow>().WithMany().HasForeignKey(x => x.PlayerId);
            e.HasOne<MarketRow>().WithMany().HasForeignKey(x => x.Category).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<OrderRow>(e =>
        {
            e.ToTable("trading_orders");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.PlayerId).IsRequired();
            e.HasOne<PlayerRow>().WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MarketRow>().WithMany().HasForeignKey(x => x.Category).OnDelete(DeleteBehavior.Restrict);
        });
    }

    internal static void Apply(WorldDbContext db, TradingSave save, TradingSave? previous)
    {
        var players = save.World.Players;
        var bots = save.World.Bots;
        var oldPlayers = previous?.World.Players ?? [];
        var oldBots = previous?.World.Bots ?? [];
        var participantRows = players.Select((player, position) => ToHumanPlayer(player, position)).Concat(
            bots.Select((bot, index) => ToBotPlayer(bot, index, save.BotDormant is { } flags && index < flags.Length && flags[index], players.Length + index)));
        var oldParticipantRows = oldPlayers.Select((player, position) => ToHumanPlayer(player, position)).Concat(
            oldBots.Select((bot, index) => ToBotPlayer(bot, index, previous?.BotDormant is { } flags && index < flags.Length && flags[index], oldPlayers.Length + index)));
        db.Sync(participantRows, oldParticipantRows, row => row.Id);
        db.Sync(save.Accounts.Select(ToAccount), (previous?.Accounts ?? []).Select(ToAccount), row => row.PlayerId);
        var holders = players.SelectMany(HumanHoldings).Concat(bots.SelectMany(BotHoldings));
        var oldHolders = oldPlayers.SelectMany(HumanHoldings).Concat(oldBots.SelectMany(BotHoldings));
        db.Sync(holders, oldHolders, row => (row.PlayerId, row.Category));
        SyncChangedFills(db, players, oldPlayers);
        db.Sync((save.World.Orders ?? []).Select(ToOrder), (previous?.World.Orders ?? []).Select(ToOrder), row => row.Id);
    }

    private static void SyncChangedFills(WorldDbContext db, TradingPlayerSnapshot[] players, TradingPlayerSnapshot[] previous)
    {
        var oldById = previous.ToDictionary(player => player.Id);
        var changed = new List<TradingPlayerSnapshot>();
        var changedPrevious = new List<TradingPlayerSnapshot>();
        foreach (var player in players)
        {
            oldById.Remove(player.Id, out var old);
            if (SameTrades(player.Trades, old?.Trades)) continue;
            changed.Add(player);
            if (old is not null) changedPrevious.Add(old);
        }

        foreach (var removed in oldById.Values)
            if (removed.Trades is { Length: > 0 }) changedPrevious.Add(removed);
        if (changed.Count == 0 && changedPrevious.Count == 0) return;
        db.Sync(changed.SelectMany(Fills), changedPrevious.SelectMany(Fills), row => (row.PlayerId, row.Position));
    }

    private static bool SameTrades(TradingFill[]? left, TradingFill[]? right)
    {
        if (left is null || right is null) return left is null && right is null;
        if (left.Length != right.Length) return false;
        if (left.Length == 0) return true;
        var a = left[^1];
        var b = right[^1];
        return a.Hour == b.Hour && a.Category == b.Category && a.Side == b.Side && a.Quantity == b.Quantity &&
            a.Price == b.Price && a.Total == b.Total && a.Cash == b.Cash && a.RealizedPnl == b.RealizedPnl && a.Fee == b.Fee;
    }

    internal static async Task<TradingSave> ReadAsync(WorldDbContext db, TradingWorldRow world)
    {
        if (await LegacySchemaPresentAsync(db))
            throw new InvalidDataException(
                "The database uses the legacy trading schema (trading_bots / living_actors). " +
                "Run dotnet run --project src/MarketEra.Api --no-launch-profile -- --reset-living-world with Living__ResetConfirmation=DELETE-MARKETERA-DATA.");

        var markets = await TradingMarketRows.ReadAsync(db);
        var accountRows = await db.Set<AccountRow>().AsNoTracking().OrderBy(row => row.Position).ToArrayAsync();
        var accounts = accountRows.Select(row => new TradingAccount(row.PlayerId, row.Username, row.PasswordHash,
            row.LastAuthenticatedAt)).ToArray();
        var holders = (await db.Set<HolderRow>().AsNoTracking().OrderBy(row => row.Position).ToArrayAsync())
            .Where(row => row.Quantity > 0)
            .ToLookup(row => row.PlayerId, row => new TradingHolding(row.Category, row.Quantity, row.CostBasis));
        var fills = (await db.Set<FillRow>().AsNoTracking().OrderBy(row => row.PlayerId).ThenBy(row => row.Position).ToArrayAsync())
            .ToLookup(row => row.PlayerId, row => new TradingFill(row.Hour, row.Category, row.Side, row.Quantity,
                row.Price, row.Total, row.Cash, row.RealizedPnl, row.Fee));
        var playerRows = await db.Set<PlayerRow>().AsNoTracking().OrderBy(row => row.Position).ToArrayAsync();
        var humans = playerRows.Where(row => !row.IsBot).ToArray();
        var botRows = playerRows.Where(row => row.IsBot).OrderBy(row => row.BotIndex).ToArray();
        var players = humans.Select(row => new TradingPlayerSnapshot(row.Id,
            new(row.Cash, holders[row.Id].ToArray()), fills[row.Id].ToArray())).ToArray();
        if (botRows.Length > 0 && botRows[^1].BotIndex != botRows.Length - 1)
            throw new InvalidDataException("Trading bot indexes must be contiguous.");
        var bots = botRows.Select(row => new TradingPortfolio(row.Cash, holders[row.Id].ToArray())).ToArray();
        var botDormant = botRows.Select(row => row.Dormant).ToArray();
        var orders = world.HasOrders
            ? (await db.Set<OrderRow>().AsNoTracking().OrderBy(row => row.Id).ToArrayAsync())
                .Select(row => new TradingOrderSnapshot(new(row.Id, row.Category, row.Side, row.Quantity, row.LimitPrice,
                    row.Remaining, row.Status, row.Hour), row.PlayerId, row.FilledNotional)).ToArray()
            : null;
        return new(new(world.Hour, markets, players, bots, orders, world.LastOrderId), accounts, botDormant);
    }

    private static async Task<bool> LegacySchemaPresentAsync(WorldDbContext db) =>
        await TableExists(db, "trading_bots") || await TableExists(db, "living_actors");

    private static async Task<bool> TableExists(WorldDbContext db, string table)
    {
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "SELECT to_regclass(@name) IS NOT NULL";
            var param = command.CreateParameter();
            param.ParameterName = "name";
            param.Value = table;
            command.Parameters.Add(param);
            return Convert.ToBoolean(await command.ExecuteScalarAsync());
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static PlayerRow ToHumanPlayer(TradingPlayerSnapshot player, int position) =>
        new(player.Id, position, player.Portfolio.Cash, false, null, false, TradingWorldRow.SingletonId);

    private static PlayerRow ToBotPlayer(TradingPortfolio bot, int index, bool dormant, int position) =>
        new(TradingParticipantIds.BotPlayerId(index), position, bot.Cash, true, index, dormant, TradingWorldRow.SingletonId);

    private static AccountRow ToAccount(TradingAccount account, int position) =>
        new(account.PlayerId, account.Username, account.PasswordHash, position, account.LastAuthenticatedAt);

    private static IEnumerable<HolderRow> HumanHoldings(TradingPlayerSnapshot player) =>
        player.Portfolio.Holdings.Select((holding, position) =>
            new HolderRow(player.Id, holding.Category, holding.Quantity, holding.CostBasis, position));

    private static IEnumerable<HolderRow> BotHoldings(TradingPortfolio bot, int index) =>
        bot.Holdings.Select((holding, position) =>
            new HolderRow(TradingParticipantIds.BotPlayerId(index), holding.Category, holding.Quantity, holding.CostBasis, position));

    private static IEnumerable<FillRow> Fills(TradingPlayerSnapshot player) =>
        (player.Trades ?? []).Select((fill, position) => new FillRow(player.Id, position, fill.Hour, fill.Category,
            fill.Side, fill.Quantity, fill.Price, fill.Total, fill.Cash, fill.RealizedPnl, fill.Fee));

    private static OrderRow ToOrder(TradingOrderSnapshot saved) => new(saved.Order.Id, saved.Order.Category,
        saved.Order.Side, saved.Order.Quantity, saved.Order.LimitPrice, saved.Order.Remaining, saved.Order.Status,
        saved.Order.Hour, saved.PlayerId, saved.FilledNotional);

    private sealed record PlayerRow(Guid Id, int Position, long Cash, bool IsBot, int? BotIndex, bool Dormant, int WorldId);

    private sealed record AccountRow(Guid PlayerId, string Username, string PasswordHash, int Position,
        DateTimeOffset? LastAuthenticatedAt = null);

    private sealed record HolderRow(Guid PlayerId, string Category, int Quantity, decimal? CostBasis, int Position);

    private sealed record FillRow(Guid PlayerId, int Position, long Hour, string Category, string Side, int Quantity,
        long Price, long Total, long Cash, Int128? RealizedPnl, long? Fee);

    private sealed record OrderRow(long Id, string Category, string Side, int Quantity, long LimitPrice, int Remaining,
        string Status, long Hour, Guid PlayerId, long FilledNotional);
}