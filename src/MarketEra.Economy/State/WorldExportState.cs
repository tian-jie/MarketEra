using MarketEra.Economy.Accounts;
using MarketEra.Economy.Market;
using MarketEra.Economy.Scenario;

namespace MarketEra.Economy.State;

public sealed class WorldExportState
{
    public required long Seed { get; init; }
    public required EconomyParameters Parameters { get; init; }
    public required List<string> Categories { get; init; }
    public int CurrentTick { get; init; }
    public long LoanBookCash { get; init; }
    public long OpeningCirculatingCash { get; init; }
    public long CumulativeMint { get; init; }
    public long CumulativeBurn { get; init; }
    public Dictionary<string, long> NpcBasePrices { get; init; } = new();
    public List<ExportedPlayer> Players { get; init; } = [];
    public List<ExportedGuild> Guilds { get; init; } = [];
    public List<Order> OpenOrders { get; init; } = [];
    public long NextOrderId { get; init; }
    public int NextArrivalSequence { get; init; }
    public Dictionary<int, List<ScheduledAction>> PendingActionsByTick { get; init; } = new();
    public ulong RngState { get; init; }
}

public sealed class ExportedPlayer
{
    public required string Id { get; init; }
    public long Cash { get; init; }
    public int OpeningDay { get; init; }
    public bool InDistress { get; init; }
    public bool InsuranceActive { get; init; }
    public long CumulativeInsurancePremiumPaid { get; init; }
    public long CumulativeInsurancePayoutReceived { get; init; }
    public long LoanPrincipal { get; init; }
    public long UnpaidInterest { get; init; }
    public long GuildLoanPrincipal { get; init; }
    public long UnpaidGuildInterest { get; init; }
    public long DailyBankPrincipalFen { get; init; }
    public long VoluntaryInvestmentExposure { get; init; }
    public int Reputation { get; init; }
    public string? GuildId { get; init; }
    public Accounts.SkillLevels Skills { get; init; } = new();
    public List<InventoryLot> Inventory { get; init; } = [];
    public List<AcceptedNpcContract> AcceptedContracts { get; init; } = [];
    public List<PendingOrderDefault> OverdueContracts { get; init; } = [];
    public List<PlayerCashLedgerLine> CashLedger { get; init; } = [];
}

public sealed class ExportedGuild
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public long PoolCash { get; init; }
    public List<string> MemberIds { get; init; } = [];
}