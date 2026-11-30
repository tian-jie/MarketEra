using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MarketEra.Api.Data;
using MarketEra.Api.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Mvc.Testing;
using MarketEra.Api;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MarketEra.Api.Tests;

public class Phase1ExtendedApiTests
{
  [Fact]
  public async Task SnapshotSqlite_RoundTrip_MatchesGuildPool()
  {
    await using var factory = new IsolatedFactory();
    WorldPersistenceTestHooks.ResetInMemorySnapshot();
    var client = factory.CreateClient();
    var player = await CreatePlayer(client);
  var playerId = player.GetProperty("id").GetString()!;
    var guildRequest = new HttpRequestMessage(HttpMethod.Post, "/guilds")
    {
      Content = JsonContent.Create(new { name = "SqliteGuild" }),
    };
    guildRequest.Headers.Add("X-Player-Id", playerId);
    var guild = await client.SendAsync(guildRequest);
    guild.EnsureSuccessStatusCode();

    var request = new HttpRequestMessage(HttpMethod.Post, $"/players/{playerId}/actions")
    {
      Content = JsonContent.Create(new { type = "guildDonate", amountFen = 25_000 }),
    };
    request.Headers.Add("X-Player-Id", playerId);
    await client.SendAsync(request);
    await client.PostAsJsonAsync("/world/advance", new { ticks = 1 });

    var world = factory.Services.GetRequiredService<WorldHost>();
    var snap = world.BuildSnapshot();
    await using var connection = new SqliteConnection("DataSource=:memory:");
    await connection.OpenAsync();
    var options = new DbContextOptionsBuilder<WorldDbContext>()
        .UseSqlite(connection)
        .Options;
    await using (var db1 = new WorldDbContext(options))
    {
      await db1.Database.EnsureCreatedAsync();
      db1.WorldSnapshots.Add(new WorldSnapshotRow
      {
        Id = 1,
        PayloadJson = WorldPersistence.Serialize(snap),
        UpdatedAt = DateTimeOffset.UtcNow,
      });
      await db1.SaveChangesAsync();
    }

    await using var db2 = new WorldDbContext(options);
    var row = await db2.WorldSnapshots.FirstAsync();
    var loaded = WorldPersistence.Deserialize(row.PayloadJson);
    Assert.NotNull(loaded);
    var donor = loaded.Engine.Players.First(p => !string.IsNullOrEmpty(p.GuildId));
    var guildId = donor.GuildId!;
    Assert.Equal(25_000, loaded.Engine.Guilds.First(g => g.Id == guildId).PoolCash);
  }

  [Fact]
  public async Task MarketCache_SecondReadUntilAdvance()
  {
    await using var factory = new IsolatedFactory();
    WorldPersistenceTestHooks.ResetInMemorySnapshot();
    var client = factory.CreateClient();
    await CreatePlayer(client);

    var cache = factory.Services.GetRequiredService<IQuoteCache>();
    var first = await client.GetAsync("/markets/main");
    first.EnsureSuccessStatusCode();
    Assert.True(cache.TryGet("main", out var cached1) && cached1 != null);
    var second = await client.GetAsync("/markets/main");
    second.EnsureSuccessStatusCode();
    Assert.True(cache.TryGet("main", out var cached2) && cached2 == cached1);
    await client.PostAsJsonAsync("/world/advance", new { ticks = 1 });
    Assert.False(cache.TryGet("main", out _));
    var third = await client.GetAsync("/markets/main");
    third.EnsureSuccessStatusCode();
    Assert.True(cache.TryGet("main", out var cached3) && !string.IsNullOrEmpty(cached3));
  }

  [Fact]
  public async Task WeChatSession_WithFakeClient_ReturnsToken()
  {
    await using var factory = new WeChatConfiguredFactory();
    WorldPersistenceTestHooks.ResetInMemorySnapshot();
    var client = factory.CreateClient();
    var response = await client.PostAsJsonAsync("/sessions/wechat", new { code = "test-code" });
    response.EnsureSuccessStatusCode();
    var doc = await response.Content.ReadFromJsonAsync<JsonElement>();
    var playerId = doc.GetProperty("playerId").GetString();
    Assert.False(string.IsNullOrEmpty(playerId));
    var token = doc.GetProperty("token").GetString()!;
    var playerResponse = await client.GetAsync($"/players/{playerId}");
    playerResponse.EnsureSuccessStatusCode();
    var player = await playerResponse.Content.ReadFromJsonAsync<JsonElement>();
    Assert.Equal(playerId, player.GetProperty("id").GetString());

    var action = new HttpRequestMessage(HttpMethod.Post, $"/players/{playerId}/actions")
    {
      Content = JsonContent.Create(new { type = "buyFromNpc", category = "grain", quantity = 1 }),
    };
    action.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    var actRes = await client.SendAsync(action);
    actRes.EnsureSuccessStatusCode();
  }

