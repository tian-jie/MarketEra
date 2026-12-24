using System.Net;

namespace MarketEra.Api;

internal static class GameListenerUrls
{
    internal static Uri Parse(string text)
    {
        var normalized = text.Replace("http://+", "http://0.0.0.0")
            .Replace("https://+", "https://0.0.0.0")
            .Replace("http://*", "http://0.0.0.0")
            .Replace("https://*", "https://0.0.0.0");
        return Uri.TryCreate(normalized, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri
            : throw new InvalidOperationException($"Invalid public listener URL: {text}");
    }

    internal static IPAddress ParseHost(string host) => host is "+" or "*" or "0.0.0.0" or "localhost"
        ? host == "localhost" ? IPAddress.Loopback : IPAddress.Any
        : host == "::" ? IPAddress.IPv6Any
        : IPAddress.TryParse(host, out var address)
            ? address
            : throw new InvalidOperationException($"Unsupported public listener host: {host}");
}
