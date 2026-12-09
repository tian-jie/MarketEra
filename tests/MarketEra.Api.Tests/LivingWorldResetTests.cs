using MarketEra.Api.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MarketEra.Api.Tests;

public sealed class LivingWorldResetTests
{
    [Theory]
    [InlineData(null, "DELETE-MARKETERA-DATA")]
    [InlineData("false", "DELETE-MARKETERA-DATA")]
    [InlineData("true", null)]
    [InlineData("true", "delete-marketera-data")]
    [InlineData("true", "DELETE-MARKETERA-DATA ")]
    public async Task RefusesResetUnlessBothGuardsPass(string? enabled, string? confirmation)
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Living:Enabled"] = enabled,
            ["Living:ResetConfirmation"] = confirmation,
        }).Build();

        await Assert.ThrowsAsync<InvalidOperationException>(() => LivingWorldReset.RunAsync(services, configuration));
    }
}
