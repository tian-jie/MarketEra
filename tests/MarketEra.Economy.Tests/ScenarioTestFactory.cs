using MarketEra.Economy.Scenario;

namespace MarketEra.Economy.Tests;

internal static class ScenarioTestFactory
{
    public static ScenarioDefinition MinimalThreePlayer(long seed = 1)
    {
        var json = $$"""
        {
          "seed": {{seed}},
          "categories": ["grain", "cloth", "iron"],
          "parameters": {
            "loanBookEndowment": 100000,
            "tradeTaxBps": 100,
            "rentPerDay": 100,
            "loanInterestBpsPerDay": 100,
            "loanPrincipalCap": 50000,
            "insurancePremium": 500,
            "npcSpreadBps": 100,
            "npcDriftBpsPerDay": 10,
            "bandLowBps": 9000,
            "bandHighBps": 11000,
            "categoryPositionCap": 1000,
            "mitigationCapBps": 2000,
            "reserveThreshold": 10000,
            "reserve_hedge_bps": 500,
            "diversifyMinCategories": 2,
            "diversify_hedge_bps": 500,
            "lossCapBps": 3000,
            "newbieDays": 0,
            "newbieProbabilityFactorBps": 10000,
            "orderMargin": 1000,
            "npcBasePrice": { "grain": 10000, "cloth": 10000, "iron": 10000 },
            "insuranceHedgeBps": { "inventoryMarkdown": 500 },
            "npcDriftDirections": [1, -1, 1, -1, 1, -1, 1],
            "skillTrainCost": { "1": 500 },
            "inventoryRisk": { "baseProbabilityBps": 0 },
            "orderDefaultRisk": { "baseProbabilityBps": 0 },
            "investmentRisk": { "baseProbabilityBps": 0 }
          },
          "players": [
            { "id": "p1", "initialCash": 50000, "initialInventory": { "grain": 50 }, "initialInventoryCostPerUnit": 9500 },
            { "id": "p2", "initialCash": 50000, "initialInventory": { "grain": 0 }, "initialInventoryCostPerUnit": 0 },
            { "id": "p3", "initialCash": 1000, "initialInventory": {}, "initialInventoryCostPerUnit": 0 }
          ],
          "schedule": []
        }
        """;
        return ScenarioLoader.LoadFromJson(json);
    }
}