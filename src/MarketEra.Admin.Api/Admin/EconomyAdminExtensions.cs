using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MarketEra.Admin.Api;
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
                if (context.Request.Path.StartsWithSegments("/admin/api/v1"))
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                }
                if (IsUnknownRulePath(context.Request.Path))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return Task.CompletedTask;
                }
                if (IsSecureAdminRequest(context.HttpContext) && AdminCredentials.Read(context.HttpContext) is not null)
                {
                    var path = context.Request.Path.Value![AdminPath.Length..] + context.Request.QueryString;
                    if (string.IsNullOrEmpty(path)) path = "/";
                    var login = AdminVueAssets.IsAvailable(context.HttpContext)
                        ? $"{LoginPath}?next={Uri.EscapeDataString(path)}"
                        : LoginPath;
                    context.Response.Redirect(login);
                }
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
            context.Response.Headers.ContentSecurityPolicy = AdminVueAssets.IsAvailable(context)
                ? "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; font-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'; object-src 'none'"
                : "default-src 'none'; style-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            if (!IsSecureAdminRequest(context) || AdminCredentials.Read(context) is null)
                return Results.NotFound();
            return await next(invocation);
        });
        admin.MapGet("/login", ShowLoginOrVueAsync).AllowAnonymous();
        admin.MapPost("/login", LoginAsync).AllowAnonymous();
        admin.MapGet("/style.css", () => Results.Content(EconomyAdminPages.Style, "text/css; charset=utf-8")).AllowAnonymous();
        admin.MapGet("/assets/{**path}", AdminVueAssets.Asset).AllowAnonymous();
        admin.MapGet("", (HttpContext context, IAntiforgery antiforgery, IAdminGameClient game) =>
            ShowPageOrVueAsync(context, () => ShowEconomyAsync(context, antiforgery, game)));
        admin.MapGet("/rules/{table}", (HttpContext context, string table, IAntiforgery antiforgery, IAdminGameClient game) =>
            ShowRulePageOrVueAsync(context, table, () => ShowEconomyAsync(context, antiforgery, game)));
        admin.MapGet("/rules/{table}/new", async (HttpContext context, string table) =>
            await ShowRulePageOrVueAsync(context, table, () => Task.FromResult<IResult>(Results.NotFound())));
        admin.MapGet("/rules/{table}/edit", async (HttpContext context, string table) =>
            await ShowRulePageOrVueAsync(context, table, () => Task.FromResult<IResult>(Results.NotFound())));
        admin.MapGet("/city", (HttpContext context, IAntiforgery antiforgery, IAdminGameClient game) =>
            ShowPageOrVueAsync(context, () => ShowCityAsync(context, antiforgery, game)));
        admin.MapGet("/city/history", (HttpContext context, IAntiforgery antiforgery, IAdminGameClient game, int page = 1) =>
            ShowPageOrVueAsync(context, () => ShowCityHistoryAsync(context, antiforgery, game, page)));
        admin.MapGet("/bots", (HttpContext context, IAntiforgery antiforgery, IAdminGameClient game) =>
            ShowPageOrVueAsync(context, () => ShowBotsAsync(context, antiforgery, game)));
        admin.MapGet("/bots/history", (HttpContext context, IAntiforgery antiforgery, IAdminGameClient game, int page = 1) =>
            ShowPageOrVueAsync(context, () => ShowBotHistoryAsync(context, antiforgery, game, page)));
        admin.MapPost("/economy", SaveEconomyAsync);
        admin.MapPost("/logout", LogoutAsync);
        admin.MapGet("/api/v1/csrf", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            return Results.Ok(new { requestToken = tokens.RequestToken });
        }).AllowAnonymous();
        admin.MapPost("/api/v1/login", JsonLoginAsync).AllowAnonymous();
        admin.MapGet("/api/v1/session", (HttpContext context) => Results.Ok(new { username = context.User.Identity!.Name }));
        admin.MapPost("/api/v1/logout", async (HttpContext context, IAntiforgery antiforgery) =>
        {
            try { await antiforgery.ValidateRequestAsync(context); }
            catch (AntiforgeryValidationException) { return Results.BadRequest(new { error = "invalid_antiforgery_token" }); }
            await context.SignOutAsync(Scheme);
            return Results.NoContent();
        });
        admin.MapGet("/api/v1/rules", (IAdminGameClient game) => game.GetRulesAsync());
        admin.MapGet("/api/v1/rules/tables", async (IAdminGameClient game, CancellationToken cancellationToken) =>
            EconomyAdminSchema.Tables(await game.GetRulesAsync(cancellationToken)));
        admin.MapGet("/api/v1/rules/table/{table}", async (string table, IAdminGameClient game,
            CancellationToken cancellationToken) =>
        {
            try { return Results.Ok(EconomyAdminSchema.Table(table, await game.GetRulesAsync(cancellationToken))); }
            catch (TradingException error) { return Results.NotFound(new { error = error.Code }); }
        });
        admin.MapGet("/api/v1/rules/editor/{table}", async (string table, string? key, string? parent,
            IAdminGameClient game, CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(EconomyAdminSchema.Editor(table, await game.GetRulesAsync(cancellationToken), key, parent));
            }
            catch (TradingException error)
            {
                return Results.NotFound(new { error = error.Code });
            }
        });
        admin.MapPost("/api/v1/rules/command", JsonSaveRuleAsync);
        admin.MapPost("/api/v1/population", JsonSavePopulationAsync);
        admin.MapPost("/api/v1/city/stock", JsonSaveCityStockAsync);
        admin.MapGet("/api/v1/city/stock-adjustments", async (IAdminGameClient game, int page = 1) =>
        {
            try { return Results.Ok(new { adjustments = await game.GetCityStockAdjustmentsAsync(page) }); }
            catch (Exception error) when (error is TradingException or AdminGatewayException)
            {
                return Results.BadRequest(new { error = error.Message });
            }
        });
        admin.MapGet("/api/v1/city", (IAdminGameClient game) => game.GetCityAsync());
        admin.MapGet("/api/v1/city/history", (IAdminGameClient game, int page = 1) => game.GetCityHistoryAsync(page));
        admin.MapGet("/api/v1/bots", (IAdminGameClient game) => game.GetBotsAsync());
        admin.MapGet("/api/v1/bots/history", (IAdminGameClient game, int page = 1) => game.GetBotHistoryAsync(page));
        app.MapFallback("/admin/{**path}", static context =>
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }).AllowAnonymous();
        return app;
    }

    private static async Task<IResult> ShowLoginOrVueAsync(HttpContext context, IAntiforgery antiforgery) =>
        AdminVueAssets.IsAvailable(context)
            ? await AdminVueAssets.IndexOrNotFoundAsync(context)
            : EconomyAdminPages.Login(antiforgery.GetAndStoreTokens(context));

    private static Task<IResult> ShowPageOrVueAsync(HttpContext context, Func<Task<IResult>> legacy) =>
        AdminVueAssets.IsAvailable(context) ? AdminVueAssets.IndexOrNotFoundAsync(context) : legacy();

    private static Task<IResult> ShowRulePageOrVueAsync(HttpContext context, string table, Func<Task<IResult>> legacy) =>
        !EconomyAdminTables.Sections.Any(section => section.Id == table)
            ? Task.FromResult(Results.NotFound())
            : ShowPageOrVueAsync(context, legacy);

    private static async Task<IResult> ShowBotsAsync(HttpContext context, IAntiforgery antiforgery, IAdminGameClient game) =>
        EconomyAdminPages.Bots(antiforgery.GetAndStoreTokens(context), await game.GetBotsAsync(context.RequestAborted));

    private static async Task<IResult> ShowCityAsync(HttpContext context, IAntiforgery antiforgery, IAdminGameClient game) =>
        EconomyAdminPages.City(antiforgery.GetAndStoreTokens(context), await game.GetRulesAsync(context.RequestAborted),
            await game.GetCityAsync(context.RequestAborted));

    private static async Task<IResult> ShowCityHistoryAsync(HttpContext context, IAntiforgery antiforgery, IAdminGameClient game,
        int page = 1)
    {
        if (page < 1 || page > int.MaxValue / CityWarehouseDays.PageSize)
            return Results.BadRequest("Invalid city history page.");
        var history = await game.GetCityHistoryAsync(page, context.RequestAborted);
        return EconomyAdminPages.CityHistory(antiforgery.GetAndStoreTokens(context), history.Rules, history.Days, page);
    }

    private static async Task<IResult> ShowBotHistoryAsync(HttpContext context, IAntiforgery antiforgery, IAdminGameClient game,
        int page = 1)
    {
        if (page < 1 || page > int.MaxValue / BotWorkDays.PageSize)
            return Results.BadRequest("Invalid bot history page.");
        var history = await game.GetBotHistoryAsync(page, context.RequestAborted);
        return EconomyAdminPages.BotHistory(antiforgery.GetAndStoreTokens(context), history.Rules, history.Days, page);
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

    private static async Task<IResult> JsonLoginAsync(HttpContext context, IAntiforgery antiforgery, JsonLoginRequest input)
    {
        try { await antiforgery.ValidateRequestAsync(context); }
        catch (AntiforgeryValidationException) { return Results.BadRequest(new { error = "invalid_antiforgery_token" }); }
        if (AdminCredentials.Read(context) is not { } credentials ||
            !credentials.Verify(input.Username ?? "", input.Password ?? ""))
            return Results.Unauthorized();
        var identity = new ClaimsIdentity(
            [new(ClaimTypes.Name, credentials.Username), new(CredentialVersion, credentials.Version)], Scheme);
        await context.SignInAsync(Scheme, new ClaimsPrincipal(identity));
        return Results.Ok(new { username = credentials.Username });
    }

    private static async Task<IResult> LogoutAsync(HttpContext context, IAntiforgery antiforgery)
    {
        if (await ReadProtectedFormAsync(context, antiforgery) is null)
            return Results.BadRequest("Invalid form or antiforgery token.");
        await context.SignOutAsync(Scheme);
        return Results.Redirect(LoginPath);
    }

    private static async Task<IResult> ShowEconomyAsync(HttpContext context, IAntiforgery antiforgery, IAdminGameClient game)
    {
        if (!TryTarget(context, out var table, out var key, out var parent, out var adding, out var deleting)) return Results.NotFound();
        var rules = await game.GetRulesAsync(context.RequestAborted);
        if (table == "housing" && rules.Housing is null) return Results.NotFound();
        var tokens = antiforgery.GetAndStoreTokens(context);
        if (!adding && key is null)
            return EconomyAdminPages.Dashboard(tokens, rules, table, saved: context.Request.Query["saved"] == "1");
        try { return deleting ? EconomyAdminPages.ConfirmInputDeletion(tokens, rules, key!, parent!)
            : EconomyAdminPages.Editor(tokens, rules, table, key, parent); }
        catch (TradingException) { return Results.NotFound(); }
    }

    private static async Task<IResult> SaveEconomyAsync(HttpContext context, IAntiforgery antiforgery, IAdminGameClient game)
    {
        var form = await ReadProtectedFormAsync(context, antiforgery);
        if (form is null) return Results.BadRequest("Invalid form or antiforgery token.");
        if (!TryTarget(context, out var table, out var key, out var parent, out var adding, out var deleting) || (!adding && key is null))
            return Results.BadRequest("Select a configuration record.");
        try
        {
            var values = EconomyAdminTables.Editor(table, await game.GetRulesAsync(context.RequestAborted), key, parent)
                .ToDictionary(field => field.Name, field =>
                    field.Locked ? field.Value :
                    form[field.Name].Count == 1 ? form[field.Name].ToString() :
                    table == "inputs" && !adding && field.Name == "item" ? field.Value :
                    field.Optional && form[field.Name].Count == 0 ? field.Value : null);
            await game.ApplyRuleAsync(new AdminRuleCommand(table, key, parent, adding, deleting, values), context.RequestAborted);
        }
        catch (Exception exception) when (exception is TradingException or AdminGatewayException)
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            var rules = await game.GetRulesAsync(context.RequestAborted);
            try { return deleting
                ? EconomyAdminPages.ConfirmInputDeletion(tokens, rules, key!, parent!, exception.Message, StatusCodes.Status400BadRequest)
                : EconomyAdminPages.Editor(tokens, rules, table, key, parent, form, exception.Message, StatusCodes.Status400BadRequest); }
            catch (TradingException) { return Results.BadRequest(exception.Message); }
        }
        return Results.Redirect(EconomyAdminPages.Url(table) + "&saved=1");
    }

    private static async Task<IResult> JsonSaveRuleAsync(HttpContext context, IAntiforgery antiforgery,
        AdminRuleCommand command, IAdminGameClient game)
    {
        try { await antiforgery.ValidateRequestAsync(context); }
        catch (AntiforgeryValidationException) { return Results.BadRequest(new { error = "invalid_antiforgery_token" }); }
        try { return Results.Ok(await game.ApplyRuleAsync(command, context.RequestAborted)); }
        catch (AdminGatewayException error) { return Results.BadRequest(new { error = error.Message }); }
    }

    private static async Task<IResult> JsonSavePopulationAsync(HttpContext context, IAntiforgery antiforgery,
        PopulationMixCommand command, IAdminGameClient game)
    {
        try { await antiforgery.ValidateRequestAsync(context); }
        catch (AntiforgeryValidationException) { return Results.BadRequest(new { error = "invalid_antiforgery_token" }); }
        try { return Results.Ok(await game.ApplyPopulationAsync(command, context.RequestAborted)); }
        catch (AdminGatewayException error) { return Results.BadRequest(new { error = error.Message }); }
    }

    private static async Task<IResult> JsonSaveCityStockAsync(HttpContext context, IAntiforgery antiforgery,
        CityStockCommand command, IAdminGameClient game)
    {
        try { await antiforgery.ValidateRequestAsync(context); }
        catch (AntiforgeryValidationException) { return Results.BadRequest(new { error = "invalid_antiforgery_token" }); }
        try { return Results.Ok(await game.ApplyCityStockAsync(command, context.User.Identity?.Name, context.RequestAborted)); }
        catch (Exception error) when (error is TradingException or AdminGatewayException)
        {
            return Results.BadRequest(new { error = error.Message });
        }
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

    internal sealed record JsonLoginRequest(string? Username, string? Password);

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

    private static bool IsUnknownRulePath(PathString path)
    {
        const string prefix = "/admin/rules/";
        var value = path.Value;
        if (value is null || !value.StartsWith(prefix, StringComparison.Ordinal)) return false;
        var tableEnd = value.IndexOf('/', prefix.Length);
        var table = tableEnd < 0 ? value[prefix.Length..] : value[prefix.Length..tableEnd];
        return !EconomyAdminTables.Sections.Any(section => section.Id == table);
    }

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
