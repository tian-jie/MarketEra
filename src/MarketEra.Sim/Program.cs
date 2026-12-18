using MarketEra.Economy.Scenario;
using MarketEra.Economy.Simulation;
using MarketEra.Sim;

if (args is ["--city-rations"])
{
    CityRationReport.Write(Console.Out);
    return 0;
}

if (args.Length < 1)
{
    Console.Error.WriteLine("Usage: dotnet run --project src/MarketEra.Sim -- <scenario.json> | --city-rations");
    return 1;
}

var scenario = ScenarioLoader.LoadFromFile(args[0]);
var result = new EconomySimulation(scenario).Run();

Console.WriteLine($"Seed: {result.Seed}");
if (!string.IsNullOrEmpty(scenario.Comment))
    Console.WriteLine($"Scenario: {scenario.Comment}");

foreach (var day in result.Days)
{
    Console.WriteLine($"--- Day {day.Day} ---");
    Console.WriteLine("Mint (fen): " + string.Join(", ", day.MintByFlow.Select(kv => $"{kv.Key}={kv.Value}")));
    Console.WriteLine("Burn (fen): " + string.Join(", ", day.SinkByFlow.Select(kv => $"{kv.Key}={kv.Value}")));
    Console.WriteLine($"Player cash total: {day.PlayerCashTotal}");
    Console.WriteLine($"Circulating cash: {day.CirculatingCash}");
    Console.WriteLine($"Conservation difference: {day.ConservationDifference}");
    foreach (var (cat, idx) in day.PriceIndexBpsByCategory)
        Console.WriteLine($"Price index bps ({cat}): {idx}");
    Console.WriteLine($"Player-player qty: {day.PlayerPlayerQuantity}");
    Console.WriteLine($"Player-NPC qty: {day.PlayerNpcQuantity}");
    Console.WriteLine($"Distress rate bps: {day.DistressRateBps}");
    Console.WriteLine($"Rejects: band={day.Rejects.Band}, cap={day.Rejects.PositionCap}, self={day.Rejects.SelfTrade}, cash={day.Rejects.InsufficientCash}, loanBook={day.Rejects.InsufficientLoanBook}");
}

var ratio = result.BurnExcludingDay1 == 0 ? 0m : (decimal)result.MintExcludingDay1 / result.BurnExcludingDay1;
Console.WriteLine($"Faucet/sink ratio (excluding day 1): {ratio:F4}");
Console.WriteLine($"Ratio within 1.1–1.3: {result.RatioWithinBand}");
Console.WriteLine($"Final conservation difference: {result.FinalConservationDifference}");
return 0;