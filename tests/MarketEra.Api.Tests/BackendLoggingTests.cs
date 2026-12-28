using MarketEra.Admin.Api;
using MarketEra.Api.Admin;
using MarketEra.Api.Configuration;
using MarketEra.Api.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;

namespace MarketEra.Api.Tests;

public sealed class BackendLoggingTests
{
    [Theory]
    [InlineData("MarketEra.Api", "game-api")]
    [InlineData("MarketEra.Admin.Api", "admin-api")]
    public async Task BackendLogDefaultConfigurationWritesToConsoleAndDailyFile(string project, string prefix)
    {
        await using var contentRoot = await CreateContentRootWithDefaultAppsettingsAsync(project);
        await using var app = BuildMinimalHost(contentRoot.Path, project == "MarketEra.Api");
        var marker = $"backend-log-marker-{Guid.NewGuid():N}";
        using var console = CaptureConsoleOut();
        app.Services.GetRequiredService<ILogger<BackendLoggingTests>>().LogInformation("{Marker}", marker);
        await app.StopAsync();
        await FlushSerilogAsync();

        var captured = await console.ReadCapturedAsync();
        Assert.Contains(marker, captured);
        var today = DateTime.Now.ToString("yyyyMMdd");
        var file = Path.Combine(contentRoot.LogsDirectory, $"{prefix}-{today}.log");
        Assert.True(File.Exists(file));
        Assert.Contains(marker, await File.ReadAllTextAsync(file));
    }

    [Theory]
    [InlineData("MarketEra.Api")]
    [InlineData("MarketEra.Admin.Api")]
    public async Task BackendLogNullConfigurationWritesNothing(string project)
    {
        await using var contentRoot = await CreateContentRootWithDefaultAppsettingsAsync(project);
        var builder = CreateBuilder(contentRoot.Path, includePostgresSecrets: false);
        builder.Configuration["Serilog:WriteTo:0:Name"] = "Null";
        builder.Configuration["Serilog:WriteTo:1:Name"] = "Null";
        builder.WebHost.UseTestServer();
        builder.UseMarketEraSerilog();
        await using var app = builder.Build();
        await app.StartAsync();
        var marker = $"backend-log-null-{Guid.NewGuid():N}";
        using var console = CaptureConsoleOut();
        app.Services.GetRequiredService<ILogger<BackendLoggingTests>>().LogInformation("{Marker}", marker);
        await app.StopAsync();
        await FlushSerilogAsync();

        Assert.False(Directory.Exists(contentRoot.LogsDirectory));
        var captured = await console.ReadCapturedAsync();
        Assert.DoesNotContain(marker, captured);
    }

    [Fact]
    public async Task BackendLogFileRedactsConfiguredPostgresConnectionString()
    {
        const string connectionString = "Host=secret.example;Port=5432;Database=marketera;Username=secret-user;Password=secret-pass";
        await using var contentRoot = await CreateContentRootWithDefaultAppsettingsAsync("MarketEra.Api");
        var builder = CreateBuilder(contentRoot.Path, includePostgresSecrets: false);
        builder.Configuration["ConnectionStrings:Postgres"] = connectionString;
        builder.Configuration["Serilog:WriteTo:0:Name"] = "Null";
        builder.WebHost.UseTestServer();
        builder.UseMarketEraSerilog((config, root) =>
        {
            try { return [PostgresConfiguration.GetConnectionString(config, root)]; }
            catch (InvalidOperationException) { return []; }
        });
        await using var app = builder.Build();
        await app.StartAsync();
        app.Services.GetRequiredService<ILogger<BackendLoggingTests>>()
            .LogInformation("postgres endpoint {Connection}", connectionString);
        await app.StopAsync();
        await FlushSerilogAsync();

        var today = DateTime.Now.ToString("yyyyMMdd");
        var fileText = await File.ReadAllTextAsync(Path.Combine(contentRoot.LogsDirectory, $"game-api-{today}.log"));
        Assert.Contains("[redacted]", fileText);
        Assert.DoesNotContain(connectionString, fileText);
    }

