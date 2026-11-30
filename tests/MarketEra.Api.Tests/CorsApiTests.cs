using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MarketEra.Api.Tests;

public class CorsApiTests
{
    [Fact]
    public async Task OptionsPlayersPreflight_AllowsCocosOrigin()
    {
        await using var factory = new IsolatedFactory();
        var client = factory.CreateClient();

        var request = new HttpRequestMessage(HttpMethod.Options, "/players");
        request.Headers.Add("Origin", "http://localhost:7456");
        request.Headers.Add("Access-Control-Request-Method", "POST");

        var response = await client.SendAsync(request);

        Assert.NotEqual(HttpStatusCode.MethodNotAllowed, response.StatusCode);

        Assert.True(response.Headers.Contains("Access-Control-Allow-Origin"));
        var allowOrigin = response.Headers.GetValues("Access-Control-Allow-Origin").Single();
        Assert.True(
            allowOrigin == "http://localhost:7456" || allowOrigin == "*",
            $"Expected echoed origin or *, got {allowOrigin}");
    }

    private sealed class IsolatedFactory : WebApplicationFactory<Program>;
}