using System.Net;
using MarketEra.Api.Admin;
using MarketEra.Api.Services;
using Microsoft.AspNetCore.HttpOverrides;

namespace MarketEra.Admin.Api;

public sealed class AdminProgram
{
    public static void Main(string[] args)
    {
        const string promptArgument = "--prompt-admin-password";
        var promptPassword = args.Contains(promptArgument, StringComparer.Ordinal);
        var builder = WebApplication.CreateBuilder(args.Where(arg => arg != promptArgument).ToArray());
        if (promptPassword)
            builder.Configuration["Admin:PasswordHash"] = AdminPasswordCommand.ReadHash(builder.Configuration);
        else
            AdminPasswordCommand.ApplyConfiguredPassword(builder.Configuration);
        if (args.Contains("--hash-admin-password", StringComparer.Ordinal))
        {
            Console.WriteLine(AdminPasswordCommand.ReadHash(builder.Configuration));
            return;
        }
        builder.UseMarketEraSerilog();
        builder.Services.AddEconomyAdmin();
        builder.Services.AddHttpClient<IAdminGameClient, HttpAdminGameClient>((services, client) =>
        {
            var config = services.GetRequiredService<IConfiguration>();
            var address = config["InternalApi:BaseUrl"];
            if (string.IsNullOrWhiteSpace(address) || !Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttp || string.IsNullOrEmpty(uri.Host) ||
                uri.AbsolutePath != "/" || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
                throw new InvalidOperationException("Set InternalApi:BaseUrl to the game internal HTTP listener, e.g. http://game-api:5101.");
            client.BaseAddress = uri;
        });
        var app = builder.Build();
        if (app.Configuration["Admin:TrustedProxy"] is { Length: > 0 } proxyAddress)
        {
            if (!IPAddress.TryParse(proxyAddress, out var proxy))
                throw new InvalidOperationException("Admin:TrustedProxy must be a trusted proxy IP address.");
            var forwarded = new ForwardedHeadersOptions
            {
                ForwardedHeaders = ForwardedHeaders.XForwardedProto,
                ForwardLimit = 1,
            };
            forwarded.KnownIPNetworks.Clear();
            forwarded.KnownProxies.Clear();
            forwarded.KnownProxies.Add(proxy);
            app.UseForwardedHeaders(forwarded);
        }
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapEconomyAdmin();
        app.Run();
    }
}
