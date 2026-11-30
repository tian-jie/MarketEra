using MarketEra.Economy.Accounts;
using MarketEra.Economy.Scenario;
using MarketEra.Economy.Simulation;

namespace MarketEra.Economy.Tests;

public class Phase0ScenarioTests
{
    private static string ScenarioPath(string fileName) =>
        Path.GetFullPath(Path.Combine("..", "..", "..", "..", "..", "scenarios", fileName));

    [Fact]
    public void Baseline_RatioInBandAndConservation()
    {
        var scenario = ScenarioLoader.LoadFromFile(ScenarioPath("baseline.json"));
        var result = new EconomySimulation(scenario).Run();
        Assert.All(result.Days, d => Assert.Equal(0, d.ConservationDifference));
        Assert.Equal(0, result.FinalConservationDifference);

        var mint = result.MintExcludingDay1;
        var burn = result.BurnExcludingDay1;
        Assert.True(burn > 0);
        Assert.True(mint * 10 >= burn * 11, $"mint*10={mint * 10} burn*11={burn * 11}");
        Assert.True(mint * 10 <= burn * 13, $"mint*10={mint * 10} burn*13={burn * 13}");
        Assert.True(result.RatioWithinBand);

        var sim = new EconomySimulation(scenario);
        sim.Run();
        foreach (var id in scenario.Players.Select(p => p.Id))
            Assert.True(sim.GetPlayer(id).Cash >= 0);
    }

    [Fact]
    public void ColdStart_Conservation()
    {
        var scenario = ScenarioLoader.LoadFromFile(ScenarioPath("cold-start.json"));
        var opening = scenario.Players.Sum(p => p.InitialCash) + scenario.Parameters.LoanBookEndowment;
        var sim = new EconomySimulation(scenario);
        var result = sim.Run();
        Assert.All(result.Days, d => Assert.Equal(0, d.ConservationDifference));
        var afterRent = opening - scenario.Parameters.RentPerDay;
        Assert.Equal(afterRent, result.Days[0].CirculatingCash);
        Assert.Equal(afterRent - scenario.Parameters.RentPerDay, result.Days[1].CirculatingCash);
        Assert.All(result.Days, d => Assert.Equal(0, d.PlayerPlayerQuantity));
        Assert.Equal(3, result.Days.Sum(d => d.PlayerNpcQuantity));

        var spread = scenario.Parameters.NpcSpreadBps;
        foreach (var cat in scenario.Categories)
        {
            var basePrice = sim.NpcBasePrice(cat);
            Assert.True(basePrice > 0);
            var bid = MoneyMath.NpcBid(basePrice, spread);
            var ask = MoneyMath.NpcAsk(basePrice, spread);
            Assert.True(bid < ask);
        }
    }

    [Fact]
    public void Hoard_RejectsCapAndBand_Conservation()
    {
        var scenario = ScenarioLoader.LoadFromFile(ScenarioPath("hoard.json"));
        var p = scenario.Parameters;
        var result = new EconomySimulation(scenario).Run();
        Assert.All(result.Days, d => Assert.Equal(0, d.ConservationDifference));
        Assert.True(result.Days.Sum(d => d.Rejects.PositionCap) > 0);
        Assert.True(result.Days.Sum(d => d.Rejects.Band) > 0);
        Assert.True(result.Days.Sum(d => d.PlayerPlayerQuantity) > 0);

        foreach (var day in result.Days.Where(d => d.PlayerPlayerQuantity > 0))
        {
            Assert.True(day.PriceIndexBpsByCategory.TryGetValue("grain", out var grainIndex));
            Assert.InRange(grainIndex, p.BandLowBps, p.BandHighBps);
        }
    }

    [Fact]
    public void Risk_DeterministicLosses_Conservation()
    {
        var scenario = ScenarioLoader.LoadFromFile(ScenarioPath("risk.json"));
        var p = scenario.Parameters;

        var preRisk = new EconomySimulation(scenario);
        preRisk.RunToTick(23);
        var playerBefore = preRisk.GetPlayer("risky");
        var inventoryCostBefore = playerBefore.InventoryCostTotal();
        Assert.True(playerBefore.InsuranceActive);

        var hedge = HedgeBpsFor(playerBefore, p, RiskEventType.InventoryMarkdown);
        var formula = MoneyMath.ComputeFormulaLoss(
            inventoryCostBefore,
            p.InventoryRisk.BaseProbabilityBps,
            abilityBps: 0,
            hedge,
            p.MitigationCapBps);
        var expectedInventoryCut = MoneyMath.CapLoss(formula, playerBefore.NetWorth(), p.LossCapBps);

        var postDay1Risk = new EconomySimulation(scenario);
        postDay1Risk.RunToTick(24);
        var inventoryCostAfterDay1 = postDay1Risk.GetPlayer("risky").InventoryCostTotal();
        var measuredDelta = inventoryCostBefore - inventoryCostAfterDay1;
        Assert.Equal(expectedInventoryCut, measuredDelta);

        var sim = new EconomySimulation(scenario);
        var result = sim.Run();
        Assert.All(result.Days, d => Assert.Equal(0, d.ConservationDifference));

        var playerAfter = sim.GetPlayer("risky");
        Assert.True(playerAfter.CumulativeInsurancePayoutReceived <= playerAfter.CumulativeInsurancePremiumPaid);

        var a = new EconomySimulation(scenario).Run();
        var b = new EconomySimulation(scenario).Run();
        Assert.Equal(a.FinalConservationDifference, b.FinalConservationDifference);
        for (var i = 0; i < a.Days.Count; i++)
            Assert.Equal(a.Days[i].CirculatingCash, b.Days[i].CirculatingCash);
    }

