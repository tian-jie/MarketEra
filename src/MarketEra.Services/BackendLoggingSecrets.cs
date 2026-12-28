namespace MarketEra.Api.Services;

internal static class BackendLoggingSecrets
{
    private static readonly AsyncLocal<string[]?> Captured = new();

    public static void Capture(IConfiguration configuration, string contentRoot,
        Func<IConfiguration, string, IEnumerable<string>>? additionalSecrets)
    {
        var secrets = new List<string>();
        AddIfPresent(secrets, configuration.GetConnectionString("Postgres"));
        AddIfPresent(secrets, configuration["Admin:Password"]);
        AddIfPresent(secrets, configuration["Admin:PasswordHash"]);
        if (additionalSecrets is not null)
        {
            foreach (var secret in additionalSecrets(configuration, contentRoot))
                AddIfPresent(secrets, secret);
        }

        Captured.Value = secrets
            .Where(secret => !string.IsNullOrEmpty(secret))
            .Distinct()
            .OrderByDescending(secret => secret.Length)
            .ToArray();
    }

    public static string[] GetCapturedSecrets() => Captured.Value ?? [];

    public static string Redact(string text, IReadOnlyList<string> secrets)
    {
        foreach (var secret in secrets)
            text = text.Replace(secret, "[redacted]", StringComparison.Ordinal);
        return text;
    }

    private static void AddIfPresent(ICollection<string> secrets, string? value)
    {
        if (!string.IsNullOrEmpty(value)) secrets.Add(value);
    }
}