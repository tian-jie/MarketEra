using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using MarketEra.Api.Data;
using MarketEra.Economy.Trading;
using Microsoft.AspNetCore.Identity;

namespace MarketEra.Api.Services;

public sealed class TradingHost(TradingPersistence persistence, TimeProvider time, IConfiguration configuration)
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(7);
    private readonly SemaphoreSlim _gate = new(1);
    private readonly PasswordHasher<string> _passwords = new();
    private readonly Dictionary<string, TradingAccount> _accounts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (TradingAccount Account, DateTimeOffset Expires)> _sessions = new(StringComparer.Ordinal);
    private TradingWorld _world = TradingWorld.CreateCityWorld();
    private TradingSave? _saved;
    private long _marketRevision;

    public async Task InitializeAsync()
    {
        var saved = await persistence.LoadAsync();
        if (saved is not null)
        {
            Restore(saved);
            _saved = saved;
            if (_world.ExpandCityBots() || saved.World.Living?.City is { ClothesCycleAnchorHour: null })
                await SaveAsync();
        }
        else
        {
            await SaveAsync();
        }
    }

    internal Task ReplaceLivingBotsAsync(LivingAccountSnapshot[] bots) =>
        Locked(() =>
        {
            _world.ReplaceLivingBots(bots);
            return Task.FromResult(true);
        });

    public Task<LivingRules> GetLivingRulesAsync() => Read(() => _world.LivingRules);

    public Task<TradingCityOverview?> GetCityOverviewAsync() => Read(() => _world.CityOverview());

    public Task<(LivingRules Rules, CityWarehouseDay[] Days)> GetCityHistoryAsync(int page) => Locked(async () =>
        (_world.LivingRules, await persistence.ReadCityHistoryAsync(page)));

    public Task<BotWorkNow> GetBotWorkNowAsync() => Read(() =>
    {
        var living = _world.Capture().Living ?? throw new InvalidOperationException("The living economy is not initialized.");
        return new BotWorkNow(_world.Hour, living.Rules, living.Bots.Select((bot, index) =>
            new BotWorkStatus(index, bot.Job, bot.BotProductionTarget, bot.BotFunding, bot.Dormant)).ToArray());
    });

    public Task<(LivingRules Rules, BotWorkDay[] Days)> GetBotWorkHistoryAsync(int page) => Locked(async () =>
        (_world.LivingRules, await persistence.ReadBotWorkHistoryAsync(page)));

    public Task<LivingRules> UpdateLivingRulesAsync(LivingRules rules) => UpdateLivingRulesAsync(_ => rules);

    public Task<TradingCityOverview> ApplyPopulationMixAsync(PopulationMixCommand command) => Locked(async () =>
    {
        if (_world.CityOverview() is null) throw Error("invalid_input");
        if (!int.TryParse(command.BotCount?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var botTarget) ||
            botTarget is < 0 or > 10_000 || !TryParseResidentRatio(command.ResidentRatio, out var ratio))
            throw Error("invalid_input");
        _world.NoteActivePlayers(time.GetUtcNow(), _accounts.Values.Select(account => account.LastAuthenticatedAt).ToArray());
        _world.SetPopulationParameters(botTarget, ratio);
        await SaveAsync();
        return _world.CityOverview()!;
    });

    public Task<TradingCityOverview> ApplyCityStockAsync(CityStockCommand command, string? operatorName) => Locked(async () =>
    {
        if (string.IsNullOrWhiteSpace(operatorName)) throw Error("invalid_input");
        if (command.CityId is null || !Guid.TryParse(command.CityId, out var cityId)) throw Error("invalid_input");
        if (command.Items is not { Length: > 0 } items) throw Error("invalid_input");
        var lines = new (string Item, int Quantity)[items.Length];
        for (var i = 0; i < items.Length; i++)
        {
            if (!TryParseAbsoluteQuantity(items[i].Quantity, out var quantity)) throw Error("invalid_input");
            lines[i] = (items[i].Item!, quantity);
        }
        var changes = _world.SetCityStock(cityId, lines);
        var at = time.GetUtcNow();
        var adjustments = changes.Select(change => new CityStockAdjustmentRow
        {
            Operator = operatorName,
            CityId = cityId,
            Item = change.Item,
            BeforeQuantity = change.BeforeQuantity,
            AfterQuantity = change.AfterQuantity,
            At = at,
        }).ToArray();
        await SaveAsync(adjustments: adjustments);
        return _world.CityOverview()!;
    });

    public Task<CityStockAdjustment[]> GetCityStockAdjustmentsAsync(int page) => Locked(async () =>
    {
        if (page < 1 || page > int.MaxValue / CityStockAdjustments.PageSize) throw Error("invalid_input");
        var rows = await persistence.ReadCityStockAdjustmentsAsync(page);
        return rows.Select(row => new CityStockAdjustment(row.Operator, row.CityId.ToString("D"), row.Item,
            row.BeforeQuantity, row.AfterQuantity, row.At)).ToArray();
    });

    private static bool TryParseAbsoluteQuantity(JsonElement quantity, out int value)
    {
        value = 0;
        if (quantity.ValueKind != JsonValueKind.Number) return false;
        var text = quantity.GetRawText();
        if (text.Length == 0 || text.Contains('-') || text.Contains('.') || text.Contains('e') || text.Contains('E'))
            return false;
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryParseResidentRatio(string? text, out int tenThousandths)
    {
        tenThousandths = 0;
        text = text?.Trim() ?? "";
        if (text.Length == 0 || text.Contains('+') || text.Contains('-') || text.Contains('e') || text.Contains('E'))
            return false;
        var dot = text.IndexOf('.');
        if (dot == 0 || (dot >= 0 && (text.Length - dot - 1 is < 1 or > 4 || text.IndexOf('.', dot + 1) >= 0)))
            return false;
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ||
            value < 0 || value > 100)
            return false;
        tenThousandths = (int)decimal.Round(value * 10_000m, 0, MidpointRounding.AwayFromZero);
        return true;
    }

    public Task<LivingRules> ApplyAdminCommandAsync(AdminRuleCommand command) =>
        UpdateLivingRulesAsync(rules => AdminRuleCommands.Apply(rules, command));

    public Task<LivingRules> UpdateLivingRulesAsync(Func<LivingRules, LivingRules> update) => Locked(async () =>
    {
        _world.UpdateLivingRules(update(_world.LivingRules));
        await SaveAndPublishAsync();
        return _world.LivingRules;
    });

    public Task<LivingView> GetLivingAsync(string token) => Read(() => AddWorkTiming(_world.GetLiving(Resolve(token).PlayerId)));

    public Task<LivingView> ActLivingAsync(string token, string? action, string? item, string? reference, int quantity,
        long? limitPrice) => Locked(async () =>
    {
        var actor = Resolve(token);
        var view = _world.ActLiving(actor.PlayerId, action ?? "", item, reference, quantity, limitPrice);
        await SaveAsync();
        return AddWorkTiming(view);
    });

    private LivingView AddWorkTiming(LivingView view)
    {
        var now = time.GetUtcNow();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(configuration["Trading:TimeZone"] ?? "Asia/Shanghai");
        var remainingHours = view.Job is { } job ? Math.Max(0, job.CompletesHour - view.Hour) : 0;
        if (view.Job is { } current && view.ActiveWork is { } active && active.Item == current.Item &&
            view.Recipes.FirstOrDefault(recipe => recipe.Item == active.Item) is { } recipe)
            remainingHours += (long)active.RemainingBatches * recipe.Hours;
        var completion = remainingHours > 0 ? TradingClock.EstimateCompletion(now, zone, remainingHours) : null;
        return view with { ServerTime = now.ToUnixTimeMilliseconds(), WorkCompletesAt = completion?.ToUnixTimeMilliseconds() };
    }

    public Task<TradingSession> RegisterAsync(string? username, string? password) => Locked(async () =>
    {
        var name = username?.Trim() ?? "";
        if (!ValidCredentials(name, password)) throw Error("invalid_input");
        if (_accounts.ContainsKey(name)) throw Error("username_taken");

        var hash = _passwords.HashPassword(name, password!);
        var account = new TradingAccount(_world.AddPlayer(), name, hash, time.GetUtcNow());
        _accounts.Add(name, account);
        await SaveAsync();
        return IssueSession(account);
    });

    public Task<TradingSession> LoginAsync(string? username, string? password) => Locked(async () =>
    {
        var name = username?.Trim() ?? "";
        if (!ValidCredentials(name, password) || !_accounts.TryGetValue(name, out var account) ||
            _passwords.VerifyHashedPassword(account.Username, account.PasswordHash, password!) == PasswordVerificationResult.Failed)
            throw Error("invalid_credentials");
        account = account with { LastAuthenticatedAt = time.GetUtcNow() };
        _accounts[account.Username] = account;
        await SaveAsync();
        return IssueSession(account);
    });

    public Task<string> GetUsernameAsync(string token) => Read(() => Resolve(token).Username);
    public Task<TradingPortfolioDetail> GetPortfolioAsync(string token) => Read(() => _world.Portfolio(Resolve(token).PlayerId));
    public Task<TradingFillPage> GetTradeHistoryAsync(string token, int offset, int limit) =>
        Read(() => _world.TradeHistory(Resolve(token).PlayerId, offset, limit));
    public Task<TradingMarket> GetMarketAsync() => Read(MarketSnapshot);
    internal event Action<TradingMarket>? MarketChanged;

    private TradingMarket MarketSnapshot() => new(_world.Hour, _world.Quotes(), time.GetUtcNow().ToUnixTimeMilliseconds(),
        _world.Phase, _marketRevision);
    public Task<IReadOnlyList<TradingHistoryPoint>> GetHistoryAsync(string category) => Read(() => _world.History(category));
    public Task<TradingChart> GetChartAsync(string category) => Read(() => _world.Chart(category));

    public Task<IReadOnlyList<TradingOrder>> GetOrdersAsync(string token) => Read(() =>
        (IReadOnlyList<TradingOrder>)_world.Orders(Resolve(token).PlayerId));

    public Task<TradingOrder> PlaceOrderAsync(string token, string category, string side, int quantity, long limitPrice,
        long? gameDay, long? sentAt) => Locked(async () =>
    {
        var actor = Resolve(token);
        ValidateRequestTime(gameDay, sentAt);
        var result = _world.PlaceOrder(actor.PlayerId, category, side, quantity, limitPrice);
        await SaveAndPublishAsync();
        return result;
    });

    public Task<TradingOrder> CancelOrderAsync(string token, long id, long? gameDay, long? sentAt) => Locked(async () =>
    {
        var actor = Resolve(token);
        ValidateRequestTime(gameDay, sentAt);
        var result = _world.CancelOrder(actor.PlayerId, id);
        await SaveAndPublishAsync();
        return result;
    });

    private void ValidateRequestTime(long? gameDay, long? sentAt)
    {
        var now = time.GetUtcNow().ToUnixTimeMilliseconds();
        var currentDay = _world.Hour / 24;
        if (gameDay is null or < 0 || gameDay > currentDay || sentAt is null or <= 0 || sentAt > now + 1000)
            throw Error("invalid_input");
        if (gameDay < currentDay && sentAt < now - 1000)
            throw Error("stale_request");
    }

    internal Task AdvanceHourAsync() => Locked(async () =>
    {
        _world.NoteActivePlayers(time.GetUtcNow(), _accounts.Values.Select(account => account.LastAuthenticatedAt).ToArray());
        _world.AdvanceHour();
        await SaveAndPublishAsync(recordCityDay: _world.Hour % 24 == 0);
        return true;
    });

    private async Task SaveAndPublishAsync(bool recordCityDay = false)
    {
        await SaveAsync(recordCityDay);
        _marketRevision++;
        MarketChanged?.Invoke(MarketSnapshot());
    }

    private async Task SaveAsync(bool recordCityDay = false, IReadOnlyList<CityStockAdjustmentRow>? adjustments = null)
    {
        var next = new TradingSave(_world.Capture(), _accounts.Values.ToArray(), _world.BotDormantFlags());
        try
        {
            CityWarehouseDay? cityDay = null;
            if (recordCityDay && _world.CityOverview() is { } city)
            {
                var flows = _world.CompletedCityWarehouseFlows();
                cityDay = new CityWarehouseDay(city.Hour / 24 - 1, city.Population,
                    city.Warehouse.Single(stock => stock.Item == "ration").Quantity,
                    city.Warehouse.Single(stock => stock.Item == "clothes").Quantity,
                    flows?.RationsReceived, flows?.RationsIssued, flows?.ClothesReceived, flows?.ClothesIssued,
                    city.Warehouse.Single(stock => stock.Item == "fine-ration").Quantity,
                    flows?.FineRationReceived, flows?.FineRationIssued,
                    city.Warehouse.Single(stock => stock.Item == "fine-clothes").Quantity,
                    flows?.FineClothesReceived, flows?.FineClothesIssued,
                    city.Warehouse.Single(stock => stock.Item == "jewelry").Quantity,
                    flows?.JewelryReceived, flows?.JewelryIssued,
                    city.Warehouse.Single(stock => stock.Item == "decoration").Quantity,
                    flows?.DecorationReceived, flows?.DecorationIssued,
                    city.Warehouse.Single(stock => stock.Item == "fine-furnishing").Quantity,
                    flows?.FineFurnishingReceived, flows?.FineFurnishingIssued);
            }
            await persistence.SaveAsync(next, _saved, cityDay, adjustments);
        }
        catch
        {
            if (_saved is not null) Restore(_saved);
            throw;
        }
        _saved = next;
    }

    private void Restore(TradingSave saved)
    {
        _world = new TradingWorld(saved.World);
        _accounts.Clear();
        foreach (var account in saved.Accounts)
            _accounts.Add(account.Username, account);
    }

    private TradingSession IssueSession(TradingAccount account)
    {
        var now = time.GetUtcNow();
        foreach (var expired in _sessions.Where(pair => pair.Value.Expires <= now).Select(pair => pair.Key).ToArray())
            _sessions.Remove(expired);
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _sessions.Add(token, (account, now.Add(SessionLifetime)));
        return new TradingSession(account.Username, token);
    }

    private TradingAccount Resolve(string token)
    {
        if (_sessions.TryGetValue(token, out var session))
        {
            if (session.Expires > time.GetUtcNow()) return session.Account;
            _sessions.Remove(token);
        }
        throw Error("unauthorized");
    }

    private static bool ValidCredentials(string username, string? password) =>
        username.Length is > 0 and <= 64 && password is { Length: > 0 and <= 256 };

    private static TradingException Error(string code) => new(code, code);
    private Task<T> Read<T>(Func<T> read) => Locked(() => Task.FromResult(read()));

    private async Task<T> Locked<T>(Func<Task<T>> operation)
    {
        await _gate.WaitAsync();
        try { return await operation(); }
        finally { _gate.Release(); }
    }
}

public sealed record TradingSession(string Username, string Token);
public sealed record TradingMarket(long Hour, IReadOnlyList<TradingQuote> Quotes, long ServerTime, string Phase, long Revision);
public sealed record BotWorkNow(long Hour, LivingRules Rules, BotWorkStatus[] Bots);
public sealed record BotWorkStatus(int Index, LivingJob? Job, string? Target, bool Funding, bool Dormant = false);
public sealed record PopulationMixCommand(string? BotCount, string? ResidentRatio);
public sealed record CityStockCommand(string? CityId, CityStockItem[]? Items);
public sealed record CityStockItem(string? Item, JsonElement Quantity);
public sealed record CityStockAdjustment(string Operator, string CityId, string Item,
    int BeforeQuantity, int AfterQuantity, DateTimeOffset At);
