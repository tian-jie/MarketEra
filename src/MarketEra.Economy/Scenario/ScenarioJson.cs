using System.Text.Json;
using System.Text.Json.Serialization;

namespace MarketEra.Economy.Scenario;

internal sealed class ScenarioJson
{
    public string? Comment { get; set; }
    public long Seed { get; set; }
    public string? ParametersRef { get; set; }
    public EconomyParametersJson? Parameters { get; set; }
    public int[]? NpcDriftDirections { get; set; }
    public List<string>? Categories { get; set; }
    public List<PlayerDefinition>? Players { get; set; }
}

internal sealed class EconomyParametersJson
{
    [JsonPropertyName("loanBookEndowment")] public long LoanBookEndowment { get; set; }
    [JsonPropertyName("tradeTaxBps")] public int TradeTaxBps { get; set; }
    [JsonPropertyName("rentPerDay")] public long RentPerDay { get; set; }
    [JsonPropertyName("loanInterestBpsPerDay")] public int LoanInterestBpsPerDay { get; set; }
    [JsonPropertyName("loanPrincipalCap")] public long LoanPrincipalCap { get; set; }
    [JsonPropertyName("insurancePremium")] public long InsurancePremium { get; set; }
    [JsonPropertyName("npcSpreadBps")] public int NpcSpreadBps { get; set; }
    [JsonPropertyName("npcDriftBpsPerDay")] public int NpcDriftBpsPerDay { get; set; }
    [JsonPropertyName("bandLowBps")] public int BandLowBps { get; set; }
    [JsonPropertyName("bandHighBps")] public int BandHighBps { get; set; }
    [JsonPropertyName("categoryPositionCap")] public int CategoryPositionCap { get; set; }
    [JsonPropertyName("mitigationCapBps")] public int MitigationCapBps { get; set; }
    [JsonPropertyName("reserveThreshold")] public long ReserveThreshold { get; set; }
    [JsonPropertyName("reserve_hedge_bps")] public int? ReserveHedgeBps { get; set; }
    [JsonPropertyName("diversifyMinCategories")] public int DiversifyMinCategories { get; set; }
    [JsonPropertyName("diversify_hedge_bps")] public int? DiversifyHedgeBps { get; set; }
    [JsonPropertyName("lossCapBps")] public int LossCapBps { get; set; }
    [JsonPropertyName("newbieDays")] public int NewbieDays { get; set; }
    [JsonPropertyName("newbieProbabilityFactorBps")] public int NewbieProbabilityFactorBps { get; set; }
    [JsonPropertyName("orderMargin")] public long OrderMargin { get; set; }
    [JsonPropertyName("npcContractMarginBps")] public int? NpcContractMarginBps { get; set; }
    [JsonPropertyName("npcBasePrice")] public Dictionary<string, long>? NpcBasePrice { get; set; }
    [JsonPropertyName("insuranceHedgeBps")] public Dictionary<string, int>? InsuranceHedgeBps { get; set; }
    [JsonPropertyName("npcDriftDirections")] public int[]? NpcDriftDirections { get; set; }
    [JsonPropertyName("skillTrainCost")] public Dictionary<string, long>? SkillTrainCost { get; set; }
    [JsonPropertyName("insightRevealBps")] public Dictionary<string, int>? InsightRevealBps { get; set; }
    [JsonPropertyName("quoteExtraBandBps")] public Dictionary<string, int>? QuoteExtraBandBps { get; set; }
    [JsonPropertyName("processLossBps")] public Dictionary<string, int>? ProcessLossBps { get; set; }
    [JsonPropertyName("loanRateReductionBps")] public Dictionary<string, int>? LoanRateReductionBps { get; set; }
    [JsonPropertyName("financeMitigationBps")] public Dictionary<string, int>? FinanceMitigationBps { get; set; }
    [JsonPropertyName("managementMitigationBps")] public Dictionary<string, int>? ManagementMitigationBps { get; set; }
    [JsonPropertyName("inventoryRisk")] public RiskModelJson? InventoryRisk { get; set; }
    [JsonPropertyName("orderDefaultRisk")] public RiskModelJson? OrderDefaultRisk { get; set; }
    [JsonPropertyName("investmentRisk")] public RiskModelJson? InvestmentRisk { get; set; }
    [JsonPropertyName("processingRecipe")] public ProcessingRecipe? ProcessingRecipe { get; set; }
}

internal sealed class RiskModelJson
{
    [JsonPropertyName("baseProbabilityBps")] public int BaseProbabilityBps { get; set; }
}

