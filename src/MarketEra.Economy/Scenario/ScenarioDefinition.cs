using System.Text.Json;
using System.Text.Json.Serialization;

namespace MarketEra.Economy.Scenario;

public sealed class ScenarioDefinition
{
    public string? Comment { get; init; }
    public required long Seed { get; init; }
    public required EconomyParameters Parameters { get; init; }
    public required List<string> Categories { get; init; }
    public required List<PlayerDefinition> Players { get; init; }
    public List<ScheduledAction> Schedule { get; init; } = [];

    public static ScenarioDefinition LoadFromJson(string json) => ScenarioLoader.LoadFromJson(json);

    public static ScenarioDefinition LoadFromFile(string path) => ScenarioLoader.LoadFromFile(path);

    public void Validate()
    {
        Parameters.Validate(Categories);
        if (Players.Count == 0)
            throw new ScenarioValidationException("at least one player required");
        var ids = new HashSet<string>();
        foreach (var p in Players)
        {
            if (!ids.Add(p.Id))
                throw new ScenarioValidationException($"duplicate player id {p.Id}");
        }

        foreach (var action in Schedule)
        {
            if (action is CompleteNpcContractAction { PayoutUsesAskMargin: true })
            {
                if (Parameters.NpcContractMarginBps <= 0)
                    throw new ScenarioValidationException("npc_contract_margin_bps must be > 0 when payoutUsesAskMargin is used");
            }
        }
    }
}

public sealed class PlayerDefinition
{
    public required string Id { get; init; }
    public long InitialCash { get; init; }
    public int OpeningDay { get; init; } = 1;
    public Dictionary<string, int> InitialInventory { get; init; } = new();
    public long InitialInventoryCostPerUnit { get; init; }
    public SkillLevels Skills { get; init; } = new();
}

public sealed class SkillLevels
{
    public int Commerce { get; init; }
    public int Negotiation { get; init; }
    public int Craft { get; init; }
    public int Finance { get; init; }
    public int Management { get; init; }

    public int Get(SkillLine line) => line switch
    {
        SkillLine.Commerce => Commerce,
        SkillLine.Negotiation => Negotiation,
        SkillLine.Craft => Craft,
        SkillLine.Finance => Finance,
        SkillLine.Management => Management,
        _ => 0,
    };
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(PlaceOrderAction), "placeOrder")]
[JsonDerivedType(typeof(BuyFromNpcAction), "buyFromNpc")]
[JsonDerivedType(typeof(SellToNpcAction), "sellToNpc")]
[JsonDerivedType(typeof(TrainSkillAction), "trainSkill")]
[JsonDerivedType(typeof(DrawLoanAction), "drawLoan")]
[JsonDerivedType(typeof(RepayLoanAction), "repayLoan")]
[JsonDerivedType(typeof(BuyInsuranceAction), "buyInsurance")]
[JsonDerivedType(typeof(CompleteNpcContractAction), "completeNpcContract")]
[JsonDerivedType(typeof(AcceptNpcContractAction), "acceptNpcContract")]
[JsonDerivedType(typeof(InvestAction), "invest")]
[JsonDerivedType(typeof(ProcessCraftAction), "processCraft")]
[JsonDerivedType(typeof(SetInstallmentAction), "setInstallment")]
[JsonDerivedType(typeof(GuildDonateAction), "guildDonate")]
[JsonDerivedType(typeof(GuildBorrowAction), "guildBorrow")]
[JsonDerivedType(typeof(GuildRepayAction), "guildRepay")]
public abstract class ScheduledAction
{
    public required int Tick { get; init; }
    public required string PlayerId { get; init; }
}

public sealed class PlaceOrderAction : ScheduledAction
{
    public string Region { get; init; } = "main";
    public required OrderSide Side { get; init; }
    public required string Category { get; init; }
    public required long LimitPriceFen { get; init; }
    public required int Quantity { get; init; }
}

public sealed class BuyFromNpcAction : ScheduledAction
{
    public required string Category { get; init; }
    public required int Quantity { get; init; }
}

public sealed class SellToNpcAction : ScheduledAction
{
    public required string Category { get; init; }
    public required int Quantity { get; init; }
    public string? LotId { get; init; }
}

public sealed class TrainSkillAction : ScheduledAction
{
    public required SkillLine Skill { get; init; }
    public required int DestinationLevel { get; init; }
}

public sealed class DrawLoanAction : ScheduledAction
{
    public required long Amount { get; init; }
}

public sealed class RepayLoanAction : ScheduledAction
{
    public required long PrincipalAmount { get; init; }
    public long InterestAmount { get; init; }
}

public sealed class BuyInsuranceAction : ScheduledAction
{
    public required RiskEventType RiskType { get; init; }
}

public sealed class CompleteNpcContractAction : ScheduledAction
{
    public required string Category { get; init; }
    public required int Quantity { get; init; }
    public long PayoutFen { get; init; }
    public bool PayoutUsesAskMargin { get; init; }
    public string? LotId { get; init; }
}

public sealed class AcceptNpcContractAction : ScheduledAction
{
    public required string Category { get; init; }
    public required int Quantity { get; init; }
    public required long ContractCostFen { get; init; }
    public int DueTick { get; init; }
}

public sealed class InvestAction : ScheduledAction
{
    public required long PrincipalFen { get; init; }
}

public sealed class ProcessCraftAction : ScheduledAction
{
    public required int Runs { get; init; }
}

public sealed class SetInstallmentAction : ScheduledAction
{
    public required long DailyAmountFen { get; init; }
}

public sealed class GuildDonateAction : ScheduledAction
{
    public required long AmountFen { get; init; }
}

public sealed class GuildBorrowAction : ScheduledAction
{
    public required long AmountFen { get; init; }
}

public sealed class GuildRepayAction : ScheduledAction
{
    public required long PrincipalAmountFen { get; init; }
    public long InterestAmountFen { get; init; }
}