using MarketEra.Api.Data;
using MarketEra.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MarketEra.Api.Tests;

internal sealed class PostgresSchema(string schema, string connectionString, ServiceProvider services) : IAsyncDisposable
{
    public string ConnectionString => connectionString;
    public ServiceProvider Services => services;

    public static async Task<PostgresSchema> CreateAsync()
    {
        var schema = $"marketera_test_{Guid.NewGuid():N}";
        var connectionString = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(PostgresFactAttribute.EnvironmentVariable))
        {
            SearchPath = schema,
            Pooling = false,
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<WorldDbContext>().UseNpgsql(connectionString).Options;
        var services = new ServiceCollection()
            .AddScoped(_ => new WorldDbContext(options))
            .AddSingleton<TradingPersistence>()
            .BuildServiceProvider();
        var database = new PostgresSchema(schema, connectionString, services);
        try
        {
            await database.ExecuteAsync($"CREATE SCHEMA \"{schema}\"");
            return database;
        }
        catch
        {
            await services.DisposeAsync();
            throw;
        }
    }

    public TradingPersistence CreatePersistence() => services.GetRequiredService<TradingPersistence>();

    public Task ResetLivingAsync(IConfiguration configuration) => LivingWorldReset.RunAsync(services, configuration);

    public Task MigrateLivingRuntimeAsync(IConfiguration configuration) =>
        LivingRuntimeMigrate.RunAsync(services, configuration);

    public async Task ExecuteAsync(string sql, params NpgsqlParameter[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddRange(parameters);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<T?> ScalarAsync<T>(string sql, params NpgsqlParameter[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddRange(parameters);
        var value = await command.ExecuteScalarAsync();
        return value is DBNull or null ? default : (T)value;
    }

    public async Task<long> CountAsync(string table, string predicate = "")
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM \"{table}\" {predicate}", connection);
        return Assert.IsType<long>(await command.ExecuteScalarAsync());
    }

    // The name is passed as a to_regclass text argument; quoted names match case-sensitively.
    public async Task<bool> TableExistsAsync(string name)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT to_regclass(@name) IS NOT NULL", connection);
        command.Parameters.AddWithValue("name", name);
        return Assert.IsType<bool>(await command.ExecuteScalarAsync());
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await services.DisposeAsync();
        }
        finally
        {
            await ExecuteAsync($"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE");
        }
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class PostgresFactAttribute : FactAttribute
{
    internal const string EnvironmentVariable = "MARKETERA_TEST_POSTGRES";

    public PostgresFactAttribute(int timeoutMilliseconds = 0)
    {
        if (timeoutMilliseconds > 0) Timeout = timeoutMilliseconds;
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EnvironmentVariable)))
            Skip = $"Set {EnvironmentVariable} to a PostgreSQL connection string to run this test.";
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class PostgresTheoryAttribute : TheoryAttribute
{
    public PostgresTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PostgresFactAttribute.EnvironmentVariable)))
            Skip = $"Set {PostgresFactAttribute.EnvironmentVariable} to a PostgreSQL connection string to run this test.";
    }
}
