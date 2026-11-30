namespace MarketEra.Economy.Accounts;

public sealed class PlayerAccount
{
    public required string Id { get; init; }
    public long Cash { get; set; }
    public int OpeningDay { get; init; } = 1;
    public bool InDistress { get; set; }
    public bool InsuranceActive { get; set; }
    public long CumulativeInsurancePremiumPaid { get; set; }
    public long CumulativeInsurancePayoutReceived { get; set; }
    public long LoanPrincipal { get; set; }
    public long UnpaidInterest { get; set; }
    public long GuildLoanPrincipal { get; set; }
    public long UnpaidGuildInterest { get; set; }
    public long DailyBankPrincipalFen { get; set; }
    public long VoluntaryInvestmentExposure { get; set; }
    public int Reputation { get; set; }
    public string? GuildId { get; set; }

    public SkillLevels Skills { get; set; } = new();
    public List<InventoryLot> Inventory { get; } = [];
    public List<AcceptedNpcContract> AcceptedContracts { get; } = [];
    public List<PendingOrderDefault> OverdueContracts { get; } = [];
    public List<PlayerCashLedgerLine> CashLedger { get; } = [];

    public int CategoryQuantity(string category) =>
        Inventory.Where(l => l.Category == category).Sum(l => l.Quantity);

    public long InventoryCostTotal() =>
        Inventory.Sum(l => l.TotalCostFen);

    public long NetWorth()
    {
        var nw = Cash + InventoryCostTotal() - LoanPrincipal - UnpaidInterest - GuildLoanPrincipal - UnpaidGuildInterest;
        return nw < 0 ? 0 : nw;
    }

    public void AdjustReputation(int delta) => Reputation = Math.Max(0, Reputation + delta);

    public int DistinctInventoryCategories() =>
        Inventory.Where(l => l.Quantity > 0).Select(l => l.Category).Distinct().Count();
}

public sealed class SkillLevels
{
    public int Commerce { get; set; }
    public int Negotiation { get; set; }
    public int Craft { get; set; }
    public int Finance { get; set; }
    public int Management { get; set; }

    public int Get(SkillLine line) => line switch
    {
        SkillLine.Commerce => Commerce,
        SkillLine.Negotiation => Negotiation,
        SkillLine.Craft => Craft,
        SkillLine.Finance => Finance,
        SkillLine.Management => Management,
        _ => 0,
    };

    public void Set(SkillLine line, int value)
    {
        switch (line)
        {
            case SkillLine.Commerce: Commerce = value; break;
            case SkillLine.Negotiation: Negotiation = value; break;
            case SkillLine.Craft: Craft = value; break;
            case SkillLine.Finance: Finance = value; break;
            case SkillLine.Management: Management = value; break;
        }
    }
}

public sealed class AcceptedNpcContract
{
    public required string Category { get; init; }
    public required int Quantity { get; init; }
    public required long PayoutFen { get; init; }
    public required int DueTick { get; init; }
    public long MarginHeld { get; set; }
}

public sealed class PendingOrderDefault
{
    public required string Category { get; init; }
    public required long ExposureFen { get; init; }
}