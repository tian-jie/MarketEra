using System.Net.Http.Json;

namespace MarketEra.Api.Services;

public sealed class WeChatSessionClient(HttpClient http, IConfiguration config) : IWeChatSessionClient
{
    public async Task<WeChatSessionResult?> ExchangeCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        var appId = config["WeChat:AppId"];
        var secret = config["WeChat:AppSecret"];
        if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(secret))
            return null;

        var url =
            $"https://api.weixin.qq.com/sns/jscode2session?appid={Uri.EscapeDataString(appId)}&secret={Uri.EscapeDataString(secret)}&js_code={Uri.EscapeDataString(code)}&grant_type=authorization_code";
        var doc = await http.GetFromJsonAsync<Dictionary<string, object>>(url, cancellationToken);
        if (doc == null || !doc.TryGetValue("openid", out var openIdObj))
            return null;
        var openId = openIdObj?.ToString();
        if (string.IsNullOrEmpty(openId))
            return null;
        doc.TryGetValue("session_key", out var sk);
        return new WeChatSessionResult(openId, sk?.ToString());
    }
}