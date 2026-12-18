using MarketEra.Api.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MarketEra.Api.Tests;

public sealed class LivingWorldResetTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("delete-marketera-data")]
    [InlineData("DELETE-MARKETERA-DATA ")]
    public async Task RefusesResetWithoutExactConfirmation(string? confirmation)
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Living:ResetConfirmation"] = confirmation,
        }).Build();

        await Assert.ThrowsAsync<InvalidOperationException>(() => LivingWorldReset.RunAsync(services, configuration));
    }
}
