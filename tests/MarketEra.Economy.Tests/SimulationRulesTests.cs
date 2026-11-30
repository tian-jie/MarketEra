using MarketEra.Economy.Scenario;
using MarketEra.Economy.Simulation;

namespace MarketEra.Economy.Tests;

public class SimulationRulesTests
{
    [Fact]
    public void PlayerTrade_ConservesCirculatingCash_ExceptTax()
    {
        var json = """
        {
          "seed": 9,
          "categories": ["grain", "cloth", "iron"],
          "parameters": {
            "loanBookEndowment": 0,
            "tradeTaxBps": 500,
            "rentPerDay": 0,
            "loanInterestBpsPerDay": 0,
            "loanPrincipalCap": 0,
            "insurancePremium": 0,
            "npcSpreadBps": 100,
            "npcDriftBpsPerDay": 0,
            "bandLowBps": 8000,
            "bandHighBps": 12000,
            "categoryPositionCap": 100,
            "mitigationCapBps": 1000,
            "reserveThreshold": 0,
            "diversifyMinCategories": 2,
            "reserve_hedge_bps": 0,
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
            { "id": "s", "initialCash": 0, "initialInventory": { "grain": 10 }, "initialInventoryCostPerUnit": 1000 },
            { "id": "b", "initialCash": 100000, "initialInventory": {}, "initialInventoryCostPerUnit": 0 }
          ],
          "schedule": [
            { "type": "placeOrder", "tick": 1, "playerId": "s", "side": "sell", "category": "grain", "limitPriceFen": 10000, "quantity": 10 },
            { "type": "placeOrder", "tick": 1, "playerId": "b", "side": "buy", "category": "grain", "limitPriceFen": 10000, "quantity": 10 }
          ]
        }
        """;
        var scenario = ScenarioLoader.LoadFromJson(json);
        var opening = scenario.Players.Sum(p => p.InitialCash) + scenario.Parameters.LoanBookEndowment;
        var sim = new EconomySimulation(scenario);
        _ = sim.Run();
        var tax = sim.Ledger.CumulativeBurnByFlow.GetValueOrDefault(SinkFlow.TradeTax);
        Assert.Equal(0, sim.Ledger.CumulativeMint);
        Assert.Equal(5_000, tax);
        Assert.Equal(opening - tax, sim.CirculatingCash());
        Assert.Equal(0, sim.Ledger.CumulativeMint);
    }

    [Fact]
    public void SelfTrade_IsRejected()
    {
        var json = """
        {
          "seed": 1,
          "categories": ["grain", "cloth", "iron"],
          "parameters": {
            "loanBookEndowment": 0,
            "tradeTaxBps": 100,
            "rentPerDay": 0,
            "loanInterestBpsPerDay": 0,
            "loanPrincipalCap": 0,
            "insurancePremium": 0,
            "npcSpreadBps": 100,
            "npcDriftBpsPerDay": 0,
            "bandLowBps": 8000,
            "bandHighBps": 12000,
            "categoryPositionCap": 100,
            "mitigationCapBps": 1000,
            "reserveThreshold": 0,
            "diversifyMinCategories": 2,
            "reserve_hedge_bps": 0,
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
            { "id": "x", "initialCash": 100000, "initialInventory": { "grain": 5 }, "initialInventoryCostPerUnit": 1000 }
          ],
          "schedule": [
            { "type": "placeOrder", "tick": 1, "playerId": "x", "side": "sell", "category": "grain", "limitPriceFen": 10000, "quantity": 5 },
            { "type": "placeOrder", "tick": 1, "playerId": "x", "side": "buy", "category": "grain", "limitPriceFen": 10000, "quantity": 5 }
          ]
        }
        """;
        var result = new EconomySimulation(ScenarioLoader.LoadFromJson(json)).Run();
        Assert.True(result.Days.Sum(d => d.Rejects.SelfTrade) > 0);
        Assert.Equal(0, result.Days.Sum(d => d.PlayerPlayerQuantity));
    }

