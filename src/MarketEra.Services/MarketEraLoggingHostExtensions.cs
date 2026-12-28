using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Serilog;

namespace MarketEra.Api.Services;

public static class MarketEraLoggingHostExtensions
{
    public static WebApplicationBuilder UseMarketEraSerilog(
        this WebApplicationBuilder builder,
        Func<IConfiguration, string, IEnumerable<string>>? additionalSecrets = null)
    {
        RebaseRelativeFileLogPath(builder.Configuration, builder.Environment.ContentRootPath);
        builder.Host.UseSerilog((context, _, loggerConfiguration) =>
        {
            BackendLoggingSecrets.Capture(
                context.Configuration,
                context.HostingEnvironment.ContentRootPath,
                additionalSecrets);
            loggerConfiguration.ReadFrom.Configuration(context.Configuration);
        }, writeToProviders: false, preserveStaticLogger: true);
        return builder;
    }

    internal static void RebaseRelativeFileLogPath(ConfigurationManager configuration, string contentRoot)
    {
        const string pathKey = "Serilog:WriteTo:1:Args:path";
        var path = configuration[pathKey];
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path))
            return;

        configuration[pathKey] = Path.GetFullPath(Path.Combine(contentRoot, path));
    }
}