  [Fact]
  public async Task AcceptNpcContract_AfterAdvance_PlayerShowsContract()
  {
    await using var factory = new IsolatedFactory();
    WorldPersistenceTestHooks.ResetInMemorySnapshot();
    var client = factory.CreateClient();
    var created = await CreatePlayer(client);
    var playerId = created.GetProperty("id").GetString()!;

    var request = new HttpRequestMessage(HttpMethod.Post, $"/players/{playerId}/actions")
    {
      Content = JsonContent.Create(new
      {
        type = "acceptNpcContract",
        category = "grain",
        quantity = 1,
        contractCostFen = 1,
        dueTick = 1,
      }),
    };
    request.Headers.Add("X-Player-Id", playerId);
    var submit = await client.SendAsync(request);
    submit.EnsureSuccessStatusCode();
    var submitDoc = await submit.Content.ReadFromJsonAsync<JsonElement>();
    Assert.True(submitDoc.GetProperty("accepted").GetBoolean());

    await client.PostAsJsonAsync("/world/advance", new { ticks = 1 });

    var player = await client.GetFromJsonAsync<JsonElement>($"/players/{playerId}");
    var contracts = player.GetProperty("acceptedContracts").EnumerateArray().ToList();
    Assert.Single(contracts);
    Assert.Equal("grain", contracts[0].GetProperty("category").GetString());
    Assert.Equal(1, contracts[0].GetProperty("quantity").GetInt32());
    Assert.Equal(25, contracts[0].GetProperty("dueTick").GetInt32());
  }

  [Fact]
  public async Task WeChatSession_NotConfigured_Returns503()
  {
    await using var factory = new IsolatedFactory();
    WorldPersistenceTestHooks.ResetInMemorySnapshot();
    var client = factory.CreateClient();
    var response = await client.PostAsJsonAsync("/sessions/wechat", new { code = "abc" });
    Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    var doc = await response.Content.ReadFromJsonAsync<JsonElement>();
    Assert.Equal("wechat_not_configured", doc.GetProperty("error").GetString());
  }

  [Fact]
  public async Task DevSession_BearerAuthWorks()
  {
    await using var factory = new IsolatedFactory();
    WorldPersistenceTestHooks.ResetInMemorySnapshot();
    var client = factory.CreateClient();
    var player = await CreatePlayer(client);
    var pid = player.GetProperty("id").GetString()!;
    var session = await client.PostAsJsonAsync("/sessions/dev", new { playerId = pid });
    var token = (await session.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;

    var request = new HttpRequestMessage(HttpMethod.Post, $"/players/{pid}/actions")
    {
      Content = JsonContent.Create(new { type = "buyFromNpc", category = "grain", quantity = 1 }),
    };
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    var response = await client.SendAsync(request);
    response.EnsureSuccessStatusCode();
  }

  [Fact]
  public async Task OpsDaily_BeforeDayClose_ReturnsClosedFalse()
  {
    await using var factory = new IsolatedFactory();
    WorldPersistenceTestHooks.ResetInMemorySnapshot();
    var client = factory.CreateClient();
    var response = await client.GetAsync("/ops/daily");
    var doc = await response.Content.ReadFromJsonAsync<JsonElement>();
    Assert.False(doc.GetProperty("closed").GetBoolean());
  }

  private static async Task<JsonElement> CreatePlayer(HttpClient client)
  {
    var response = await client.PostAsJsonAsync("/players", new
    {
      shopName = "ExtendedShop",
      sign = "s",
      primaryCategory = "grain",
    });
    response.EnsureSuccessStatusCode();
    return await response.Content.ReadFromJsonAsync<JsonElement>();
  }

  private sealed class IsolatedFactory : WebApplicationFactory<Program>;

  private sealed class FakeWeChatClient : IWeChatSessionClient
  {
    public Task<WeChatSessionResult?> ExchangeCodeAsync(string code, CancellationToken cancellationToken = default) =>
      Task.FromResult<WeChatSessionResult?>(new WeChatSessionResult("openid-test", "sk"));
  }

  private sealed class WeChatConfiguredFactory : WebApplicationFactory<Program>
  {
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
      builder.ConfigureAppConfiguration((_, config) =>
      {
        config.AddInMemoryCollection(new Dictionary<string, string?>
        {
          ["WeChat:AppId"] = "wx-test",
          ["WeChat:AppSecret"] = "secret-test",
        });
      });
      builder.ConfigureServices(services =>
      {
        var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(IWeChatSessionClient));
        if (descriptor != null) services.Remove(descriptor);
        services.AddSingleton<IWeChatSessionClient, FakeWeChatClient>();
      });
    }
  }
}