    [Fact]
    public void OrderOutsideBand_Rejected()
    {
        var json = """
        {
          "seed": 1,
          "categories": ["grain", "cloth", "iron"],
          "parameters": {
            "loanBookEndowment": 0,
            "tradeTaxBps": 100,
            "rentPerDay": 0,
            "loanInterestBpsPerDay": 0,
            "loanPrincipalCap": 0,
            "insurancePremium": 0,
            "npcSpreadBps": 100,
            "npcDriftBpsPerDay": 0,
            "bandLowBps": 9500,
            "bandHighBps": 10500,
            "categoryPositionCap": 100,
            "mitigationCapBps": 1000,
            "reserveThreshold": 0,
            "diversifyMinCategories": 2,
            "reserve_hedge_bps": 0,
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
            { "id": "x", "initialCash": 100000, "initialInventory": {}, "initialInventoryCostPerUnit": 0 }
          ],
          "schedule": [
            { "type": "placeOrder", "tick": 1, "playerId": "x", "side": "buy", "category": "grain", "limitPriceFen": 5000, "quantity": 1 }
          ]
        }
        """;
        var result = new EconomySimulation(ScenarioLoader.LoadFromJson(json)).Run();
        Assert.True(result.Days.Sum(d => d.Rejects.Band) > 0);
    }

    [Fact]
    public void PositionCap_PartialFill()
    {
        var json = """
        {
          "seed": 1,
          "categories": ["grain", "cloth", "iron"],
          "parameters": {
            "loanBookEndowment": 0,
            "tradeTaxBps": 1,
            "rentPerDay": 0,
            "loanInterestBpsPerDay": 0,
            "loanPrincipalCap": 0,
            "insurancePremium": 0,
            "npcSpreadBps": 100,
            "npcDriftBpsPerDay": 0,
            "bandLowBps": 8000,
            "bandHighBps": 12000,
            "categoryPositionCap": 3,
            "mitigationCapBps": 1000,
            "reserveThreshold": 0,
            "diversifyMinCategories": 2,
            "reserve_hedge_bps": 0,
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
            { "id": "s", "initialCash": 0, "initialInventory": { "grain": 10 }, "initialInventoryCostPerUnit": 1000 },
            { "id": "b", "initialCash": 100000, "initialInventory": { "grain": 1 }, "initialInventoryCostPerUnit": 1000 }
          ],
          "schedule": [
            { "type": "placeOrder", "tick": 1, "playerId": "s", "side": "sell", "category": "grain", "limitPriceFen": 10000, "quantity": 10 },
            { "type": "placeOrder", "tick": 1, "playerId": "b", "side": "buy", "category": "grain", "limitPriceFen": 10000, "quantity": 10 }
          ]
        }
        """;
        var result = new EconomySimulation(ScenarioLoader.LoadFromJson(json)).Run();
        Assert.Equal(2, result.Days.Sum(d => d.PlayerPlayerQuantity));
    }

    [Fact]
    public void DailyDrift_IgnoresPlayerTrades()
    {
        var json = """
        {
          "seed": 1,
          "categories": ["grain", "cloth", "iron"],
          "parameters": {
            "loanBookEndowment": 0,
            "tradeTaxBps": 1,
            "rentPerDay": 0,
            "loanInterestBpsPerDay": 0,
            "loanPrincipalCap": 0,
            "insurancePremium": 0,
            "npcSpreadBps": 100,
            "npcDriftBpsPerDay": 10,
            "bandLowBps": 8000,
            "bandHighBps": 12000,
            "categoryPositionCap": 1000,
            "mitigationCapBps": 1000,
            "reserveThreshold": 0,
            "diversifyMinCategories": 2,
            "reserve_hedge_bps": 0,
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
            { "id": "s", "initialCash": 0, "initialInventory": { "grain": 5 }, "initialInventoryCostPerUnit": 5000 },
            { "id": "b", "initialCash": 100000, "initialInventory": {}, "initialInventoryCostPerUnit": 0 }
          ],
          "schedule": [
            { "type": "placeOrder", "tick": 1, "playerId": "s", "side": "sell", "category": "grain", "limitPriceFen": 20000, "quantity": 5 },
            { "type": "placeOrder", "tick": 1, "playerId": "b", "side": "buy", "category": "grain", "limitPriceFen": 20000, "quantity": 5 }
          ]
        }
        """;
        var sim = new EconomySimulation(ScenarioLoader.LoadFromJson(json));
        _ = sim.RunToTick(1);
        Assert.Equal(10_000, sim.NpcBasePrice("grain"));
        _ = sim.RunToTick(24);
        Assert.Equal(MoneyMath.DriftBase(10_000, 10, up: true), sim.NpcBasePrice("grain"));
    }

