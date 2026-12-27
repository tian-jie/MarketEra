using Microsoft.AspNetCore.Identity;

namespace MarketEra.Api.Admin;

internal static class AdminPasswordCommand
{
    public static string ReadHash(IConfiguration configuration)
    {
        if (Console.IsInputRedirected)
            throw new InvalidOperationException("Enter the admin password in an interactive terminal.");
        return ReadHash(configuration["Admin:Username"], () => Console.ReadKey(intercept: true), Console.Error);
    }

    internal static string ReadHash(string? username, Func<ConsoleKeyInfo> readKey, TextWriter output)
    {
        if (string.IsNullOrWhiteSpace(username))
            throw new InvalidOperationException("Set Admin__Username before entering the admin password.");

        var password = new System.Text.StringBuilder();
        output.Write("Admin password (hidden): ");
        while (true)
        {
            var key = readKey();
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace && password.Length > 0) password.Length--;
            else if (!char.IsControl(key.KeyChar) && password.Length < 256) password.Append(key.KeyChar);
        }
        output.WriteLine();
        return Hash(username, password.ToString());
    }

    internal static void ApplyConfiguredPassword(IConfiguration configuration)
    {
        if (!string.IsNullOrWhiteSpace(configuration["Admin:PasswordHash"]))
            return;
        var password = configuration["Admin:Password"];
        if (string.IsNullOrWhiteSpace(password))
            return;
        configuration["Admin:PasswordHash"] = Hash(configuration["Admin:Username"], password);
    }

    internal static string Hash(string? username, string password)
    {
        if (string.IsNullOrWhiteSpace(username))
            throw new InvalidOperationException("Set Admin__Username before setting Admin__Password.");
        if (password.Length < 12)
            throw new InvalidOperationException("Use at least 12 characters for the admin password.");
        return new PasswordHasher<string>().HashPassword(username, password);
    }
}
