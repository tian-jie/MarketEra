namespace MarketEra.Economy.Scenario;

public sealed class EconomyParameters
{
    public required long LoanBookEndowment { get; init; }
    public required int TradeTaxBps { get; init; }
    public required long RentPerDay { get; init; }
    public required int LoanInterestBpsPerDay { get; init; }
    public required long LoanPrincipalCap { get; init; }
    public required long InsurancePremium { get; init; }
    public required int NpcSpreadBps { get; init; }
    public required int NpcDriftBpsPerDay { get; init; }
    public required int BandLowBps { get; init; }
    public required int BandHighBps { get; init; }
    public required int CategoryPositionCap { get; init; }
    public required int MitigationCapBps { get; init; }
    public required long ReserveThreshold { get; init; }
    public required int ReserveHedgeBps { get; init; }
    public required int DiversifyMinCategories { get; init; }
    public required int DiversifyHedgeBps { get; init; }
    public required int LossCapBps { get; init; }
    public required int NewbieDays { get; init; }
    public required int NewbieProbabilityFactorBps { get; init; }
    public required long OrderMargin { get; init; }
    public int NpcContractMarginBps { get; init; }
    public required IReadOnlyDictionary<string, long> NpcBasePrice { get; init; }
    public required IReadOnlyDictionary<string, int> InsuranceHedgeBps { get; init; }
    public required int[] NpcDriftDirections { get; init; }

    public IReadOnlyDictionary<int, long> SkillTrainCost { get; init; } = new Dictionary<int, long>();
    public IReadOnlyDictionary<int, int> InsightRevealBps { get; init; } = new Dictionary<int, int>();
    public IReadOnlyDictionary<int, int> QuoteExtraBandBps { get; init; } = new Dictionary<int, int>();
    public IReadOnlyDictionary<int, int> ProcessLossBps { get; init; } = new Dictionary<int, int>();
    public IReadOnlyDictionary<int, int> LoanRateReductionBps { get; init; } = new Dictionary<int, int>();
    public IReadOnlyDictionary<int, int> FinanceMitigationBps { get; init; } = new Dictionary<int, int>();
    public IReadOnlyDictionary<int, int> ManagementMitigationBps { get; init; } = new Dictionary<int, int>();

    public InventoryRiskModel InventoryRisk { get; init; } = InventoryRiskModel.Zero;
    public InventoryRiskModel OrderDefaultRisk { get; init; } = InventoryRiskModel.Zero;
    public InventoryRiskModel InvestmentRisk { get; init; } = InventoryRiskModel.Zero;

    public ProcessingRecipe? ProcessingRecipe { get; init; }

    public void Validate(IReadOnlyList<string> categories)
    {
        if (TradeTaxBps <= 0)
            throw new ScenarioValidationException("trade_tax_bps must be > 0");
        if (RentPerDay < 0)
            throw new ScenarioValidationException("rent_per_day must be >= 0");
        if (LoanInterestBpsPerDay < 0)
            throw new ScenarioValidationException("loan_interest_bps_per_day must be >= 0");
        if (LoanPrincipalCap < 0)
            throw new ScenarioValidationException("loan_principal_cap must be >= 0");
        if (InsurancePremium < 0)
            throw new ScenarioValidationException("insurance_premium must be >= 0");
        if (NpcSpreadBps <= 0)
            throw new ScenarioValidationException("npc_spread_bps must be > 0");
        if (NpcDriftBpsPerDay < 0)
            throw new ScenarioValidationException("npc_drift_bps_per_day must be >= 0");
        if (BandLowBps >= Constants.BpsScale || BandHighBps <= Constants.BpsScale)
            throw new ScenarioValidationException("band_low_bps < 10_000 < band_high_bps required");
        if (CategoryPositionCap <= 0)
            throw new ScenarioValidationException("category_position_cap must be > 0");
        if (MitigationCapBps >= Constants.BpsScale)
            throw new ScenarioValidationException("mitigation_cap_bps must be < 10_000");
        if (ReserveHedgeBps < 0)
            throw new ScenarioValidationException("reserve_hedge_bps must be >= 0");
        if (DiversifyMinCategories < 2)
            throw new ScenarioValidationException("diversify_min_categories must be >= 2");
        if (DiversifyHedgeBps < 0)
            throw new ScenarioValidationException("diversify_hedge_bps must be >= 0");
        if (LossCapBps <= 0 || LossCapBps >= Constants.BpsScale)
            throw new ScenarioValidationException("loss_cap_bps must be > 0 and < 10_000");
        if (NewbieDays < 0)
            throw new ScenarioValidationException("newbie_days must be >= 0");
        if (NewbieProbabilityFactorBps > Constants.BpsScale)
            throw new ScenarioValidationException("newbie_probability_factor_bps must be <= 10_000");
        if (NpcContractMarginBps < 0)
            throw new ScenarioValidationException("npc_contract_margin_bps must be >= 0");
        if (NpcContractMarginBps is > 0 and >= Constants.BpsScale)
            throw new ScenarioValidationException("npc_contract_margin_bps must be < 10_000");
        if (categories.Count < Constants.MinPhase0Categories)
            throw new ScenarioValidationException($"at least {Constants.MinPhase0Categories} categories required");

        foreach (var cat in categories)
        {
            if (!NpcBasePrice.TryGetValue(cat, out var basePrice) || basePrice <= 0)
                throw new ScenarioValidationException($"npc_base_price[{cat}] must be > 0");
            var bid = MoneyMath.NpcBid(basePrice, NpcSpreadBps);
            var ask = MoneyMath.NpcAsk(basePrice, NpcSpreadBps);
            if (bid >= ask)
                throw new ScenarioValidationException($"NPC bid must be < ask for category {cat}");
        }

        if (NpcDriftDirections.Length != Constants.Phase0Days)
            throw new ScenarioValidationException($"npc_drift_directions must have {Constants.Phase0Days} entries");
    }

    public long SkillTrainCostForLevel(int destinationLevel)
    {
        if (!SkillTrainCost.TryGetValue(destinationLevel, out var cost))
            throw new ScenarioValidationException($"skill_train_cost missing for level {destinationLevel}");
        return cost;
    }

    public int LookupLevel(IReadOnlyDictionary<int, int> table, int level)
    {
        if (table.Count == 0)
            return 0;
        var best = 0;
        var bestLevel = -1;
        foreach (var (lvl, bps) in table)
        {
            if (lvl <= level && lvl > bestLevel)
            {
                bestLevel = lvl;
                best = bps;
            }
        }
        return best;
    }
}

public sealed class ProcessingRecipe
{
    public required string InputCategory { get; init; }
    public required int InputQuantity { get; init; }
    public required string OutputCategory { get; init; }
    public required int OutputPerInput { get; init; }
}

public readonly struct InventoryRiskModel
{
    public int BaseProbabilityBps { get; init; }

    public static InventoryRiskModel Zero => new() { BaseProbabilityBps = 0 };

    public int ProbabilityForExposure(long exposureFen)
    {
        if (exposureFen <= 0)
            return 0;
        return BaseProbabilityBps;
    }
}

public sealed class ScenarioValidationException : Exception
{
    public ScenarioValidationException(string message) : base(message) { }
}