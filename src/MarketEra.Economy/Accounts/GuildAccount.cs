namespace MarketEra.Economy.Accounts;

public sealed class GuildAccount
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public long PoolCash { get; set; }
    public HashSet<string> MemberIds { get; } = new(StringComparer.Ordinal);
}