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
            e.HasOne<TradingWorldRow>().WithMany().HasForeignKey(x => x.WorldId);
        });
        modelBuilder.Entity<AccountRow>(e =>
        {
            e.ToTable("trading_accounts");
            e.HasKey(x => x.PlayerId);
            e.HasIndex(x => x.Username).IsUnique();
            e.HasOne<PlayerRow>().WithOne().HasForeignKey<AccountRow>(x => x.PlayerId);
        });
        modelBuilder.Entity<BotRow>(e =>
        {
            e.ToTable("trading_bots");
            e.HasKey(x => x.Index);
            e.Property(x => x.Index).ValueGeneratedNever();
            e.HasOne<TradingWorldRow>().WithMany().HasForeignKey(x => x.WorldId);
        });
        modelBuilder.Entity<PlayerHoldingRow>(e =>
        {
            e.ToTable("trading_player_holdings");
            e.HasKey(x => new { x.PlayerId, x.Category });
            e.HasOne<PlayerRow>().WithMany().HasForeignKey(x => x.PlayerId);
            e.HasOne<MarketRow>().WithMany().HasForeignKey(x => x.Category).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<BotHoldingRow>(e =>
        {
            e.ToTable("trading_bot_holdings");
            e.HasKey(x => new { x.BotIndex, x.Category });
            e.HasOne<BotRow>().WithMany().HasForeignKey(x => x.BotIndex);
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
            e.ToTable("trading_orders", table => table.HasCheckConstraint("ck_trading_order_owner",
                "(\"PlayerId\" IS NULL) <> (\"BotIndex\" IS NULL)"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasOne<PlayerRow>().WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<BotRow>().WithMany().HasForeignKey(x => x.BotIndex).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<MarketRow>().WithMany().HasForeignKey(x => x.Category).OnDelete(DeleteBehavior.Restrict);
        });
    }

    internal static void Apply(WorldDbContext db, TradingSave save, TradingSave? previous)
    {
        var players = save.World.Players;
        var bots = save.World.Bots;
        var oldPlayers = previous?.World.Players ?? [];
        var oldBots = previous?.World.Bots ?? [];
        db.Sync(players.Select(ToPlayer), oldPlayers.Select(ToPlayer), row => row.Id);
        db.Sync(save.Accounts.Select(ToAccount), (previous?.Accounts ?? []).Select(ToAccount), row => row.PlayerId);
        db.Sync(bots.Select(ToBot), oldBots.Select(ToBot), row => row.Index);
        db.Sync(players.SelectMany(PlayerHoldings), oldPlayers.SelectMany(PlayerHoldings), row => (row.PlayerId, row.Category));
        db.Sync(bots.SelectMany(BotHoldings), oldBots.SelectMany(BotHoldings), row => (row.BotIndex, row.Category));
        db.Sync(players.SelectMany(Fills), oldPlayers.SelectMany(Fills), row => (row.PlayerId, row.Position));
        db.Sync((save.World.Orders ?? []).Select(ToOrder), (previous?.World.Orders ?? []).Select(ToOrder), row => row.Id);
    }

    internal static async Task<TradingSave> ReadAsync(WorldDbContext db, TradingWorldRow world)
    {
        var markets = await TradingMarketRows.ReadAsync(db);
        var accountRows = await db.Set<AccountRow>().AsNoTracking().OrderBy(row => row.Position).ToArrayAsync();
        var accounts = accountRows.Select(row => new TradingAccount(row.PlayerId, row.Username, row.PasswordHash,
            row.LastAuthenticatedAt)).ToArray();
        var playerHoldings = (await db.Set<PlayerHoldingRow>().AsNoTracking().OrderBy(row => row.Position).ToArrayAsync())
            .ToLookup(row => row.PlayerId, row => new TradingHolding(row.Category, row.Quantity, row.CostBasis));
        var botHoldings = (await db.Set<BotHoldingRow>().AsNoTracking().OrderBy(row => row.Position).ToArrayAsync())
            .ToLookup(row => row.BotIndex, row => new TradingHolding(row.Category, row.Quantity, row.CostBasis));
        var fills = (await db.Set<FillRow>().AsNoTracking().OrderBy(row => row.PlayerId).ThenBy(row => row.Position).ToArrayAsync())
            .ToLookup(row => row.PlayerId, row => new TradingFill(row.Hour, row.Category, row.Side, row.Quantity,
                row.Price, row.Total, row.Cash, row.RealizedPnl, row.Fee));
        var playerRows = await db.Set<PlayerRow>().AsNoTracking().OrderBy(row => row.Position).ToArrayAsync();
        var players = playerRows.Select(row => new TradingPlayerSnapshot(row.Id,
            new(row.Cash, playerHoldings[row.Id].ToArray()), row.HasTrades ? fills[row.Id].ToArray() : null)).ToArray();
        var botRows = await db.Set<BotRow>().AsNoTracking().OrderBy(row => row.Index).ToArrayAsync();
        var bots = botRows.Select((row, index) => row.Index == index
            ? new TradingPortfolio(row.Cash, botHoldings[row.Index].ToArray())
            : throw new InvalidDataException("Trading bot indexes must be contiguous.")).ToArray();
        var orders = world.HasOrders
            ? (await db.Set<OrderRow>().AsNoTracking().OrderBy(row => row.Id).ToArrayAsync())
                .Select(row => new TradingOrderSnapshot(new(row.Id, row.Category, row.Side, row.Quantity, row.LimitPrice,
                    row.Remaining, row.Status, row.Hour), row.PlayerId, row.BotIndex, row.FilledNotional)).ToArray()
            : null;
        return new(new(world.Hour, markets, players, bots, orders, world.LastOrderId), accounts);
    }

    private static PlayerRow ToPlayer(TradingPlayerSnapshot player, int position) =>
        new(player.Id, position, player.Portfolio.Cash, player.Trades is not null, TradingWorldRow.SingletonId);

    private static AccountRow ToAccount(TradingAccount account, int position) =>
        new(account.PlayerId, account.Username, account.PasswordHash, position, account.LastAuthenticatedAt);

    private static BotRow ToBot(TradingPortfolio bot, int index) => new(index, bot.Cash, TradingWorldRow.SingletonId);

    private static IEnumerable<PlayerHoldingRow> PlayerHoldings(TradingPlayerSnapshot player) =>
        player.Portfolio.Holdings.Select((holding, position) =>
            new PlayerHoldingRow(player.Id, holding.Category, holding.Quantity, holding.CostBasis, position));

    private static IEnumerable<BotHoldingRow> BotHoldings(TradingPortfolio bot, int index) =>
        bot.Holdings.Select((holding, position) =>
            new BotHoldingRow(index, holding.Category, holding.Quantity, holding.CostBasis, position));

    private static IEnumerable<FillRow> Fills(TradingPlayerSnapshot player) =>
        (player.Trades ?? []).Select((fill, position) => new FillRow(player.Id, position, fill.Hour, fill.Category,
            fill.Side, fill.Quantity, fill.Price, fill.Total, fill.Cash, fill.RealizedPnl, fill.Fee));

    private static OrderRow ToOrder(TradingOrderSnapshot saved) => new(saved.Order.Id, saved.Order.Category,
        saved.Order.Side, saved.Order.Quantity, saved.Order.LimitPrice, saved.Order.Remaining, saved.Order.Status,
        saved.Order.Hour, saved.PlayerId, saved.BotIndex, saved.FilledNotional);

    private sealed record PlayerRow(Guid Id, int Position, long Cash, bool HasTrades, int WorldId);
    private sealed record AccountRow(Guid PlayerId, string Username, string PasswordHash, int Position,
        DateTimeOffset? LastAuthenticatedAt = null);
    private sealed record BotRow(int Index, long Cash, int WorldId);
    private sealed record PlayerHoldingRow(Guid PlayerId, string Category, int Quantity, decimal? CostBasis, int Position);
    private sealed record BotHoldingRow(int BotIndex, string Category, int Quantity, decimal? CostBasis, int Position);
    private sealed record FillRow(Guid PlayerId, int Position, long Hour, string Category, string Side, int Quantity,
        long Price, long Total, long Cash, Int128? RealizedPnl, long? Fee);
    private sealed record OrderRow(long Id, string Category, string Side, int Quantity, long LimitPrice, int Remaining,
        string Status, long Hour, Guid? PlayerId, int? BotIndex, long FilledNotional);
}
