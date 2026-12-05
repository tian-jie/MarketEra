using Npgsql;

namespace MarketEra.Api.Configuration;

internal static class PostgresConfiguration
{
    public static string GetConnectionString(IConfiguration config, string contentRoot)
    {
        if (config.GetConnectionString("Postgres") is { } connection && !string.IsNullOrWhiteSpace(connection))
            return connection;

        var file = FindEnvFile(contentRoot);
        var fields = file is null ? new Dictionary<string, string>() : ReadFields(file);
        string? Get(string key) => config[key] ?? fields.GetValueOrDefault(key);

        var username = Get("POSTGRES_USER");
        var password = Get("POSTGRES_PASSWORD");
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Set POSTGRES_USER and POSTGRES_PASSWORD in the repository-root .env file or environment before starting the API.");

        var port = Get("POSTGRES_PORT") ?? "5432";
        if (!int.TryParse(port, out var parsedPort) || parsedPort is < 1 or > 65535)
            throw new InvalidOperationException("POSTGRES_PORT must be an integer from 1 to 65535.");

        return new NpgsqlConnectionStringBuilder
        {
            Host = Get("POSTGRES_HOST") ?? "192.168.31.250",
            Port = parsedPort,
            Database = Get("POSTGRES_DATABASE") ?? "marketera",
            Username = username,
            Password = password,
        }.ConnectionString;
    }

    private static string? FindEnvFile(string contentRoot)
    {
        var local = Path.Combine(contentRoot, ".env");
        for (var directory = new DirectoryInfo(contentRoot); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "MarketEra.sln")))
            {
                var root = Path.Combine(directory.FullName, ".env");
                if (File.Exists(root)) return root;
                break;
            }
        }
        return File.Exists(local) ? local : null;
    }

    private static Dictionary<string, string> ReadFields(string path)
    {
        var fields = new Dictionary<string, string>();
        foreach (var line in File.ReadLines(path))
        {
            var text = line.Trim();
            if (text.StartsWith('#')) continue;
            var separator = text.IndexOf('=');
            if (separator < 1) continue;
            var value = text[(separator + 1)..].Trim();
            if (value.Length >= 2 && value[0] is '"' or '\'' && value[0] == value[^1])
                value = value[1..^1];
            fields[text[..separator].Trim()] = value;
        }
        return fields;
    }
}
