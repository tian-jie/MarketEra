namespace MarketEra.Economy.Trading;

public sealed class TradingException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
