using System.Net;


namespace MarketEra.Api.Tests;

public class CorsApiTests
{
    [PostgresFact]
    public async Task OptionsOrderPreflight_AllowsCocosOrigin()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var factory = environment.CreateFactory();
        using var client = factory.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Options, "/market/orders");
        request.Headers.Add("Origin", "http://localhost:7456");
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains("POST", response.Headers.GetValues("Access-Control-Allow-Methods"));
        var allowHeaders = response.Headers.GetValues("Access-Control-Allow-Headers")
            .SelectMany(value => value.Split(',', StringSplitOptions.TrimEntries));
        Assert.Contains("authorization", allowHeaders, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("content-type", allowHeaders, StringComparer.OrdinalIgnoreCase);

        Assert.True(response.Headers.Contains("Access-Control-Allow-Origin"));
        var allowOrigin = response.Headers.GetValues("Access-Control-Allow-Origin").Single();
        Assert.True(
            allowOrigin == "http://localhost:7456" || allowOrigin == "*",
            $"Expected echoed origin or *, got {allowOrigin}");
    }
}