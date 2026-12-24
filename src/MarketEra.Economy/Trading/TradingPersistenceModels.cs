namespace MarketEra.Economy.Trading;

public sealed record TradingAccount(Guid PlayerId, string Username, string PasswordHash);
public sealed record TradingSave(TradingSnapshot World, TradingAccount[] Accounts);
