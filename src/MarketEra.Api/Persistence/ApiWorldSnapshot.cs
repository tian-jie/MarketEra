using System.Text.Json.Serialization;
using MarketEra.Economy.State;

namespace MarketEra.Api.Persistence;

public sealed class ApiWorldSnapshot
{
    public required WorldExportState Engine { get; init; }
    public Dictionary<string, ShopRecordDto> Shops { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, List<GuildMessageDto>> GuildMessages { get; init; } = new(StringComparer.Ordinal);
}

public sealed class ShopRecordDto
{
    public required string Id { get; init; }
    public required string ShopName { get; init; }
    public string Sign { get; init; } = "";
    public required string PrimaryCategory { get; init; }
}

public sealed class GuildMessageDto
{
    public required string PlayerId { get; init; }
    public required string Text { get; init; }
    public int Tick { get; init; }
}