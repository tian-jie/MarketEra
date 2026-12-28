using Microsoft.Extensions.Configuration;

namespace MarketEra.Api.Tests;

internal static class SerilogTestConfiguration
{
    internal static IReadOnlyDictionary<string, string?> NullSinkOverrides { get; } =
        new Dictionary<string, string?>
        {
            ["Serilog:WriteTo:0:Name"] = "Null",
            ["Serilog:WriteTo:1:Name"] = "Null",
            ["Serilog:Using:0"] = "Serilog.Sinks.Console",
            ["Serilog:Using:1"] = "Serilog.Sinks.File",
            ["Serilog:Using:2"] = "MarketEra.Services",
        };

    internal static void AddNullSerilogSinks(this IConfigurationBuilder configuration) =>
        configuration.AddInMemoryCollection(NullSinkOverrides);
}