    [Fact]
    public void Distress_AccountSurvives_Conservation()
    {
        var scenario = ScenarioLoader.LoadFromFile(ScenarioPath("distress.json"));
        Assert.True(scenario.Parameters.RentPerDay > scenario.Players[0].InitialCash);

        var day1 = new EconomySimulation(scenario);
        _ = day1.RunToTick(24);
        Assert.True(day1.GetPlayer("strained").InDistress);

        var sim = new EconomySimulation(scenario);
        var result = sim.Run();
        Assert.All(result.Days, d => Assert.Equal(0, d.ConservationDifference));

        var strained = sim.GetPlayer("strained");
        Assert.True(strained.Cash >= 0);
        Assert.Equal(0, strained.VoluntaryInvestmentExposure);
        Assert.True(result.Days.Sum(d => d.PlayerNpcQuantity) > 0);
        Assert.True(result.Days.Sum(d => d.Rejects.DistressBlocked) > 0);
    }

    [Fact]
    public void GateScenarios_SharePhase0ParametersExceptDrift()
    {
        var names = new[] { "baseline.json", "cold-start.json", "hoard.json", "risk.json", "distress.json" };
        var loaded = names.Select(n => ScenarioLoader.LoadFromFile(ScenarioPath(n))).ToList();
        var reference = loaded[0].Parameters;

        foreach (var scenario in loaded.Skip(1))
            AssertBalanceParametersEqual(reference, scenario.Parameters);

        Assert.NotEqual(
            loaded[0].Parameters.NpcDriftDirections,
            loaded[1].Parameters.NpcDriftDirections);
    }

    [Fact]
    public void ScheduleDays_ExpandsToListedDaysOnly()
    {
        var json = """
        {
          "seed": 42,
          "categories": ["grain", "cloth", "iron"],
          "parameters": {
            "loanBookEndowment": 0,
            "tradeTaxBps": 1,
            "rentPerDay": 0,
            "loanInterestBpsPerDay": 0,
            "loanPrincipalCap": 0,
            "insurancePremium": 0,
            "npcSpreadBps": 200,
            "npcDriftBpsPerDay": 0,
            "bandLowBps": 8000,
            "bandHighBps": 12000,
            "categoryPositionCap": 1000,
            "mitigationCapBps": 3000,
            "reserveThreshold": 0,
            "reserve_hedge_bps": 0,
            "diversifyMinCategories": 2,
            "diversify_hedge_bps": 0,
            "lossCapBps": 5000,
            "newbieDays": 0,
            "newbieProbabilityFactorBps": 10000,
            "orderMargin": 0,
            "npcBasePrice": { "grain": 10000, "cloth": 10000, "iron": 10000 },
            "insuranceHedgeBps": {},
            "npcDriftDirections": [1,1,1,1,1,1,1],
            "skillTrainCost": {},
            "inventoryRisk": { "baseProbabilityBps": 0 },
            "orderDefaultRisk": { "baseProbabilityBps": 0 },
            "investmentRisk": { "baseProbabilityBps": 0 }
          },
          "players": [
            { "id": "p", "initialCash": 500000, "initialInventory": {}, "initialInventoryCostPerUnit": 0 }
          ],
          "schedule": [
            { "type": "buyFromNpc", "tickOfDay": 3, "days": [2, 4, 6], "playerId": "p", "category": "grain", "quantity": 1 }
          ]
        }
        """;
        var scenario = ScenarioLoader.LoadFromJson(json);
        Assert.Equal(3, scenario.Schedule.Count);
        Assert.Equal([27, 75, 123], scenario.Schedule.Select(a => a.Tick).OrderBy(t => t).ToArray());

        var sim = new EconomySimulation(scenario);
        sim.Run();
        Assert.Equal(3, sim.Ledger.CumulativeBurnByFlow.GetValueOrDefault(SinkFlow.BuyFromNpc) / MoneyMath.NpcAsk(10_000, 200));
    }

