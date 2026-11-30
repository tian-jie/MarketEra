using System.Collections.Concurrent;

namespace MarketEra.Api.Services;

public sealed class SessionTokenStore
{
    private readonly ConcurrentDictionary<string, string> _tokenToPlayer = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _openIdToPlayer = new(StringComparer.Ordinal);

    public string IssueDevToken(string playerId)
    {
        var token = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
        _tokenToPlayer[token] = playerId;
        return token;
    }

    public bool TryResolveToken(string token, out string? playerId) =>
        _tokenToPlayer.TryGetValue(token, out playerId);

    public void BindOpenId(string openId, string playerId) => _openIdToPlayer[openId] = playerId;

    public bool TryGetPlayerIdForOpenId(string openId, out string playerId) =>
        _openIdToPlayer.TryGetValue(openId, out playerId!);

    public string IssueWeChatToken(string openId)
    {
        if (!_openIdToPlayer.TryGetValue(openId, out var playerId))
            throw new InvalidOperationException("openId is not bound to a player");
        var token = $"wx:{openId}";
        _tokenToPlayer[token] = playerId;
        return token;
    }
}