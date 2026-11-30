using MarketEra.Economy;
using MarketEra.Economy.Accounts;
using MarketEra.Economy.Scenario;
using MarketEra.Economy.Simulation;

namespace MarketEra.Economy.Tests;

public class Phase1EconomyTests
{
    private static EconomySimulation LiveSim()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "scenarios", "phase0-parameters.json");
        var parameters = EconomyParametersLoader.LoadFromFile(path, [1, 1, 1, 1, 1, 1, 1]);
        return EconomySimulation.CreateLiveWorld(parameters, ["grain", "cloth", "iron"], 42);
    }

    [Fact]
    public void PlayerTrade_IncrementsReputationPerUnit()
    {
        var sim = LiveSim();
        sim.AddPlayer("a", 500_000);
        sim.AddPlayer("b", 500_000);
        sim.Submit(new BuyFromNpcAction { Tick = 1, PlayerId = "a", Category = "grain", Quantity = 2 });
        sim.Submit(new BuyFromNpcAction { Tick = 1, PlayerId = "b", Category = "grain", Quantity = 2 });
        sim.Advance(1);
        sim.Submit(new PlaceOrderAction
        {
            Tick = sim.OpenTick, PlayerId = "a", Region = "main", Side = OrderSide.Sell,
            Category = "grain", LimitPriceFen = 10_000, Quantity = 2,
        });
        sim.Submit(new PlaceOrderAction
        {
            Tick = sim.OpenTick, PlayerId = "b", Region = "main", Side = OrderSide.Buy,
            Category = "grain", LimitPriceFen = 10_000, Quantity = 2,
        });
        sim.Advance(1);
        Assert.Equal(2, sim.GetPlayer("a").Reputation);
        Assert.Equal(2, sim.GetPlayer("b").Reputation);
    }

    [Fact]
    public void CompleteNpcContract_IncrementsReputation()
    {
        var sim = LiveSim();
        sim.AddPlayer("p", 500_000);
        sim.Submit(new BuyFromNpcAction { Tick = 1, PlayerId = "p", Category = "grain", Quantity = 3 });
        sim.Advance(1);
        sim.Submit(new CompleteNpcContractAction
        {
            Tick = sim.OpenTick, PlayerId = "p", Category = "grain", Quantity = 3, PayoutUsesAskMargin = true,
        });
        sim.Advance(1);
        Assert.Equal(3, sim.GetPlayer("p").Reputation);
    }

    [Fact]
    public void GuildDonateAndBorrow_ConservesCash()
    {
        var sim = LiveSim();
        sim.AddPlayer("p", 200_000);
        var guild = sim.CreateGuild("g1", "Test Guild", "p");
        var before = sim.CirculatingCash();
        sim.Submit(new GuildDonateAction { Tick = 1, PlayerId = "p", AmountFen = 50_000 });
        sim.Advance(1);
        Assert.Equal(50_000, guild.PoolCash);
        Assert.Equal(before, sim.CirculatingCash());
        sim.Submit(new GuildBorrowAction { Tick = sim.OpenTick, PlayerId = "p", AmountFen = 20_000 });
        sim.Advance(1);
        Assert.Equal(30_000, guild.PoolCash);
        Assert.Equal(before, sim.CirculatingCash());
        Assert.Equal(0, sim.ConservationDifference);
    }

    [Fact]
    public void BankInstallment_AfterInterest_ReducesPrincipal()
    {
        var sim = LiveSim();
        sim.AddPlayer("p", 100_000);
        sim.Submit(new DrawLoanAction { Tick = 1, PlayerId = "p", Amount = 50_000 });
        sim.Submit(new SetInstallmentAction { Tick = 1, PlayerId = "p", DailyAmountFen = 10_000 });
        sim.Advance(1);
        var principalBefore = sim.GetPlayer("p").LoanPrincipal;
        sim.Advance(Constants.TicksPerDay);
        var principalAfter = sim.GetPlayer("p").LoanPrincipal;
        Assert.True(principalAfter < principalBefore);
        Assert.Equal(0, sim.ConservationDifference);
    }

    [Fact]
    public void ExportImport_RoundTripPreservesCashAndConservation()
    {
        var sim = LiveSim();
        sim.AddPlayer("p", 300_000);
        sim.CreateGuild("g1", "G", "p");
        sim.Submit(new GuildDonateAction { Tick = 1, PlayerId = "p", AmountFen = 10_000 });
        sim.Advance(Constants.TicksPerDay);
        var exported = sim.ExportState();
        var cashBefore = sim.CirculatingCash();
        var imported = EconomySimulation.ImportState(exported);
        Assert.Equal(cashBefore, imported.CirculatingCash());
        Assert.Equal(0, imported.ConservationDifference);
        Assert.Equal(10_000, imported.Guilds["g1"].PoolCash);
    }

    [Fact]
    public void LastCompletedDayMetrics_NullUntilDayCloses()
    {
        var sim = LiveSim();
        sim.AddPlayer("p", 100_000);
        Assert.Null(sim.LastCompletedDayMetrics);
        sim.Advance(Constants.TicksPerDay);
        Assert.NotNull(sim.LastCompletedDayMetrics);
        Assert.Equal(1, sim.LastCompletedDayMetrics!.Day);
    }

    [Fact]
    public void CashLedger_RecordsNpcBuy()
    {
        var sim = LiveSim();
        sim.AddPlayer("p", 100_000);
        sim.Submit(new BuyFromNpcAction { Tick = 1, PlayerId = "p", Category = "grain", Quantity = 1 });
        sim.Advance(1);
        var lines = sim.GetPlayer("p").CashLedger;
        Assert.Contains(lines, l => l.Kind == CashLedgerKind.BuyFromNpc && l.AmountFen < 0);
    }
}