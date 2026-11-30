using MarketEra.Api.Services;

namespace MarketEra.Api;

public static class PlayerAuth
{
    public static (bool Ok, bool Forbidden, string? PlayerId) Resolve(HttpRequest request, string routePlayerId, SessionTokenStore sessions)
    {
        var headerId = request.Headers["X-Player-Id"].FirstOrDefault();
        string? bearerPlayer = null;
        var auth = request.Headers.Authorization.FirstOrDefault();
        if (!string.IsNullOrEmpty(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var token = auth["Bearer ".Length..].Trim();
            if (!sessions.TryResolveToken(token, out bearerPlayer))
                bearerPlayer = null;
        }

        if (!string.IsNullOrEmpty(headerId) && bearerPlayer != null && headerId != bearerPlayer)
            return (false, true, null);

        var effective = bearerPlayer ?? headerId;
        if (string.IsNullOrEmpty(effective) || effective != routePlayerId)
            return (false, !string.IsNullOrEmpty(headerId) && bearerPlayer != null, effective);

        return (true, false, routePlayerId);
    }

    public static string? ResolveActor(HttpRequest request, SessionTokenStore sessions)
    {
        var headerId = request.Headers["X-Player-Id"].FirstOrDefault();
        var auth = request.Headers.Authorization.FirstOrDefault();
        if (!string.IsNullOrEmpty(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var token = auth["Bearer ".Length..].Trim();
            if (sessions.TryResolveToken(token, out var playerId))
            {
                if (!string.IsNullOrEmpty(headerId) && headerId != playerId)
                    return null;
                return playerId;
            }
        }

        return string.IsNullOrEmpty(headerId) ? null : headerId;
    }
}