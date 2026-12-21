using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MarketEra.Api.Data;
using MarketEra.Api.Services;
using MarketEra.Economy.Trading;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using MediaTypeHeaderValue = Microsoft.Net.Http.Headers.MediaTypeHeaderValue;

namespace MarketEra.Api.Admin;

public static class EconomyAdminExtensions
{
    private const string Scheme = "EconomyAdmin";
    private const string AdminPath = "/admin";
    private const string LoginPath = AdminPath + "/login";
    private const string CredentialVersion = "economy_admin_credential_version";
    private const int FormBytesLimit = 512 * 1024;
    private static readonly PasswordHasher<string> Passwords = new();

    public static IServiceCollection AddEconomyAdmin(this IServiceCollection services)
    {
        services.AddAuthentication().AddCookie(Scheme, options =>
        {
            options.Cookie.Name = "__Secure-MarketEra.Admin";
            options.Cookie.Path = AdminPath;
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.ExpireTimeSpan = TimeSpan.FromHours(2);
            options.SlidingExpiration = false;
            options.LoginPath = LoginPath;
            options.Events.OnValidatePrincipal = context =>
            {
                var credentials = AdminCredentials.Read(context.HttpContext);
                if (!IsSecureAdminRequest(context.HttpContext) || credentials is null ||
                    context.Principal?.Identity?.Name != credentials.Username ||
                    context.Principal.FindFirstValue(CredentialVersion) != credentials.Version)
                    context.RejectPrincipal();
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.Headers.CacheControl = "no-store";
                if (IsSecureAdminRequest(context.HttpContext) && AdminCredentials.Read(context.HttpContext) is not null)
                    context.Response.Redirect(LoginPath);
                else
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });
        services.AddAuthorizationBuilder().AddPolicy(Scheme, policy =>
            policy.AddAuthenticationSchemes(Scheme).RequireAuthenticatedUser());
        services.AddAntiforgery(options =>
        {
            options.Cookie.Name = "__Secure-MarketEra.Admin.Csrf";
            options.Cookie.Path = AdminPath;
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
        });
        return services;
    }

    public static WebApplication MapEconomyAdmin(this WebApplication app)
    {
        var admin = app.MapGroup(AdminPath).RequireAuthorization(Scheme);
        admin.AddEndpointFilter(async (invocation, next) =>
        {
            var context = invocation.HttpContext;
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            if (!IsSecureAdminRequest(context) || AdminCredentials.Read(context) is null)
                return Results.NotFound();
            return await next(invocation);
        });
        admin.MapGet("/login", (HttpContext context, IAntiforgery antiforgery) =>
            EconomyAdminPages.Login(antiforgery.GetAndStoreTokens(context))).AllowAnonymous();
        admin.MapPost("/login", LoginAsync).AllowAnonymous();
        admin.MapGet("/style.css", () => Results.Content(EconomyAdminPages.Style, "text/css; charset=utf-8")).AllowAnonymous();
        admin.MapGet("", ShowEconomyAsync);
        admin.MapGet("/bots", ShowBotsAsync);
        admin.MapGet("/bots/history", ShowBotHistoryAsync);
        admin.MapPost("/economy", SaveEconomyAsync);
        admin.MapPost("/logout", LogoutAsync);
        app.MapFallback("/admin/{**path}", static context =>
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }).AllowAnonymous();
        return app;
    }

    private static async Task<IResult> ShowBotsAsync(HttpContext context, IAntiforgery antiforgery, TradingHost host) =>
        EconomyAdminPages.Bots(antiforgery.GetAndStoreTokens(context), await host.GetBotWorkNowAsync());

    private static async Task<IResult> ShowBotHistoryAsync(HttpContext context, IAntiforgery antiforgery, TradingHost host,
        int page = 1)
    {
        if (page < 1 || page > int.MaxValue / BotWorkDays.PageSize)
            return Results.BadRequest("Invalid bot history page.");
        var (rules, days) = await host.GetBotWorkHistoryAsync(page);
        return EconomyAdminPages.BotHistory(antiforgery.GetAndStoreTokens(context), rules, days, page);
    }

    private static async Task<IResult> LoginAsync(HttpContext context, IAntiforgery antiforgery)
    {
        var form = await ReadProtectedFormAsync(context, antiforgery);
        if (form is null) return Results.BadRequest("Invalid form or antiforgery token.");
        if (AdminCredentials.Read(context) is not { } credentials) return Results.NotFound();
        var username = form["username"];
        var password = form["password"];
        if (username.Count != 1 || password.Count != 1 || string.IsNullOrEmpty(password[0]) ||
            !credentials.Verify(username.ToString(), password.ToString()))
            return EconomyAdminPages.Login(antiforgery.GetAndStoreTokens(context), invalid: true);

        var identity = new ClaimsIdentity(
            [new(ClaimTypes.Name, credentials.Username), new(CredentialVersion, credentials.Version)], Scheme);
        await context.SignInAsync(Scheme, new ClaimsPrincipal(identity));
        return Results.Redirect(AdminPath);
    }

