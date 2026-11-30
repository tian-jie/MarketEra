using MarketEra.Api.Persistence;
using MarketEra.Economy.Accounts;
using MarketEra.Economy.Scenario;
using MarketEra.Economy.Simulation;
using MarketEra.Economy.State;

namespace MarketEra.Api;

public sealed class WorldHost
{
  private EconomySimulation _sim;
  private readonly Dictionary<string, ShopRecord> _shops = new();
  private readonly Dictionary<string, List<GuildMessageDto>> _guildMessages = new(StringComparer.Ordinal);
  private static readonly string[] Regions = ["main", "east", "west"];
  private static readonly int[] DriftDirections = [1, 1, 1, 1, 1, 1, 1];
  private static readonly string[] Categories = ["grain", "cloth", "iron"];

  public WorldHost(IConfiguration configuration)
  {
    var joinGrant = configuration.GetValue<long>("JoinGrantFen", 300_000);
    JoinGrantFen = joinGrant;

    var parametersPath = ResolveParametersPath();
    var parameters = EconomyParametersLoader.LoadFromFile(parametersPath, DriftDirections);
    _sim = EconomySimulation.CreateLiveWorld(parameters, Categories, seed: 1001);
  }

  public long JoinGrantFen { get; }

  public EconomySimulation Simulation => _sim;

  public bool ShopExists(string playerId) => _shops.ContainsKey(playerId);

  public bool TryGetShop(string playerId, out ShopRecord shop) => _shops.TryGetValue(playerId, out shop!);

  public ShopRecord CreatePlayer(string shopName, string sign, string primaryCategory)
  {
    var id = Guid.NewGuid().ToString("N");
    _sim.AddPlayer(id, JoinGrantFen);
    var shop = new ShopRecord(id, shopName, sign, primaryCategory);
    _shops[id] = shop;
    return shop;
  }

  public ShopRecord CreatePlayerWithId(string id, string shopName, string sign, string primaryCategory)
  {
    _sim.AddPlayer(id, JoinGrantFen);
    var shop = new ShopRecord(id, shopName, sign, primaryCategory);
    _shops[id] = shop;
    return shop;
  }

  public ShopRecord EnsureShopForOpenId(string openId)
  {
    if (_shops.TryGetValue(openId, out var existing))
      return existing;

    var shopName = openId.Length <= 12 ? openId : openId[..12];
    return CreatePlayerWithId(openId, shopName, "", "grain");
  }

  public GuildAccount CreateGuild(string name, string founderId, string? guildId = null)
  {
    var id = guildId ?? Guid.NewGuid().ToString("N");
    return _sim.CreateGuild(id, name, founderId);
  }

  public bool TryJoinGuild(string playerId, string guildId) => _sim.TryJoinGuild(playerId, guildId);

  public bool TryGetGuildMessages(string guildId, out List<GuildMessageDto> messages) =>
    _guildMessages.TryGetValue(guildId, out messages!);

  public void PostGuildMessage(string guildId, string playerId, string text, int tick)
  {
    if (!_guildMessages.TryGetValue(guildId, out var list))
    {
      list = [];
      _guildMessages[guildId] = list;
    }

    list.Add(new GuildMessageDto { PlayerId = playerId, Text = text, Tick = tick });
    while (list.Count > 50)
      list.RemoveAt(0);
  }

  public ApiWorldSnapshot BuildSnapshot() => new()
  {
    Engine = _sim.ExportState(),
    Shops = _shops.Values.ToDictionary(
      s => s.Id,
      s => new ShopRecordDto { Id = s.Id, ShopName = s.ShopName, Sign = s.Sign, PrimaryCategory = s.PrimaryCategory },
      StringComparer.Ordinal),
    GuildMessages = _guildMessages.ToDictionary(kv => kv.Key, kv => kv.Value.ToList(), StringComparer.Ordinal),
  };

  public void RestoreFromSnapshot(ApiWorldSnapshot snapshot)
  {
    _sim = EconomySimulation.ImportState(snapshot.Engine);
    _shops.Clear();
    foreach (var (id, dto) in snapshot.Shops)
      _shops[id] = new ShopRecord(dto.Id, dto.ShopName, dto.Sign, dto.PrimaryCategory);
    _guildMessages.Clear();
    foreach (var (gid, msgs) in snapshot.GuildMessages)
      _guildMessages[gid] = msgs.ToList();
  }

  public static bool IsKnownRegion(string region) => Regions.Contains(region, StringComparer.Ordinal);

  public static bool IsKnownCategory(string category, EconomySimulation sim) =>
    sim.Categories.Contains(category, StringComparer.Ordinal);

  public static string ResolveParametersPath()
  {
    var candidates = new[]
    {
      Path.Combine(AppContext.BaseDirectory, "scenarios", "phase0-parameters.json"),
      Path.Combine(Directory.GetCurrentDirectory(), "scenarios", "phase0-parameters.json"),
    };

    foreach (var path in candidates)
    {
      if (File.Exists(path))
        return Path.GetFullPath(path);
    }

    throw new FileNotFoundException("phase0-parameters.json not found");
  }
}

public sealed record ShopRecord(string Id, string ShopName, string Sign, string PrimaryCategory);