    [Fact]
    public void InsurancePayout_CannotExceedPremiums()
    {
        var json = """
        {
          "seed": 12345,
          "categories": ["grain", "cloth", "iron"],
          "parameters": {
            "loanBookEndowment": 0,
            "tradeTaxBps": 1,
            "rentPerDay": 0,
            "loanInterestBpsPerDay": 0,
            "loanPrincipalCap": 0,
            "insurancePremium": 1000,
            "npcSpreadBps": 100,
            "npcDriftBpsPerDay": 0,
            "bandLowBps": 8000,
            "bandHighBps": 12000,
            "categoryPositionCap": 1000,
            "mitigationCapBps": 1000,
            "reserveThreshold": 0,
            "diversifyMinCategories": 2,
            "reserve_hedge_bps": 0,
            "diversify_hedge_bps": 0,
            "lossCapBps": 9000,
            "newbieDays": 0,
            "newbieProbabilityFactorBps": 10000,
            "orderMargin": 0,
            "npcBasePrice": { "grain": 10000, "cloth": 10000, "iron": 10000 },
            "insuranceHedgeBps": { "inventoryMarkdown": 0 },
            "npcDriftDirections": [1,1,1,1,1,1,1],
            "skillTrainCost": {},
            "inventoryRisk": { "baseProbabilityBps": 10000 },
            "orderDefaultRisk": { "baseProbabilityBps": 0 },
            "investmentRisk": { "baseProbabilityBps": 0 }
          },
          "players": [
            { "id": "p", "initialCash": 50000, "initialInventory": { "grain": 100 }, "initialInventoryCostPerUnit": 50000 }
          ],
          "schedule": [
            { "type": "buyInsurance", "tick": 1, "playerId": "p", "riskType": "inventoryMarkdown" }
          ]
        }
        """;
        var sim = new EconomySimulation(ScenarioLoader.LoadFromJson(json));
        var result = sim.Run();
        var player = sim.GetPlayer("p");
        Assert.True(player.CumulativeInsurancePayoutReceived <= player.CumulativeInsurancePremiumPaid);
        Assert.True(sim.Ledger.CumulativeMintByFlow.GetValueOrDefault(FaucetFlow.InsurancePayout) <= 1000);
        Assert.Equal(0, result.FinalConservationDifference);
    }