    [Fact]
    public async Task BackendLogRetentionKeepsLatestOneHundredEightyDailyFiles()
    {
        await using var contentRoot = await CreateContentRootWithDefaultAppsettingsAsync("MarketEra.Api");
        var today = DateTime.Today;
        var oldest = today.AddDays(-180);
        Directory.CreateDirectory(contentRoot.LogsDirectory);
        for (var day = oldest; day < today; day = day.AddDays(1))
            await File.WriteAllTextAsync(Path.Combine(contentRoot.LogsDirectory, $"game-api-{day:yyyyMMdd}.log"),
                $"stale-{day:yyyyMMdd}");

        var yesterday = today.AddDays(-1);
        var yesterdayMarker = $"yesterday-only-{Guid.NewGuid():N}";
        await File.WriteAllTextAsync(Path.Combine(contentRoot.LogsDirectory, $"game-api-{yesterday:yyyyMMdd}.log"),
            yesterdayMarker);

        await using var app = BuildMinimalHost(contentRoot.Path, includePostgresSecrets: false);
        var todayMarker = $"backend-log-retention-{Guid.NewGuid():N}";
        app.Services.GetRequiredService<ILogger<BackendLoggingTests>>().LogInformation("{Marker}", todayMarker);
        await app.StopAsync();
        await FlushSerilogAsync();

        Assert.False(File.Exists(Path.Combine(contentRoot.LogsDirectory, $"game-api-{oldest:yyyyMMdd}.log")));
        Assert.Equal(180, Directory.GetFiles(contentRoot.LogsDirectory, "game-api-*.log").Length);
        var yesterdayText = await File.ReadAllTextAsync(
            Path.Combine(contentRoot.LogsDirectory, $"game-api-{yesterday:yyyyMMdd}.log"));
        Assert.Contains(yesterdayMarker, yesterdayText);
        Assert.DoesNotContain(todayMarker, yesterdayText);
        Assert.Contains(todayMarker, await File.ReadAllTextAsync(
            Path.Combine(contentRoot.LogsDirectory, $"game-api-{today:yyyyMMdd}.log")));
    }

    [Fact]
    public void BackendLogHashAdminPasswordDoesNotWriteLogsBeforeSerilog()
    {
        var contentRoot = Directory.CreateTempSubdirectory("marketera-hash-log-").FullName;
        try
        {
            File.Copy(SourceAppsettings("MarketEra.Admin.Api"), Path.Combine(contentRoot, "appsettings.json"));
            var previous = Directory.GetCurrentDirectory();
            Directory.SetCurrentDirectory(contentRoot);
            try
            {
                var error = Assert.Throws<InvalidOperationException>(() =>
                    AdminProgram.Main(["--hash-admin-password"]));
                Assert.Contains("interactive terminal", error.Message);
            }
            finally
            {
                Directory.SetCurrentDirectory(previous);
            }

            Assert.False(Directory.Exists(Path.Combine(contentRoot, "logs")));
            var hash = AdminPasswordCommand.Hash(AdminLoggingFixture.Username, AdminLoggingFixture.Password);
            Assert.False(string.IsNullOrWhiteSpace(hash));
            Assert.False(File.Exists(Path.Combine(contentRoot, "logs", "admin-api.log")));
        }
        finally
        {
            Directory.Delete(contentRoot, recursive: true);
        }
    }

    private static WebApplication BuildMinimalHost(string contentRoot, bool includePostgresSecrets)
    {
        var builder = CreateBuilder(contentRoot, includePostgresSecrets);
        builder.WebHost.UseTestServer();
        builder.UseMarketEraSerilog(includePostgresSecrets
            ? (config, root) =>
            {
                try { return [PostgresConfiguration.GetConnectionString(config, root)]; }
                catch (InvalidOperationException) { return []; }
            }
            : null);
        var app = builder.Build();
        app.StartAsync().GetAwaiter().GetResult();
        return app;
    }

    private static WebApplicationBuilder CreateBuilder(string contentRoot, bool includePostgresSecrets)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = contentRoot,
            EnvironmentName = Environments.Development,
        });
        if (includePostgresSecrets)
            builder.Configuration["ConnectionStrings:Postgres"] = "Host=localhost;Database=marketera;Username=test;Password=test";
        return builder;
    }

    private static async Task<ContentRootFixture> CreateContentRootWithDefaultAppsettingsAsync(string project)
    {
        var path = Directory.CreateTempSubdirectory("marketera-backend-log-").FullName;
        File.Copy(SourceAppsettings(project), Path.Combine(path, "appsettings.json"));
        return new ContentRootFixture(path);
    }

    private static string SourceAppsettings(string project) => Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", project, "appsettings.json"));

    private static CapturedConsole CaptureConsoleOut() => new();

    private static async Task FlushSerilogAsync()
    {
        await Log.CloseAndFlushAsync();
        await Task.Delay(50);
    }

    private sealed class ContentRootFixture(string path) : IAsyncDisposable
    {
        public string Path { get; } = path;

        public string LogsDirectory => System.IO.Path.Combine(Path, "logs");

        public ValueTask DisposeAsync()
        {
            Directory.Delete(Path, recursive: true);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class CapturedConsole : IDisposable
    {
        private readonly StringWriter _writer = new();
        private readonly TextWriter _previous = Console.Out;

        public CapturedConsole() => Console.SetOut(TextWriter.Synchronized(_writer));

        public async Task<string> ReadCapturedAsync()
        {
            await FlushSerilogAsync();
            return _writer.ToString();
        }

        public void Dispose() => Console.SetOut(_previous);
    }

    private static class AdminLoggingFixture
    {
        public const string Username = "EconomyOperator";
        public const string Password = "admin-test-password-12";
    }
}