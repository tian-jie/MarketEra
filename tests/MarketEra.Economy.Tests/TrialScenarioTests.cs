using MarketEra.Economy.Scenario;
using MarketEra.Economy.Simulation;

namespace MarketEra.Economy.Tests;

public class TrialScenarioTests
{
    [Fact]
    public void Trial001_MaintainsConservation()
    {
        var path = Path.GetFullPath(Path.Combine("..", "..", "..", "..", "..", "scenarios", "trial-001.json"));
        var scenario = ScenarioLoader.LoadFromFile(path);
        var result = new EconomySimulation(scenario).Run();
        Assert.All(result.Days, d => Assert.Equal(0, d.ConservationDifference));
        Assert.Equal(0, result.FinalConservationDifference);
    }
}