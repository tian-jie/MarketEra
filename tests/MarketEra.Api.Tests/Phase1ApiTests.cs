using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MarketEra.Api.Tests;

public class Phase1ApiTests
{
  private const long NpcAskGrain = 10_200;
  private const int TradeTaxBps = 300;

  private static IsolatedFactory CreateFactory()
  {
    MarketEra.Api.Services.WorldPersistenceTestHooks.ResetInMemorySnapshot();
    return new();
  }

  [Fact]
  public async Task PlayerTradeAndConservation()
  {
    await using var factory = CreateFactory();
    var client = factory.CreateClient();

    var playerA = await CreatePlayer(client, "ShopA");
    var playerB = await CreatePlayer(client, "ShopB");

    var reject = await PostAction(client, playerA, new
    {
      type = "placeOrder",
      region = "main",
      side = "sell",
      category = "grain",
      limitPriceFen = 10_000,
      quantity = 4,
    });
    Assert.False(reject.Document.GetProperty("accepted").GetBoolean());
    Assert.NotEqual(HttpStatusCode.InternalServerError, reject.StatusCode);

    var cashA0 = playerA.CashFen;
    var cashB0 = playerB.CashFen;

    await PostAction(client, playerA, new { type = "buyFromNpc", category = "grain", quantity = 4 });
    await PostAction(client, playerB, new { type = "buyFromNpc", category = "grain", quantity = 4 });
    await Advance(client, 1);

    playerA = await GetPlayer(client, playerA.Id);
    playerB = await GetPlayer(client, playerB.Id);
    Assert.Equal(cashA0 - 4 * NpcAskGrain, playerA.CashFen);
    Assert.Equal(cashB0 - 4 * NpcAskGrain, playerB.CashFen);

    await PostAction(client, playerA, new
    {
      type = "placeOrder",
      region = "main",
      side = "sell",
      category = "grain",
      limitPriceFen = 10_000,
      quantity = 4,
    });
    await PostAction(client, playerB, new
    {
      type = "placeOrder",
      region = "main",
      side = "buy",
      category = "grain",
      limitPriceFen = 10_000,
      quantity = 4,
    });
    await Advance(client, 1);

    playerA = await GetPlayer(client, playerA.Id);
    playerB = await GetPlayer(client, playerB.Id);

    var notional = 10_000L * 4;
    var tax = notional * TradeTaxBps / 10_000;
    Assert.Equal(cashA0 - 4 * NpcAskGrain + notional - tax, playerA.CashFen);
    Assert.Equal(cashB0 - 4 * NpcAskGrain - notional, playerB.CashFen);

    var world = await GetWorld(client);
    Assert.Equal(0, world.GetProperty("conservationDifference").GetInt64());
  }

  [Fact]
  public async Task PlaceOrderOutsideBand_Rejected()
  {
    await using var factory = CreateFactory();
    var client = factory.CreateClient();
    var player = await CreatePlayer(client, "BandShop");

    var response = await PostAction(client, player, new
    {
      type = "placeOrder",
      region = "main",
      side = "buy",
      category = "grain",
      limitPriceFen = 5_000,
      quantity = 1,
    });

    Assert.False(response.Document.GetProperty("accepted").GetBoolean());
    Assert.Equal("band", response.Document.GetProperty("reason").GetString());
  }

  [Fact]
  public async Task OrdersInDifferentRegions_DoNotCross()
  {
    await using var factory = CreateFactory();
    var client = factory.CreateClient();
    var seller = await CreatePlayer(client, "EastSeller");
    var buyer = await CreatePlayer(client, "WestBuyer");

    await PostAction(client, seller, new { type = "buyFromNpc", category = "grain", quantity = 2 });
    await PostAction(client, buyer, new { type = "buyFromNpc", category = "grain", quantity = 2 });
    await Advance(client, 1);

    seller = await GetPlayer(client, seller.Id);
    buyer = await GetPlayer(client, buyer.Id);
    var sellerQty = GrainQty(seller);
    var buyerQty = GrainQty(buyer);

    await PostAction(client, seller, new
    {
      type = "placeOrder",
      region = "east",
      side = "sell",
      category = "grain",
      limitPriceFen = 10_000,
      quantity = 2,
    });
    await PostAction(client, buyer, new
    {
      type = "placeOrder",
      region = "main",
      side = "buy",
      category = "grain",
      limitPriceFen = 10_000,
      quantity = 2,
    });
    await Advance(client, 1);

    seller = await GetPlayer(client, seller.Id);
    buyer = await GetPlayer(client, buyer.Id);
    Assert.Equal(sellerQty, GrainQty(seller));
    Assert.Equal(buyerQty, GrainQty(buyer));
  }