    [Fact]
    public void Interest_UnpaidCapitalizes_NotBurnedUntilPaid()
    {
        var json = """
        {
          "seed": 1,
          "categories": ["grain", "cloth", "iron"],
          "parameters": {
            "loanBookEndowment": 50000,
            "tradeTaxBps": 1,
            "rentPerDay": 0,
            "loanInterestBpsPerDay": 10000,
            "loanPrincipalCap": 100000,
            "insurancePremium": 0,
            "npcSpreadBps": 100,
            "npcDriftBpsPerDay": 0,
            "bandLowBps": 8000,
            "bandHighBps": 12000,
            "categoryPositionCap": 1000,
            "mitigationCapBps": 1000,
            "reserveThreshold": 0,
            "diversifyMinCategories": 2,
            "reserve_hedge_bps": 0,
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
            { "id": "p", "initialCash": 0, "initialInventory": { "grain": 5 }, "initialInventoryCostPerUnit": 1 }
          ],
          "schedule": [
            { "type": "drawLoan", "tick": 1, "playerId": "p", "amount": 10000 },
            { "type": "invest", "tick": 2, "playerId": "p", "principalFen": 10000 },
            { "type": "sellToNpc", "tick": 28, "playerId": "p", "category": "grain", "quantity": 2 },
            { "type": "repayLoan", "tick": 30, "playerId": "p", "principalAmount": 0, "interestAmount": 5000 }
          ]
        }
        """;
        var sim = new EconomySimulation(ScenarioLoader.LoadFromJson(json));
        _ = sim.RunToTick(24);
        var player = sim.GetPlayer("p");
        Assert.Equal(10_000, player.UnpaidInterest);
        Assert.Equal(0, sim.Ledger.CumulativeBurnByFlow.GetValueOrDefault(SinkFlow.LoanInterest));
        _ = sim.RunToTick(30);
        Assert.Equal(5_000, sim.Ledger.CumulativeBurnByFlow.GetValueOrDefault(SinkFlow.LoanInterest));
    }

    [Fact]
    public void LoanDraw_TransfersFromBook_IncreasesPrincipal_RefusedWhenShort()
    {
        var json = """
        {
          "seed": 1,
          "categories": ["grain", "cloth", "iron"],
          "parameters": {
            "loanBookEndowment": 5000,
            "tradeTaxBps": 100,
            "rentPerDay": 0,
            "loanInterestBpsPerDay": 0,
            "loanPrincipalCap": 100000,
            "insurancePremium": 0,
            "npcSpreadBps": 100,
            "npcDriftBpsPerDay": 0,
            "bandLowBps": 8000,
            "bandHighBps": 12000,
            "categoryPositionCap": 1000,
            "mitigationCapBps": 1000,
            "reserveThreshold": 0,
            "diversifyMinCategories": 2,
            "reserve_hedge_bps": 0,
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
            { "id": "p", "initialCash": 0, "initialInventory": {}, "initialInventoryCostPerUnit": 0 }
          ],
          "schedule": [
            { "type": "drawLoan", "tick": 1, "playerId": "p", "amount": 3000 },
            { "type": "drawLoan", "tick": 2, "playerId": "p", "amount": 3000 }
          ]
        }
        """;
        var sim = new EconomySimulation(ScenarioLoader.LoadFromJson(json));
        var result = sim.Run();
        var player = sim.GetPlayer("p");
        Assert.Equal(3000, player.LoanPrincipal);
        Assert.Equal(3000, player.Cash);
        Assert.True(result.Days.Sum(d => d.Rejects.InsufficientLoanBook) > 0);
    }