    private static async Task<IResult> LogoutAsync(HttpContext context, IAntiforgery antiforgery)
    {
        if (await ReadProtectedFormAsync(context, antiforgery) is null)
            return Results.BadRequest("Invalid form or antiforgery token.");
        await context.SignOutAsync(Scheme);
        return Results.Redirect(LoginPath);
    }

    private static async Task<IResult> ShowEconomyAsync(HttpContext context, IAntiforgery antiforgery, TradingHost host)
    {
        if (!TryTarget(context, out var table, out var key, out var parent, out var adding, out var deleting)) return Results.NotFound();
        var rules = await host.GetLivingRulesAsync();
        if (table == "housing" && rules.Housing is null) return Results.NotFound();
        var tokens = antiforgery.GetAndStoreTokens(context);
        if (!adding && key is null)
            return EconomyAdminPages.Dashboard(tokens, rules, table, saved: context.Request.Query["saved"] == "1");
        try { return deleting ? EconomyAdminPages.ConfirmInputDeletion(tokens, rules, key!, parent!)
            : EconomyAdminPages.Editor(tokens, rules, table, key, parent); }
        catch (TradingException) { return Results.NotFound(); }
    }

    private static async Task<IResult> SaveEconomyAsync(HttpContext context, IAntiforgery antiforgery, TradingHost host)
    {
        var form = await ReadProtectedFormAsync(context, antiforgery);
        if (form is null) return Results.BadRequest("Invalid form or antiforgery token.");
        if (!TryTarget(context, out var table, out var key, out var parent, out var adding, out var deleting) || (!adding && key is null))
            return Results.BadRequest("Select a configuration record.");
        try
        {
            await host.UpdateLivingRulesAsync(rules => deleting
                ? EconomyAdminTables.RemoveInput(rules, key!, parent!)
                : EconomyAdminTables.Apply(table, key, parent, form, rules));
        }
        catch (TradingException exception)
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            var rules = await host.GetLivingRulesAsync();
            try { return deleting
                ? EconomyAdminPages.ConfirmInputDeletion(tokens, rules, key!, parent!, exception.Message, StatusCodes.Status400BadRequest)
                : EconomyAdminPages.Editor(tokens, rules, table, key, parent, form, exception.Message, StatusCodes.Status400BadRequest); }
            catch (TradingException) { return Results.BadRequest(exception.Message); }
        }
        return Results.Redirect(EconomyAdminPages.Url(table) + "&saved=1");
    }

    private static bool TryTarget(HttpContext context, out string table, out string? key, out string? parent, out bool adding, out bool deleting)
    {
        var query = context.Request.Query;
        table = query["table"].FirstOrDefault() ?? "catalog";
        key = query["key"].FirstOrDefault();
        parent = query["parent"].FirstOrDefault();
        adding = query["new"] == "1";
        deleting = query["delete"] == "1";
        var selected = table;
        return EconomyAdminTables.Sections.Any(s => s.Id == selected) && query["table"].Count <= 1 &&
            query["key"].Count <= 1 && query["parent"].Count <= 1 && query["new"].Count <= 1 && query["delete"].Count <= 1 &&
            (!adding || key is null) && (!deleting || table == "inputs" && !adding && key is not null && parent is not null) &&
            (table == "inputs" ? key is null ? adding || parent is null : parent is not null : parent is null);
    }

    private static async Task<IFormCollection?> ReadProtectedFormAsync(HttpContext context, IAntiforgery antiforgery)
    {
        if (!MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var type) ||
            !type.MediaType.Equals("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase) ||
            context.Request.ContentLength > FormBytesLimit)
            return null;
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit &&
            (limit.MaxRequestBodySize is null || limit.MaxRequestBodySize > FormBytesLimit))
            limit.MaxRequestBodySize = FormBytesLimit;
        try
        {
            await antiforgery.ValidateRequestAsync(context);
            return await context.Request.ReadFormAsync(context.RequestAborted);
        }
        catch (Exception error) when (error is AntiforgeryValidationException or InvalidDataException or BadHttpRequestException)
        {
            return null;
        }
    }

    private static bool IsSecureAdminRequest(HttpContext context) =>
        context.Request.IsHttps && context.Request.Path.StartsWithSegments(AdminPath);

    private sealed record AdminCredentials(string Username, string PasswordHash)
    {
        public string Version => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(PasswordHash)));

        public static AdminCredentials? Read(HttpContext context)
        {
            var config = context.RequestServices.GetRequiredService<IConfiguration>();
            var username = config["Admin:Username"];
            var hash = config["Admin:PasswordHash"];
            return string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(hash) ? null : new(username, hash);
        }

        public bool Verify(string username, string password)
        {
            try
            {
                return Passwords.VerifyHashedPassword(Username, PasswordHash, password) != PasswordVerificationResult.Failed &&
                    string.Equals(username, Username, StringComparison.Ordinal);
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }
}
