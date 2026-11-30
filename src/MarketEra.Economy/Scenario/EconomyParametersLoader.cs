using System.Text.Json;
using System.Text.Json.Serialization;

namespace MarketEra.Economy.Scenario;

public static class EconomyParametersLoader
{
    public static EconomyParameters LoadFromFile(string path, int[] driftDirections)
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        var json = File.ReadAllText(path);
        var docOptions = new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };
        using (var doc = JsonDocument.Parse(json, docOptions))
        {
            if (doc.RootElement.TryGetProperty("npcContractMarginBps", out var marginEl)
                && marginEl.ValueKind == JsonValueKind.Number
                && marginEl.GetInt32() <= 0)
                throw new ScenarioValidationException("npc_contract_margin_bps must be > 0 when present");
        }

        var paramSource = JsonSerializer.Deserialize<EconomyParametersJson>(json, options)
            ?? throw new ScenarioValidationException("parameters file is empty");

        if (driftDirections == null || driftDirections.Length == 0)
            throw new ScenarioValidationException("npcDriftDirections required");

        return ScenarioLoader.BuildParametersPublic(paramSource, driftDirections);
    }
}