    [Fact]
    public void Distress_KeepsAccount_BlocksInvestment_AllowsSale()
    {
        var json = """
        {
          "seed": 1,
          "categories": ["grain", "cloth", "iron"],
          "parameters": {
            "loanBookEndowment": 0,
            "tradeTaxBps": 1,
            "rentPerDay": 500,
            "loanInterestBpsPerDay": 0,
            "loanPrincipalCap": 0,
            "insurancePremium": 0,
            "npcSpreadBps": 100,
            "npcDriftBpsPerDay": 0,
            "bandLowBps": 8000,
            "bandHighBps": 12000,
            "categoryPositionCap": 1000,
            "mitigationCapBps": 1000,
            "reserveThreshold": 0,
            "diversifyMinCategories": 2,
            "reserve_hedge_bps": 0,
            "diversify_hedge_bps": 0,
            "lossCapBps": 5000,
            "newbieDays": 0,
            "newbieProbabilityFactorBps": 10000,
            "orderMargin": 1000,
            "npcBasePrice": { "grain": 10000, "cloth": 10000, "iron": 10000 },
            "insuranceHedgeBps": {},
            "npcDriftDirections": [1,1,1,1,1,1,1],
            "skillTrainCost": {},
            "inventoryRisk": { "baseProbabilityBps": 0 },
            "orderDefaultRisk": { "baseProbabilityBps": 0 },
            "investmentRisk": { "baseProbabilityBps": 0 }
          },
          "players": [
            { "id": "p", "initialCash": 0, "initialInventory": { "grain": 5 }, "initialInventoryCostPerUnit": 1000 }
          ],
          "schedule": [
            { "type": "invest", "tick": 1, "playerId": "p", "principalFen": 1 },
            { "type": "sellToNpc", "tick": 26, "playerId": "p", "category": "grain", "quantity": 1 }
          ]
        }
        """;
        var sim = new EconomySimulation(ScenarioLoader.LoadFromJson(json));
        _ = sim.RunToTick(24);
        var player = sim.GetPlayer("p");
        Assert.True(player.InDistress);
        _ = sim.RunToTick(26);
        Assert.True(player.Cash > 0);
    }

    [Fact]
    public void FullRun_TinyScenario_ConservationZeroEachDay()
    {
        var scenario = ScenarioTestFactory.MinimalThreePlayer();
        var result = new EconomySimulation(scenario).Run();
        Assert.All(result.Days, d => Assert.Equal(0, d.ConservationDifference));
    }

    [Fact]
    public void SameSeed_ReplayIsIdentical()
    {
        var scenario = ScenarioTestFactory.MinimalThreePlayer(77);
        var a = new EconomySimulation(scenario).Run();
        var b = new EconomySimulation(scenario).Run();
        Assert.Equal(a.FinalConservationDifference, b.FinalConservationDifference);
        Assert.Equal(a.MintExcludingDay1, b.MintExcludingDay1);
        Assert.Equal(a.BurnExcludingDay1, b.BurnExcludingDay1);
        for (var i = 0; i < a.Days.Count; i++)
            Assert.Equal(a.Days[i].CirculatingCash, b.Days[i].CirculatingCash);
    }

    [Fact]
    public void DuplicateNpcMint_NotOnContractAfterDirectSale()
    {
        var json = """
        {
          "seed": 1,
          "categories": ["grain", "cloth", "iron"],
          "parameters": {
            "loanBookEndowment": 0,
            "tradeTaxBps": 1,
            "rentPerDay": 0,
            "loanInterestBpsPerDay": 0,
            "loanPrincipalCap": 0,
            "insurancePremium": 0,
            "npcSpreadBps": 100,
            "npcDriftBpsPerDay": 0,
            "bandLowBps": 8000,
            "bandHighBps": 12000,
            "categoryPositionCap": 100,
            "mitigationCapBps": 1000,
            "reserveThreshold": 0,
            "diversifyMinCategories": 2,
            "reserve_hedge_bps": 0,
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
            { "id": "p", "initialCash": 0, "initialInventory": { "grain": 10 }, "initialInventoryCostPerUnit": 1000 }
          ],
          "schedule": [
            { "type": "sellToNpc", "tick": 1, "playerId": "p", "category": "grain", "quantity": 10, "lotId": "p-grain-init" },
            { "type": "completeNpcContract", "tick": 2, "playerId": "p", "category": "grain", "quantity": 10, "payoutFen": 100000 }
          ]
        }
        """;
        var sim = new EconomySimulation(ScenarioLoader.LoadFromJson(json));
        _ = sim.RunToTick(2);
        var sellMint = sim.Ledger.CumulativeMintByFlow.GetValueOrDefault(FaucetFlow.SellToNpc);
        var orderMint = sim.Ledger.CumulativeMintByFlow.GetValueOrDefault(FaucetFlow.NpcOrderCompletion);
        Assert.True(sellMint > 0);
        Assert.Equal(0, orderMint);
    }
}