using MarketEra.Api.Configuration;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace MarketEra.Api.Tests;

public sealed class PostgresConfigurationTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("marketera-postgres-config-");

    [Fact]
    public void ReadsRepositoryEnvFromApiContentRootAndPreservesPasswordCharacters()
    {
        File.WriteAllText(Path.Combine(_directory.FullName, "MarketEra.sln"), "");
        var apiRoot = _directory.CreateSubdirectory(Path.Combine("src", "MarketEra.Api"));
        File.WriteAllText(Path.Combine(_directory.FullName, ".env"), """
            # Credentials
            POSTGRES_USER=trader
            POSTGRES_PASSWORD=' pass;word=#" '
            """);

        var connection = new NpgsqlConnectionStringBuilder(PostgresConfiguration.GetConnectionString(
            new ConfigurationBuilder().Build(), apiRoot.FullName));

        Assert.Equal("192.168.31.250", connection.Host);
        Assert.Equal(5432, connection.Port);
        Assert.Equal("marketera", connection.Database);
        Assert.Equal("trader", connection.Username);
        Assert.Equal(" pass;word=#\" ", connection.Password);
    }

    [Fact]
    public void FullConnectionStringOverridesIndividualFields()
    {
        const string connection = "Host=db;Database=alternate;Username=trader;Password=secret";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = connection,
            ["POSTGRES_PORT"] = "invalid",
        }).Build();

        Assert.Equal(connection, PostgresConfiguration.GetConnectionString(config, _directory.FullName));
    }

    [Theory]
    [InlineData("", "secret")]
    [InlineData("trader", "")]
    public void MissingCredentialsFailExplicitly(string user, string password)
    {
        File.WriteAllText(Path.Combine(_directory.FullName, ".env"), $"POSTGRES_USER={user}\nPOSTGRES_PASSWORD={password}");

        var exception = Assert.Throws<InvalidOperationException>(() =>
            PostgresConfiguration.GetConnectionString(new ConfigurationBuilder().Build(), _directory.FullName));
        Assert.Contains("POSTGRES_USER and POSTGRES_PASSWORD", exception.Message);
    }

    public void Dispose() => _directory.Delete(recursive: true);
}