    private static void AssertBalanceParametersEqual(EconomyParameters expected, EconomyParameters actual)
    {
        Assert.Equal(expected.LoanBookEndowment, actual.LoanBookEndowment);
        Assert.Equal(expected.TradeTaxBps, actual.TradeTaxBps);
        Assert.Equal(expected.RentPerDay, actual.RentPerDay);
        Assert.Equal(expected.LoanInterestBpsPerDay, actual.LoanInterestBpsPerDay);
        Assert.Equal(expected.LoanPrincipalCap, actual.LoanPrincipalCap);
        Assert.Equal(expected.InsurancePremium, actual.InsurancePremium);
        Assert.Equal(expected.NpcSpreadBps, actual.NpcSpreadBps);
        Assert.Equal(expected.NpcDriftBpsPerDay, actual.NpcDriftBpsPerDay);
        Assert.Equal(expected.BandLowBps, actual.BandLowBps);
        Assert.Equal(expected.BandHighBps, actual.BandHighBps);
        Assert.Equal(expected.CategoryPositionCap, actual.CategoryPositionCap);
        Assert.Equal(expected.MitigationCapBps, actual.MitigationCapBps);
        Assert.Equal(expected.ReserveThreshold, actual.ReserveThreshold);
        Assert.Equal(expected.ReserveHedgeBps, actual.ReserveHedgeBps);
        Assert.Equal(expected.DiversifyMinCategories, actual.DiversifyMinCategories);
        Assert.Equal(expected.DiversifyHedgeBps, actual.DiversifyHedgeBps);
        Assert.Equal(expected.LossCapBps, actual.LossCapBps);
        Assert.Equal(expected.NewbieDays, actual.NewbieDays);
        Assert.Equal(expected.NewbieProbabilityFactorBps, actual.NewbieProbabilityFactorBps);
        Assert.Equal(expected.OrderMargin, actual.OrderMargin);
        Assert.Equal(expected.NpcContractMarginBps, actual.NpcContractMarginBps);
        Assert.Equal(expected.NpcBasePrice, actual.NpcBasePrice);
        Assert.Equal(expected.InsuranceHedgeBps, actual.InsuranceHedgeBps);
        Assert.Equal(expected.InventoryRisk.BaseProbabilityBps, actual.InventoryRisk.BaseProbabilityBps);
        Assert.Equal(expected.OrderDefaultRisk.BaseProbabilityBps, actual.OrderDefaultRisk.BaseProbabilityBps);
        Assert.Equal(expected.InvestmentRisk.BaseProbabilityBps, actual.InvestmentRisk.BaseProbabilityBps);
        Assert.Equal(expected.SkillTrainCost, actual.SkillTrainCost);
        Assert.Equal(expected.InsightRevealBps, actual.InsightRevealBps);
        Assert.Equal(expected.QuoteExtraBandBps, actual.QuoteExtraBandBps);
        Assert.Equal(expected.ProcessLossBps, actual.ProcessLossBps);
        Assert.Equal(expected.LoanRateReductionBps, actual.LoanRateReductionBps);
        Assert.Equal(expected.FinanceMitigationBps, actual.FinanceMitigationBps);
        Assert.Equal(expected.ManagementMitigationBps, actual.ManagementMitigationBps);
        Assert.NotNull(expected.ProcessingRecipe);
        Assert.NotNull(actual.ProcessingRecipe);
        Assert.Equal(expected.ProcessingRecipe!.InputCategory, actual.ProcessingRecipe!.InputCategory);
        Assert.Equal(expected.ProcessingRecipe.InputQuantity, actual.ProcessingRecipe.InputQuantity);
        Assert.Equal(expected.ProcessingRecipe.OutputCategory, actual.ProcessingRecipe.OutputCategory);
        Assert.Equal(expected.ProcessingRecipe.OutputPerInput, actual.ProcessingRecipe.OutputPerInput);
    }

    private static int HedgeBpsFor(PlayerAccount player, EconomyParameters p, RiskEventType type)
    {
        var hedge = 0;
        if (player.InsuranceActive)
        {
            var key = char.ToLowerInvariant(type.ToString()[0]) + type.ToString()[1..];
            if (p.InsuranceHedgeBps.TryGetValue(key, out var insBps))
                hedge += insBps;
        }

        if (player.Cash > p.ReserveThreshold)
            hedge += p.ReserveHedgeBps;
        if (player.DistinctInventoryCategories() >= p.DiversifyMinCategories)
            hedge += p.DiversifyHedgeBps;

        return MoneyMath.ClampMitigation(hedge, p.MitigationCapBps);
    }
}