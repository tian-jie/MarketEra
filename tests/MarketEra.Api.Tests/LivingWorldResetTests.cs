using MarketEra.Api.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MarketEra.Api.Tests;

public sealed class LivingWorldResetTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("false")]
    [InlineData("delete-marketera-data")]
    [InlineData("DELETE-MARKETERA-DATA ")]
    [InlineData("DELETE-MARKETERA-DAT")]
    public async Task RefusesResetWithoutTheExactConfirmation(string? confirmation)
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Living:ResetConfirmation"] = confirmation,
        }).Build();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => LivingWorldReset.RunAsync(services, configuration));
        Assert.Contains("Living:ResetConfirmation", error.Message);
    }
}