  [Fact]
  public async Task PlayerAction_HeaderMismatch_Returns403()
  {
    await using var factory = CreateFactory();
    var client = factory.CreateClient();
    var player = await CreatePlayer(client, "AuthShop");

    var request = new HttpRequestMessage(HttpMethod.Post, $"/players/{player.Id}/actions")
    {
      Content = JsonContent.Create(new { type = "buyFromNpc", category = "grain", quantity = 1 }),
    };
    request.Headers.Add("X-Player-Id", "someone-else");

    var response = await client.SendAsync(request);
    Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
  }

  [Fact]
  public async Task Advance24Ticks_ChargesRent()
  {
    await using var factory = CreateFactory();
    var client = factory.CreateClient();
    var player = await CreatePlayer(client, "RentShop");
    var cash0 = player.CashFen;

    await Advance(client, 24);

    player = await GetPlayer(client, player.Id);
    Assert.Equal(cash0 - 1_200, player.CashFen);

    var world = await GetWorld(client);
    Assert.Equal(0, world.GetProperty("conservationDifference").GetInt64());
  }

  [Fact]
  public async Task CompleteNpcContract_IgnoresClientPayoutFen()
  {
    await using var factory = CreateFactory();
    var client = factory.CreateClient();
    var player = await CreatePlayer(client, "ContractShop");
    var cash0 = player.CashFen;

    await PostAction(client, player, new { type = "buyFromNpc", category = "grain", quantity = 4 });
    await Advance(client, 1);
    var cashAfterBuy = (await GetPlayer(client, player.Id)).CashFen;
    Assert.Equal(cash0 - 4 * NpcAskGrain, cashAfterBuy);

    var response = await PostAction(client, player, new
    {
      type = "completeNpcContract",
      category = "grain",
      quantity = 4,
      payoutFen = 1,
    });
    Assert.True(response.Document.GetProperty("accepted").GetBoolean());
    await Advance(client, 1);

    player = await GetPlayer(client, player.Id);
    const long expectedPayout = 51_000;
    Assert.Equal(cashAfterBuy + expectedPayout, player.CashFen);
  }

  private static int GrainQty(PlayerDto player) =>
    player.Inventory.FirstOrDefault(i => i.Category == "grain")?.Quantity ?? 0;

  private static async Task<PlayerDto> CreatePlayer(HttpClient client, string shopName)
  {
    var response = await client.PostAsJsonAsync("/players", new
    {
      shopName,
      sign = "sign",
      primaryCategory = "grain",
    });
    response.EnsureSuccessStatusCode();
    var doc = await response.Content.ReadFromJsonAsync<JsonElement>();
    return new PlayerDto(
      doc.GetProperty("id").GetString()!,
      doc.GetProperty("cashFen").GetInt64(),
      []);
  }

  private static async Task<PlayerDto> GetPlayer(HttpClient client, string id)
  {
    var response = await client.GetAsync($"/players/{id}");
    response.EnsureSuccessStatusCode();
    var doc = await response.Content.ReadFromJsonAsync<JsonElement>();
    var inventory = doc.GetProperty("inventory").EnumerateArray()
      .Select(el => new InventoryDto(el.GetProperty("category").GetString()!, el.GetProperty("quantity").GetInt32()))
      .ToList();
    return new PlayerDto(id, doc.GetProperty("cashFen").GetInt64(), inventory);
  }

  private static async Task<JsonElement> GetWorld(HttpClient client)
  {
    var response = await client.GetAsync("/world");
    response.EnsureSuccessStatusCode();
    return (await response.Content.ReadFromJsonAsync<JsonElement>())!;
  }

  private static async Task Advance(HttpClient client, int ticks)
  {
    var response = await client.PostAsJsonAsync("/world/advance", new { ticks });
    response.EnsureSuccessStatusCode();
  }

  private static async Task<ActionResult> PostAction(HttpClient client, PlayerDto player, object body)
  {
    var request = new HttpRequestMessage(HttpMethod.Post, $"/players/{player.Id}/actions")
    {
      Content = JsonContent.Create(body),
    };
    request.Headers.Add("X-Player-Id", player.Id);

    var response = await client.SendAsync(request);
    var text = await response.Content.ReadAsStringAsync();
    using var doc = JsonDocument.Parse(text);
    return new ActionResult(response.StatusCode, doc.RootElement.Clone());
  }

  private sealed class IsolatedFactory : WebApplicationFactory<Program>;

  private sealed record PlayerDto(string Id, long CashFen, List<InventoryDto> Inventory);

  private sealed record InventoryDto(string Category, int Quantity);

  private sealed record ActionResult(HttpStatusCode StatusCode, JsonElement Document)
  {
    public bool Accepted => Document.TryGetProperty("accepted", out var el) && el.GetBoolean();
  }
}