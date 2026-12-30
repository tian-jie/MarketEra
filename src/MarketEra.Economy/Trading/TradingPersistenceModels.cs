namespace MarketEra.Economy.Trading;

public sealed record TradingAccount(Guid PlayerId, string Username, string PasswordHash,
    DateTimeOffset? LastAuthenticatedAt = null);
public sealed record TradingSave(TradingSnapshot World, TradingAccount[] Accounts, bool[]? BotDormant = null);
