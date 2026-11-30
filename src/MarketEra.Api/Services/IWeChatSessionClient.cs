namespace MarketEra.Api.Services;

public interface IWeChatSessionClient
{
    Task<WeChatSessionResult?> ExchangeCodeAsync(string code, CancellationToken cancellationToken = default);
}

public sealed record WeChatSessionResult(string OpenId, string? SessionKey);