public static class ScenarioLoader
{
    public static ScenarioDefinition LoadFromJson(string json) =>
        LoadFromJson(json, scenarioBaseDirectory: null);

    public static ScenarioDefinition LoadFromJson(string json, string? scenarioBaseDirectory)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));

        var docOptions = new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };
        using var doc = JsonDocument.Parse(json, docOptions);
        var raw = JsonSerializer.Deserialize<ScenarioJson>(json, options)
            ?? throw new ScenarioValidationException("scenario JSON is empty");
        var schedule = ParseSchedule(doc.RootElement, options);

        EconomyParametersJson? paramSource;
        int[]? driftDirections;

        if (!string.IsNullOrWhiteSpace(raw.ParametersRef))
        {
            if (raw.Parameters != null)
                throw new ScenarioValidationException("parameters and parametersRef are mutually exclusive");
            if (string.IsNullOrEmpty(scenarioBaseDirectory))
                throw new ScenarioValidationException("parametersRef requires loading from a file path");
            var refPath = Path.GetFullPath(Path.Combine(scenarioBaseDirectory, raw.ParametersRef));
            if (!File.Exists(refPath))
                throw new ScenarioValidationException($"parametersRef not found: {raw.ParametersRef}");
            var refJson = File.ReadAllText(refPath);
            using (var refDoc = JsonDocument.Parse(refJson, docOptions))
            {
                if (refDoc.RootElement.TryGetProperty("npcContractMarginBps", out var marginEl)
                    && marginEl.ValueKind == JsonValueKind.Number
                    && marginEl.GetInt32() <= 0)
                    throw new ScenarioValidationException("npc_contract_margin_bps must be > 0 when present");
            }

            paramSource = JsonSerializer.Deserialize<EconomyParametersJson>(refJson, options)
                ?? throw new ScenarioValidationException("parametersRef file is empty");
            driftDirections = raw.NpcDriftDirections
                ?? throw new ScenarioValidationException("npcDriftDirections required when using parametersRef");
        }
        else
        {
            paramSource = raw.Parameters
                ?? throw new ScenarioValidationException("parameters or parametersRef required");
            driftDirections = paramSource.NpcDriftDirections ?? raw.NpcDriftDirections;
        }

        if (driftDirections == null)
            throw new ScenarioValidationException("npcDriftDirections required");

        if (raw.Categories == null || raw.Categories.Count == 0)
            throw new ScenarioValidationException("categories required");
        if (raw.Players == null || raw.Players.Count == 0)
            throw new ScenarioValidationException("players required");

        var parameters = BuildParameters(paramSource, driftDirections);

        var scenario = new ScenarioDefinition
        {
            Comment = raw.Comment,
            Seed = raw.Seed,
            Parameters = parameters,
            Categories = raw.Categories,
            Players = raw.Players,
            Schedule = schedule,
        };
        scenario.Validate();
        return scenario;
    }

    internal static EconomyParameters BuildParametersPublic(EconomyParametersJson p, int[] driftDirections) =>
        BuildParameters(p, driftDirections);

    private static EconomyParameters BuildParameters(EconomyParametersJson p, int[] driftDirections)
    {
        var contractMargin = p.NpcContractMarginBps ?? 0;
        return new EconomyParameters
        {
            LoanBookEndowment = p.LoanBookEndowment,
            TradeTaxBps = p.TradeTaxBps,
            RentPerDay = p.RentPerDay,
            LoanInterestBpsPerDay = p.LoanInterestBpsPerDay,
            LoanPrincipalCap = p.LoanPrincipalCap,
            InsurancePremium = p.InsurancePremium,
            NpcSpreadBps = p.NpcSpreadBps,
            NpcDriftBpsPerDay = p.NpcDriftBpsPerDay,
            BandLowBps = p.BandLowBps,
            BandHighBps = p.BandHighBps,
            CategoryPositionCap = p.CategoryPositionCap,
            MitigationCapBps = p.MitigationCapBps,
            ReserveThreshold = p.ReserveThreshold,
            ReserveHedgeBps = p.ReserveHedgeBps ?? throw new ScenarioValidationException("reserve_hedge_bps required"),
            DiversifyMinCategories = p.DiversifyMinCategories,
            DiversifyHedgeBps = p.DiversifyHedgeBps ?? throw new ScenarioValidationException("diversify_hedge_bps required"),
            LossCapBps = p.LossCapBps,
            NewbieDays = p.NewbieDays,
            NewbieProbabilityFactorBps = p.NewbieProbabilityFactorBps,
            OrderMargin = p.OrderMargin,
            NpcContractMarginBps = contractMargin,
            NpcBasePrice = p.NpcBasePrice ?? throw new ScenarioValidationException("npcBasePrice required"),
            InsuranceHedgeBps = p.InsuranceHedgeBps ?? new Dictionary<string, int>(),
            NpcDriftDirections = driftDirections,
            SkillTrainCost = ParseLevelLongMap(p.SkillTrainCost),
            InsightRevealBps = ParseLevelIntMap(p.InsightRevealBps),
            QuoteExtraBandBps = ParseLevelIntMap(p.QuoteExtraBandBps),
            ProcessLossBps = ParseLevelIntMap(p.ProcessLossBps),
            LoanRateReductionBps = ParseLevelIntMap(p.LoanRateReductionBps),
            FinanceMitigationBps = ParseLevelIntMap(p.FinanceMitigationBps),
            ManagementMitigationBps = ParseLevelIntMap(p.ManagementMitigationBps),
            InventoryRisk = new InventoryRiskModel { BaseProbabilityBps = p.InventoryRisk?.BaseProbabilityBps ?? 0 },
            OrderDefaultRisk = new InventoryRiskModel { BaseProbabilityBps = p.OrderDefaultRisk?.BaseProbabilityBps ?? 0 },
            InvestmentRisk = new InventoryRiskModel { BaseProbabilityBps = p.InvestmentRisk?.BaseProbabilityBps ?? 0 },
            ProcessingRecipe = p.ProcessingRecipe,
        };
    }

    private static List<ScheduledAction> ParseSchedule(JsonElement root, JsonSerializerOptions options)
    {
        if (!root.TryGetProperty("schedule", out var scheduleEl) || scheduleEl.ValueKind != JsonValueKind.Array)
            return [];

        var result = new List<ScheduledAction>();
        foreach (var item in scheduleEl.EnumerateArray())
        {
            if (item.TryGetProperty("days", out var daysEl))
            {
                if (!item.TryGetProperty("tickOfDay", out var todEl))
                    throw new ScenarioValidationException("tickOfDay required when days is specified");
                var tickOfDay = todEl.GetInt32();
                if (tickOfDay is < 1 or > Constants.TicksPerDay)
                    throw new ScenarioValidationException($"tickOfDay must be 1..{Constants.TicksPerDay}");

                foreach (var dayNode in daysEl.EnumerateArray())
                {
                    var day = dayNode.GetInt32();
                    if (day is < 1 or > Constants.Phase0Days)
                        throw new ScenarioValidationException($"day must be 1..{Constants.Phase0Days}");
                    var tick = (day - 1) * Constants.TicksPerDay + tickOfDay;
                    result.Add(DeserializeScheduleAction(item, tick, options));
                }
            }
            else
            {
                if (!item.TryGetProperty("tick", out _))
                    throw new ScenarioValidationException("tick required when days is not specified");
                result.Add(item.Deserialize<ScheduledAction>(options)
                    ?? throw new ScenarioValidationException("invalid schedule action"));
            }
        }

        return result;
    }

    private static ScheduledAction DeserializeScheduleAction(JsonElement template, int tick, JsonSerializerOptions options)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var prop in template.EnumerateObject())
            {
                if (prop.NameEquals("days") || prop.NameEquals("tickOfDay") || prop.NameEquals("tick"))
                    continue;
                prop.WriteTo(writer);
            }

            writer.WriteNumber("tick", tick);
            writer.WriteEndObject();
        }

        stream.Position = 0;
        return JsonSerializer.Deserialize<ScheduledAction>(stream, options)
            ?? throw new ScenarioValidationException("invalid schedule action");
    }

    public static ScenarioDefinition LoadFromFile(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var baseDir = Path.GetDirectoryName(fullPath) ?? ".";
        return LoadFromJson(File.ReadAllText(fullPath), baseDir);
    }

    private static Dictionary<int, long> ParseLevelLongMap(Dictionary<string, long>? map)
    {
        var result = new Dictionary<int, long>();
        if (map == null) return result;
        foreach (var (key, val) in map)
            result[int.Parse(key)] = val;
        return result;
    }

    private static Dictionary<int, int> ParseLevelIntMap(Dictionary<string, int>? map)
    {
        var result = new Dictionary<int, int>();
        if (map == null) return result;
        foreach (var (key, val) in map)
            result[int.Parse(key)] = val;
        return result;
    }
}