using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Globalization;
using System.Text.RegularExpressions;
using MarketEra.Api.Admin;
using MarketEra.Api.Services;
using MarketEra.Economy.Trading;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MarketEra.Api.Tests;

public sealed class AdminApiTests
{
    private const string AdminName = "EconomyOperator";
    private const string AdminPassword = "admin-test-password";
    private const string PlayerPassword = "player-test-password";
    private const string TokenField = "__RequestVerificationToken";
    private static readonly string PasswordHash = new PasswordHasher<string>().HashPassword(AdminName, AdminPassword);

    [PostgresTheory]
    [InlineData(null, false)]
    [InlineData(AdminName, false)]
    [InlineData(null, true)]
    public async Task EitherMissingCredentialMakesAdminUnavailable(string? username, bool hasHash)
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var baseFactory = environment.CreateFactory();
        await using var factory = Configure(baseFactory, username, hasHash ? PasswordHash : null);
        using var client = CreateClient(factory);
        foreach (var path in new[] { "/admin", "/admin/login" })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }
        using var login = await PostAsync(client, "/admin/login", null, ("username", AdminName), ("password", AdminPassword));
        Assert.Equal(HttpStatusCode.NotFound, login.StatusCode);
    }

    [PostgresFact]
    public async Task AdminRoutingAndGameStaticFilesCoexist()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        var web = Directory.CreateDirectory(Path.Combine(environment.Root, "web"));
        await File.WriteAllTextAsync(Path.Combine(web.FullName, "index.html"), "<html>game-home</html>");
        await File.WriteAllTextAsync(Path.Combine(web.FullName, "game.js"), "game asset");
        var reserved = Directory.CreateDirectory(Path.Combine(web.FullName, "admin"));
        await File.WriteAllTextAsync(Path.Combine(reserved.FullName, "index.html"), "must-not-serve");
        await using var baseFactory = environment.CreateFactory();
        await using var adminFactory = Configure(baseFactory);
        await using var factory = adminFactory.WithWebHostBuilder(builder => builder.UseWebRoot(web.FullName));
        using var client = CreateClient(factory);
        Assert.Contains("game-home", await client.GetStringAsync("/"));
        Assert.Equal("game asset", await client.GetStringAsync("/game.js"));
        using var login = await client.GetAsync("/admin/login");
        Assert.Contains("管理员登录", WebUtility.HtmlDecode(await login.Content.ReadAsStringAsync()));
        Assert.Contains("style-src 'self'", Assert.Single(login.Headers.GetValues("Content-Security-Policy")));
        using var style = await client.GetAsync("/admin/style.css");
        Assert.Equal("text/css", style.Content.Headers.ContentType?.MediaType);
        Assert.Contains("--blue:#1d4ed8", await style.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/admin/index.html")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/admin/does-not-exist")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/market")).StatusCode);
    }

    [PostgresFact]
    public async Task PromptedPasswordCanSignInWithoutCopyingAHash()
    {
        using var output = new StringWriter();
        var keys = new Queue<ConsoleKeyInfo>(AdminPassword.Select(character => new ConsoleKeyInfo(character, ConsoleKey.A, false, false, false)));
        keys.Enqueue(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));
        var hash = AdminPasswordCommand.ReadHash(AdminName, keys.Dequeue, output);
        Assert.Equal($"Admin password (hidden): {Environment.NewLine}", output.ToString());

        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var baseFactory = environment.CreateFactory();
        await using var factory = Configure(baseFactory, AdminName, hash);
        using var client = CreateClient(factory);
        await SignInAsync(client);
    }

    [PostgresFact]
    public async Task AdminSignInAndMarketWorkWithoutAGameWebRoot()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        var missingWebRoot = Path.Combine(environment.Root, "missing-web");
        await using var baseFactory = environment.CreateFactory();
        await using var adminFactory = Configure(baseFactory);
        await using var factory = adminFactory.WithWebHostBuilder(builder => builder.UseWebRoot(missingWebRoot));
        using var client = CreateClient(factory);
        using var home = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.NotFound, home.StatusCode);
        using var market = await client.GetAsync("/market");
        Assert.Equal(HttpStatusCode.OK, market.StatusCode);
        using var admin = await client.GetAsync("/admin");
        AssertRedirect(admin, "/admin/login");
        await SignInAsync(client);
        var page = await OpenEditorAsync(client);
        Assert.Contains("<table>", page);
        Assert.Contains("/admin/style.css", page);
        Assert.DoesNotContain("<textarea", page);
    }

    [PostgresFact]
    public async Task PlayerCredentialsAndBearerTokenDoNotGrantAdminAccessOrViceVersa()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var baseFactory = environment.CreateFactory();
        await using var factory = Configure(baseFactory);
        using var client = CreateClient(factory);
        using var account = await client.PostAsJsonAsync("/accounts", new { username = AdminName, password = PlayerPassword });
        Assert.Equal(HttpStatusCode.Created, account.StatusCode);
        var playerToken = (await account.Content.ReadFromJsonAsync<JsonObject>())!["token"]!.GetValue<string>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", playerToken);
        using var playerSession = await client.GetAsync("/session");
        Assert.Equal(HttpStatusCode.OK, playerSession.StatusCode);
        using var denied = await client.GetAsync("/admin");
        AssertRedirect(denied, "/admin/login");

        var token = await GetLoginTokenAsync(client);
        using var rejected = await PostAsync(client, "/admin/login", token, ("username", AdminName), ("password", PlayerPassword));
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        Assert.Contains("Invalid admin credentials.", await rejected.Content.ReadAsStringAsync());
        using var login = await PostAsync(client, "/admin/login", token, ("username", AdminName), ("password", AdminPassword));
        AssertRedirect(login, "/admin");
        var cookie = AssertSecureCookie(login, "__Secure-MarketEra.Admin");
        client.DefaultRequestHeaders.Authorization = null;
        using var gameRequest = new HttpRequestMessage(HttpMethod.Get, "/session");
        gameRequest.Headers.TryAddWithoutValidation("Cookie", cookie.Split(';')[0]);
        using var notAPlayer = await client.SendAsync(gameRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, notAPlayer.StatusCode);

        using var admin = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, admin.StatusCode);
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        configuration["Admin:PasswordHash"] = new PasswordHasher<string>().HashPassword(AdminName, "rotated-test-password");
        using var revoked = await client.GetAsync("/admin");
        AssertRedirect(revoked, "/admin/login");
        configuration["Admin:PasswordHash"] = null;
        using var disabled = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.NotFound, disabled.StatusCode);
    }

    [PostgresFact]
    public async Task LoginSaveAndLogoutRequireAntiforgeryAndUnknownAdminRoutesReturnNotFound()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var baseFactory = environment.CreateFactory();
        await using var factory = Configure(baseFactory);
        using var client = CreateClient(factory);
        using var otherClient = CreateClient(factory);
        using var insecureClient = factory.CreateClient(new() { AllowAutoRedirect = false });
        using var insecure = await insecureClient.GetAsync("/admin/login");
        Assert.Equal(HttpStatusCode.NotFound, insecure.StatusCode);
        var anonymousToken = await GetLoginTokenAsync(client);
        using var missing = await PostAsync(client, "/admin/login", null, ("username", AdminName), ("password", AdminPassword));
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        using var mismatched = await PostAsync(otherClient, "/admin/login", anonymousToken, ("username", AdminName), ("password", AdminPassword));
        Assert.Equal(HttpStatusCode.BadRequest, mismatched.StatusCode);
        using var stillSignedOut = await client.GetAsync("/admin");
        AssertRedirect(stillSignedOut, "/admin/login");
        await SignInAsync(client);

        using var wrongIdentity = await PostAsync(client, "/admin/economy", anonymousToken, ("rules", "{}"));
        Assert.Equal(HttpStatusCode.BadRequest, wrongIdentity.StatusCode);
        using var noSaveToken = await PostAsync(client, "/admin/economy", null, ("rules", "{}"));
        Assert.Equal(HttpStatusCode.BadRequest, noSaveToken.StatusCode);
        using var noLogoutToken = await PostAsync(client, "/admin/logout", null);
        Assert.Equal(HttpStatusCode.BadRequest, noLogoutToken.StatusCode);
        using var open = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
        using var logout = await PostAsync(client, "/admin/logout", ExtractToken(await open.Content.ReadAsStringAsync()));
        AssertRedirect(logout, "/admin/login");
        using var signedOut = await client.GetAsync("/admin");
        AssertRedirect(signedOut, "/admin/login");
        foreach (var path in new[] { "/admin/unknown", "/admin/nested/unknown.html" })
        {
            using var unknown = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        }
    }

    [PostgresFact]
    public async Task RecipeInputsAreGroupedByProductAndCanBeAddedEditedAndDeletedSafely()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using (var baseFactory = environment.CreateFactory())
        await using (var factory = Configure(baseFactory))
        {
            using var client = CreateClient(factory);
            await SignInAsync(client);
            var host = factory.Services.GetRequiredService<TradingHost>();
            var initial = (await host.GetLivingRulesAsync())!;
            await host.UpdateLivingRulesAsync(initial with
            {
                Catalog = [.. initial.Catalog, new("no-recipe", "<未配置>", LivingItemKind.Commodity, 100),
                    new("no-input", "无耗材商品", LivingItemKind.Commodity, 100)],
                Recipes = [.. initial.Recipes, new("no-input", 1, 1, 0, [])],
            });
            var page = await client.GetStringAsync("/admin?table=inputs");
            Assert.Contains("&lt;", page);
            Assert.DoesNotContain("<未配置>", page);
            var decoded = WebUtility.HtmlDecode(page);
            var clothesGroup = Regex.Match(decoded, "<section class=\"input-group\"><h3>普通衣服 · clothes</h3>(.*?)</section>", RegexOptions.Singleline);
            Assert.True(clothesGroup.Success);
            Assert.Contains("布匹 · cloth", clothesGroup.Value);
            Assert.DoesNotContain("粮食 · grain", clothesGroup.Value);
            Assert.Contains("/admin?table=inputs&parent=clothes&new=1", clothesGroup.Value);
            Assert.Contains("/admin?table=inputs&key=cloth&parent=clothes&delete=1", clothesGroup.Value);
            var rawGroup = Regex.Match(decoded, "<section class=\"input-group\"><h3>粮食 · grain</h3>(.*?)</section>", RegexOptions.Singleline);
            Assert.Contains("基础原料生产不允许耗材", rawGroup.Value);
            var emptyGroup = Regex.Match(decoded, "<section class=\"input-group\"><h3><未配置> · no-recipe</h3>(.*?)</section>", RegexOptions.Singleline);
            Assert.Contains("暂无生产配方", emptyGroup.Value);
            var noInputGroup = Regex.Match(decoded, "<section class=\"input-group\"><h3>无耗材商品 · no-input</h3>(.*?)</section>", RegexOptions.Singleline);
            Assert.Contains("暂无耗材", noInputGroup.Value);
            Assert.Contains("/admin?table=inputs&parent=no-input&new=1", noInputGroup.Value);
            using var invalidParent = await client.GetAsync("/admin?table=inputs&parent=no-recipe&new=1");
            Assert.Equal(HttpStatusCode.NotFound, invalidParent.StatusCode);

            var token = ExtractToken(page);
            var addPage = WebUtility.HtmlDecode(await client.GetStringAsync("/admin?table=inputs&parent=clothes&new=1"));
            Assert.Contains("普通衣服 · clothes", addPage);
            Assert.Contains("readonly", addPage);
            using var add = await PostAsync(client, "/admin/economy?table=inputs&parent=clothes&new=1", token,
                ("recipe", "fine-clothes"), ("item", "wood"), ("quantity", "3"));
            AssertRedirect(add, "/admin?table=inputs&saved=1");
            var updated = (await host.GetLivingRulesAsync())!;
            Assert.Contains(updated.Recipes.Single(r => r.Item == "clothes").Inputs, input => input == new LivingIngredient("wood", 3));
            Assert.DoesNotContain(updated.Recipes.Single(r => r.Item == "fine-clothes").Inputs, input => input.Item == "wood");
            using var edit = await PostAsync(client, "/admin/economy?table=inputs&key=wood&parent=clothes", token, ("quantity", "5"));
            AssertRedirect(edit, "/admin?table=inputs&saved=1");
            Assert.Contains((await host.GetLivingRulesAsync())!.Recipes.Single(r => r.Item == "clothes").Inputs,
                input => input == new LivingIngredient("wood", 5));
            using var duplicate = await PostAsync(client, "/admin/economy?table=inputs&key=wood&parent=clothes", token, ("item", "cloth"), ("quantity", "5"));
            Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
            using var replace = await PostAsync(client, "/admin/economy?table=inputs&key=wood&parent=clothes", token, ("item", "iron"), ("quantity", "5"));
            AssertRedirect(replace, "/admin?table=inputs&saved=1");
            Assert.Contains((await host.GetLivingRulesAsync())!.Recipes.Single(r => r.Item == "clothes").Inputs,
                input => input == new LivingIngredient("iron", 5));

            const string remove = "/admin/economy?table=inputs&key=iron&parent=clothes&delete=1";
            using var missingToken = await PostAsync(client, remove, null);
            Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);
            var confirmation = WebUtility.HtmlDecode(await client.GetStringAsync("/admin?table=inputs&key=iron&parent=clothes&delete=1"));
            Assert.Contains("确认删除耗材", confirmation);
            Assert.Contains("普通衣服", confirmation);
            Assert.Contains("铁料", confirmation);
            using var delete = await PostAsync(client, remove, token);
            AssertRedirect(delete, "/admin?table=inputs&saved=1");
            using var duplicateDelete = await PostAsync(client, remove, token);
            Assert.Equal(HttpStatusCode.BadRequest, duplicateDelete.StatusCode);
            Assert.DoesNotContain((await host.GetLivingRulesAsync())!.Recipes.Single(r => r.Item == "clothes").Inputs, input => input.Item == "iron");

            using var rawAdd = await PostAsync(client, "/admin/economy?table=inputs&parent=grain&new=1", token, ("item", "wood"), ("quantity", "1"));
            Assert.Equal(HttpStatusCode.BadRequest, rawAdd.StatusCode);
            using var removeLuxury = await PostAsync(client, "/admin/economy?table=inputs&key=iron&parent=jewelry&delete=1", token);
            AssertRedirect(removeLuxury, "/admin?table=inputs&saved=1");
            using var lastLuxury = await PostAsync(client, "/admin/economy?table=inputs&key=cloth&parent=jewelry&delete=1", token);
            Assert.Equal(HttpStatusCode.BadRequest, lastLuxury.StatusCode);
            Assert.Contains("role=\"alert\"", await lastLuxury.Content.ReadAsStringAsync());
            Assert.Equal(new LivingIngredient("cloth", 1), Assert.Single((await host.GetLivingRulesAsync())!.Recipes.Single(r => r.Item == "jewelry").Inputs));
        }
        await using var restartedBase = environment.CreateFactory();
        await using var restarted = Configure(restartedBase);
        var restored = (await restarted.Services.GetRequiredService<TradingHost>().GetLivingRulesAsync())!;
        Assert.Equal(new LivingIngredient("cloth", 2), Assert.Single(restored.Recipes.Single(r => r.Item == "clothes").Inputs));
        Assert.Equal(new LivingIngredient("cloth", 1), Assert.Single(restored.Recipes.Single(r => r.Item == "jewelry").Inputs));
    }

    [PostgresFact]
    public async Task RemovingAnIngredientDoesNotChangeAnAlreadyStartedJob()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var baseFactory = environment.CreateFactory();
        await using var factory = Configure(baseFactory);
        using var client = CreateClient(factory);
        await SignInAsync(client);
        var host = factory.Services.GetRequiredService<TradingHost>();
        var player = await host.RegisterAsync("RecipeWorker", PlayerPassword);
        await host.ActLivingAsync(player.Token, "produce", "cloth", null, 1, null);
        await host.AdvanceHourAsync();
        var started = await host.ActLivingAsync(player.Token, "craft", "clothes", null, 1, null);
        Assert.Equal("cloth", Assert.Single(started.Job!.Inputs).Item);
        var token = ExtractToken(await client.GetStringAsync("/admin?table=inputs"));
        using var delete = await PostAsync(client, "/admin/economy?table=inputs&key=cloth&parent=clothes&delete=1", token);
        AssertRedirect(delete, "/admin?table=inputs&saved=1");
        Assert.Empty((await host.GetLivingRulesAsync())!.Recipes.Single(r => r.Item == "clothes").Inputs);
        Assert.Equal("cloth", Assert.Single((await host.GetLivingAsync(player.Token)).Job!.Inputs).Item);
        await host.AdvanceHourAsync();
        Assert.Contains((await host.GetLivingAsync(player.Token)).Batches,
            batch => batch.Item == "clothes" && batch.Inputs.Any(input => input.Item == "cloth"));
    }

    [PostgresFact]
    public async Task ProductLinksAllowEditingRawAndManufacturingBatchTimesAndAmounts()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using (var baseFactory = environment.CreateFactory())
        await using (var factory = Configure(baseFactory))
        {
            using var client = CreateClient(factory);
            await SignInAsync(client);
            var catalog = WebUtility.HtmlDecode(await client.GetStringAsync("/admin?table=catalog"));
            Assert.Contains("/admin?table=recipes&key=grain", catalog);
            Assert.Contains("/admin?table=recipes&key=clothes", catalog);
            var inputs = WebUtility.HtmlDecode(await client.GetStringAsync("/admin?table=inputs"));
            Assert.Contains("/admin?table=recipes&key=grain", inputs);
            Assert.Contains("每批 8，耗时 1 游戏小时", inputs);
            var token = ExtractToken(await client.GetStringAsync("/admin?table=recipes&key=grain"));
            using var raw = await PostAsync(client, "/admin/economy?table=recipes&key=grain", token,
                ("output", "8"), ("hours", "2"), ("fee", "0"), ("tool", ""), ("minimumSkill", "0"), ("skillItem", ""));
            AssertRedirect(raw, "/admin?table=recipes&saved=1");
            using var manufactured = await PostAsync(client, "/admin/economy?table=recipes&key=clothes", token,
                ("output", "2"), ("hours", "3"), ("fee", "1000"), ("tool", ""), ("minimumSkill", "0"), ("skillItem", ""));
            AssertRedirect(manufactured, "/admin?table=recipes&saved=1");
            inputs = WebUtility.HtmlDecode(await client.GetStringAsync("/admin?table=inputs"));
            Assert.Contains("每批 8，耗时 2 游戏小时", inputs);
            Assert.Contains("每批 2，耗时 3 游戏小时", inputs);
            var host = factory.Services.GetRequiredService<TradingHost>();
            var player = await host.RegisterAsync("BatchWorker", PlayerPassword);
            var started = await host.ActLivingAsync(player.Token, "produce", "grain", null, 1, null);
            Assert.Equal(8, started.Job!.Quantity);
            Assert.Equal(started.Hour + 2, started.Job.CompletesHour);
            await host.AdvanceHourAsync();
            Assert.DoesNotContain((await host.GetLivingAsync(player.Token)).Batches, batch => batch.Item == "grain");
            await host.AdvanceHourAsync();
            Assert.Contains((await host.GetLivingAsync(player.Token)).Batches, batch => batch.Item == "grain" && batch.Quantity == 8);
            await host.ActLivingAsync(player.Token, "produce", "cloth", null, 1, null);
            await host.AdvanceHourAsync();
            var craft = await host.ActLivingAsync(player.Token, "craft", "clothes", null, 1, null);
            Assert.Equal(2, craft.Job!.Quantity);
            Assert.Equal(craft.Hour + 3, craft.Job.CompletesHour);
        }
        await using var restartedBase = environment.CreateFactory();
        await using var restarted = Configure(restartedBase);
        var rules = (await restarted.Services.GetRequiredService<TradingHost>().GetLivingRulesAsync())!;
        Assert.Equal((8, 2), (rules.Recipes.Single(r => r.Item == "grain").Quantity, rules.Recipes.Single(r => r.Item == "grain").Hours));
        Assert.Equal((2, 3), (rules.Recipes.Single(r => r.Item == "clothes").Quantity, rules.Recipes.Single(r => r.Item == "clothes").Hours));
    }

    [PostgresFact]
    public async Task AdminCanAddHousingAsAProductWithAProductionRecipe()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using (var baseFactory = environment.CreateFactory())
        await using (var factory = Configure(baseFactory))
        {
            using var client = CreateClient(factory);
            await SignInAsync(client);
            var token = ExtractToken(await client.GetStringAsync("/admin?table=catalog&new=1"));
            using var create = await PostAsync(client, "/admin/economy?table=catalog&new=1", token,
                ("item", "loft"), ("name", "阁楼"), ("kind", "Housing"), ("price", "1000"),
                ("durability", "2400"), ("tier", "1"), ("withRecipe", "1"),
                ("output", "1"), ("hours", "6"), ("fee", "0"), ("tool", ""),
                ("minimumSkill", "0"), ("skillItem", ""), ("ingredient", "grain"), ("inputQuantity", "2"));
            AssertRedirect(create, "/admin?table=catalog&saved=1");
            var page = WebUtility.HtmlDecode(await client.GetStringAsync("/admin?table=inputs"));
            Assert.Contains("阁楼 · loft", page);
            Assert.Contains("/admin?table=recipes&key=loft", page);
            Assert.Contains("粮食 · grain", page);
        }
        await using var restartedBase = environment.CreateFactory();
        await using var restarted = Configure(restartedBase);
        var rules = (await restarted.Services.GetRequiredService<TradingHost>().GetLivingRulesAsync())!;
        Assert.Equal((LivingItemKind.Housing, 2400), (rules.Catalog.Single(item => item.Id == "loft").Kind,
            rules.Catalog.Single(item => item.Id == "loft").DurabilityHours));
        Assert.Equal(new LivingIngredient("grain", 2), Assert.Single(rules.Recipes.Single(recipe => recipe.Item == "loft").Inputs));
    }

    [PostgresFact]
    public async Task IndividualRecordsCanBeEditedAndAddedAndSurviveRestart()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        var world = new TradingWorld(LivingRules.Default with { Housing = HousingConfig.Defaults(100_000, 1_000_000) }).Capture();
        await environment.SaveWorldAsync(new TradingSave(world, []));
        var changedPromotion = LivingRules.Default.StatusPromotionDays + 1;
        await using (var baseFactory = environment.CreateFactory())
        await using (var factory = Configure(baseFactory))
        {
            using var client = CreateClient(factory);
            await SignInAsync(client);
            var page = await OpenEditorAsync(client);
            var token = ExtractToken(page);
            var host = factory.Services.GetRequiredService<TradingHost>();
            Assert.Equal(LivingRules.Default.StatusPromotionDays, (await host.GetLivingRulesAsync())!.StatusPromotionDays);
            Assert.Contains("name=\"promotion\"", await client.GetStringAsync("/admin?table=settings&key=settings"));

            const string settings = "/admin/economy?table=settings&key=settings";
            using var partial = await PostAsync(client, settings, token, ("promotion", "1"));
            Assert.Equal(HttpStatusCode.BadRequest, partial.StatusCode);
            using var invalid = await PostAsync(client, settings, token, ("promotion", "-1"), ("grace", "3"));
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            Assert.Contains("role=\"alert\"", await invalid.Content.ReadAsStringAsync());
            Assert.Equal(LivingRules.Default.StatusPromotionDays, (await host.GetLivingRulesAsync())!.StatusPromotionDays);
            using var save = await PostAsync(client, settings, token,
                ("promotion", changedPromotion.ToString(CultureInfo.InvariantCulture)), ("grace", "3"));
            AssertRedirect(save, "/admin?table=settings&saved=1");

            using var housing = await PostAsync(client, "/admin/economy?table=housing&key=housing", token, ("month", "31"));
            AssertRedirect(housing, "/admin?table=housing&saved=1");
            using var plan = await PostAsync(client, "/admin/economy?table=inputs&key=wood&parent=house-plain", token,
                ("item", "wood"), ("quantity", "111"));
            AssertRedirect(plan, "/admin?table=inputs&saved=1");

            const string catalog = "/admin/economy?table=catalog&new=1";
            using var invalidLuxury = await PostAsync(client, catalog, token, ("item", "display-case"), ("name", "Display case"),
                ("kind", "Luxury"), ("price", "700"), ("durability", "0"), ("tier", "0"));
            Assert.Equal(HttpStatusCode.BadRequest, invalidLuxury.StatusCode);
            Assert.DoesNotContain((await host.GetLivingRulesAsync())!.Catalog, i => i.Id == "display-case");
            using var addLuxury = await PostAsync(client, catalog, token, ("item", "display-case"), ("name", "Display case"),
                ("kind", "Luxury"), ("price", "700"), ("durability", "0"), ("tier", "0"), ("output", "1"), ("hours", "2"), ("fee", "10"),
                ("tool", ""), ("minimumSkill", "1"), ("skillItem", "grain"), ("ingredient", "wood"), ("inputQuantity", "2"));
            AssertRedirect(addLuxury, "/admin?table=catalog&saved=1");
            using var add = await PostAsync(client, catalog, token, ("item", "test-token"), ("name", "<script>Test</script>"),
                ("kind", "Commodity"), ("price", "100"), ("durability", "0"), ("tier", "0"));
            AssertRedirect(add, "/admin?table=catalog&saved=1");
            var listing = await client.GetStringAsync("/admin?table=catalog");
            Assert.Contains("&lt;script&gt;Test&lt;/script&gt;", listing);
            Assert.DoesNotContain("<script>", listing);
            using var edit = await PostAsync(client, "/admin/economy?table=catalog&key=test-token", token,
                ("name", "Test token"), ("kind", "Raw"), ("price", "125"), ("durability", "0"));
            AssertRedirect(edit, "/admin?table=catalog&saved=1");

            using var recipe = await PostAsync(client, "/admin/economy?table=recipes&new=1", token, ("item", "test-token"),
                ("output", "2"), ("hours", "1"), ("fee", "0"), ("tool", ""), ("minimumSkill", "0"), ("skillItem", ""), ("ingredient", ""));
            AssertRedirect(recipe, "/admin?table=recipes&saved=1");
            using var recipeEdit = await PostAsync(client, "/admin/economy?table=recipes&key=test-token", token,
                ("output", "4"), ("hours", "1"), ("fee", "0"), ("tool", ""), ("minimumSkill", "0"), ("skillItem", ""));
            AssertRedirect(recipeEdit, "/admin?table=recipes&saved=1");
            const string inputs = "/admin/economy?table=inputs&new=1";
            using var unknownInput = await PostAsync(client, inputs, token, ("recipe", "test-token"), ("item", "missing"), ("quantity", "2"));
            Assert.Equal(HttpStatusCode.BadRequest, unknownInput.StatusCode);
            using var input = await PostAsync(client, inputs, token, ("recipe", "test-token"), ("item", "grain"), ("quantity", "2"));
            AssertRedirect(input, "/admin?table=inputs&saved=1");
            using var duplicate = await PostAsync(client, inputs, token, ("recipe", "test-token"), ("item", "grain"), ("quantity", "8"));
            Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
            using var inputEdit = await PostAsync(client, "/admin/economy?table=inputs&key=grain&parent=test-token", token, ("quantity", "3"));
            AssertRedirect(inputEdit, "/admin?table=inputs&saved=1");
        }

        await using var restartedBase = environment.CreateFactory();
        await using var restarted = Configure(restartedBase);
        using var afterRestart = CreateClient(restarted);
        await SignInAsync(afterRestart);
        Assert.Contains("Test token", await afterRestart.GetStringAsync("/admin?table=catalog"));
        var restartedRules = (await restarted.Services.GetRequiredService<TradingHost>().GetLivingRulesAsync())!;
        Assert.Equal(changedPromotion, restartedRules.StatusPromotionDays);
        Assert.Equal(31, restartedRules.Housing!.DaysPerMonth);
        Assert.Equal(111, restartedRules.Recipes.Single(recipe => recipe.Item == "house-plain").Inputs.Single(input => input.Item == "wood").Quantity);
        Assert.Equal(LivingItemKind.Commodity, Assert.Single(restartedRules.Catalog, i => i.Id == "test-token").Kind);
        var addedRecipe = Assert.Single(restartedRules.Recipes, r => r.Item == "test-token");
        Assert.Equal(4, addedRecipe.Quantity);
        Assert.Equal(new LivingIngredient("grain", 3), Assert.Single(addedRecipe.Inputs));
        Assert.Equal(new LivingIngredient("wood", 2), Assert.Single(Assert.Single(restartedRules.Recipes, r => r.Item == "display-case").Inputs));
    }

    [PostgresFact]
    public async Task CityConfigurationAndConsumptionRulesCanBeEditedAndDeleted()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using (var baseFactory = environment.CreateFactory())
        await using (var factory = Configure(baseFactory))
        {
            using var client = CreateClient(factory);
            await SignInAsync(client);
            var host = factory.Services.GetRequiredService<TradingHost>();
            var token = ExtractToken(await client.GetStringAsync("/admin?table=city"));

            const string city = "/admin/economy?table=city&key=city";
            using var missing = await PostAsync(client, city, token, ("tax", "1500"));
            Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
            using var invalidPremium = await PostAsync(client, city, token,
                ("tax", "1500"), ("residents", "12"), ("window", "5"), ("premium", "20000"));
            Assert.Equal(HttpStatusCode.BadRequest, invalidPremium.StatusCode);
            using var invalidWindow = await PostAsync(client, city, token,
                ("tax", "1500"), ("residents", "12"), ("window", "0"), ("premium", "500"));
            Assert.Equal(HttpStatusCode.BadRequest, invalidWindow.StatusCode);
            using var invalidTax = await PostAsync(client, city, token,
                ("tax", "-1"), ("residents", "12"), ("window", "5"), ("premium", "500"));
            Assert.Equal(HttpStatusCode.BadRequest, invalidTax.StatusCode);
            var untouched = (await host.GetLivingRulesAsync())!.City!;
            Assert.Equal(CityDemandConfig.Default.TaxFenPerResidentDay, untouched.TaxFenPerResidentDay);
            Assert.Contains("role=\"alert\"", await invalidTax.Content.ReadAsStringAsync());

            using var save = await PostAsync(client, city, token,
                ("tax", "1200"), ("residents", "12"), ("window", "5"), ("premium", "500"));
            AssertRedirect(save, "/admin?table=city&saved=1");
            var saved = (await host.GetLivingRulesAsync())!.City!;
            Assert.Equal((1_200L, 12, 5, 500), (saved.TaxFenPerResidentDay, saved.ResidentsPerPlayer,
                saved.ActivePlayerWindowDays, saved.ProcurementPremiumBps));
            Assert.Equal(CityDemandConfig.Default.Consumption!.Length, saved.Consumption!.Length);

            var listing = WebUtility.HtmlDecode(await client.GetStringAsync("/admin?table=city-consumption"));
            Assert.Contains("ration", listing);
            Assert.Contains("每日", listing);
            Assert.Contains("/admin?table=city-consumption&key=ration&delete=1", listing);
            using var add = await PostAsync(client, "/admin/economy?table=city-consumption&new=1", token,
                ("item", "wood"), ("mode", "Daily"), ("amount", "2"), ("interval", "1"), ("minDays", "5"), ("maxDays", "10"));
            AssertRedirect(add, "/admin?table=city-consumption&saved=1");
            Assert.Contains((await host.GetLivingRulesAsync())!.City!.Consumption!,
                rule => rule == new CityConsumptionRule("wood", CityDemandMode.Daily, 2, 1, 5, 10));
            using var duplicateAdd = await PostAsync(client, "/admin/economy?table=city-consumption&new=1", token,
                ("item", "wood"), ("mode", "Daily"), ("amount", "2"), ("interval", "1"), ("minDays", "5"), ("maxDays", "10"));
            Assert.Equal(HttpStatusCode.BadRequest, duplicateAdd.StatusCode);

            const string wood = "/admin/economy?table=city-consumption&key=wood";
            using var invertedStock = await PostAsync(client, wood, token,
                ("mode", "Daily"), ("amount", "2"), ("interval", "1"), ("minDays", "10"), ("maxDays", "5"));
            Assert.Equal(HttpStatusCode.BadRequest, invertedStock.StatusCode);
            using var shortInterval = await PostAsync(client, wood, token,
                ("mode", "Random"), ("amount", "1"), ("interval", "1"), ("minDays", "5"), ("maxDays", "10"));
            Assert.Equal(HttpStatusCode.BadRequest, shortInterval.StatusCode);
            using var zeroAmount = await PostAsync(client, wood, token,
                ("mode", "Daily"), ("amount", "0"), ("interval", "1"), ("minDays", "5"), ("maxDays", "10"));
            Assert.Equal(HttpStatusCode.BadRequest, zeroAmount.StatusCode);
            Assert.Contains((await host.GetLivingRulesAsync())!.City!.Consumption!,
                rule => rule == new CityConsumptionRule("wood", CityDemandMode.Daily, 2, 1, 5, 10));

            using var edit = await PostAsync(client, wood, token,
                ("mode", "Random"), ("amount", "1"), ("interval", "20"), ("minDays", "3"), ("maxDays", "9"));
            AssertRedirect(edit, "/admin?table=city-consumption&saved=1");
            Assert.Contains((await host.GetLivingRulesAsync())!.City!.Consumption!,
                rule => rule == new CityConsumptionRule("wood", CityDemandMode.Random, 1, 20, 3, 9));
        }

        await using (var restartedBase = environment.CreateFactory())
        await using (var restarted = Configure(restartedBase))
        {
            using var client = CreateClient(restarted);
            await SignInAsync(client);
            var host = restarted.Services.GetRequiredService<TradingHost>();
            var rules = (await host.GetLivingRulesAsync())!.City!;
            Assert.Equal((1_200L, 12, 5, 500), (rules.TaxFenPerResidentDay, rules.ResidentsPerPlayer,
                rules.ActivePlayerWindowDays, rules.ProcurementPremiumBps));
            Assert.Contains(rules.Consumption!, rule => rule == new CityConsumptionRule("wood", CityDemandMode.Random, 1, 20, 3, 9));
            var token = ExtractToken(await client.GetStringAsync("/admin?table=city-consumption"));

            const string remove = "/admin/economy?table=city-consumption&key=wood&delete=1";
            var confirmation = WebUtility.HtmlDecode(await client.GetStringAsync("/admin?table=city-consumption&key=wood&delete=1"));
            Assert.Contains("确认删除城市消耗规则", confirmation);
            Assert.Contains("木料", confirmation);
            using var missingToken = await PostAsync(client, remove, null);
            Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);
            using var delete = await PostAsync(client, remove, token);
            AssertRedirect(delete, "/admin?table=city-consumption&saved=1");
            Assert.DoesNotContain((await host.GetLivingRulesAsync())!.City!.Consumption!, rule => rule.Item == "wood");
            using var duplicateDelete = await PostAsync(client, remove, token);
            Assert.Equal(HttpStatusCode.BadRequest, duplicateDelete.StatusCode);
        }
    }

    [PostgresFact]
    public async Task CityRecordsPageShowsDailySettlementRecords()
    {
        await using var environment = await TradingApiTestEnvironment.CreateAsync();
        await using var baseFactory = environment.CreateFactory();
        await using var factory = Configure(baseFactory);
        using var client = CreateClient(factory);
        await SignInAsync(client);
        var host = factory.Services.GetRequiredService<TradingHost>();
        Assert.Contains("暂无每日记录", await client.GetStringAsync("/admin/city-records"));

        await host.RegisterAsync("CityResident", PlayerPassword);
        for (var hour = 0; hour < 7; hour++) await host.AdvanceHourAsync();
        var city = await host.GetCityStateAsync();
        var day = Assert.Single(city.Days);
        Assert.Equal((0L, 10, 10_000L), (day.Day, day.Residents, day.TaxFen));

        var page = WebUtility.HtmlDecode(await client.GetStringAsync("/admin/city-records"));
        Assert.Contains("游戏日 0", page);
        Assert.Contains("居民 10", page);
        Assert.Contains("税收 10000 分", page);
        Assert.Contains("金币储备 10000 分", page);
        Assert.Contains("ration", page);
        Assert.Contains("×11 @880", page);
    }

    private static WebApplicationFactory<Program> Configure(WebApplicationFactory<Program> factory,
        string? username, string? hash) => factory.WithWebHostBuilder(builder =>
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Admin:Username"] = username,
            ["Admin:PasswordHash"] = hash,
        })));

    private static WebApplicationFactory<Program> Configure(WebApplicationFactory<Program> factory) =>
        Configure(factory, AdminName, PasswordHash);

    private static HttpClient CreateClient(WebApplicationFactory<Program> factory) => factory.CreateClient(new()
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
    });

    private static async Task SignInAsync(HttpClient client)
    {
        using var response = await PostAsync(client, "/admin/login", await GetLoginTokenAsync(client),
            ("username", AdminName), ("password", AdminPassword));
        AssertRedirect(response, "/admin");
    }

    private static async Task<string> GetLoginTokenAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/admin/login");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        if (response.Headers.Contains("Set-Cookie")) AssertSecureCookie(response, "__Secure-MarketEra.Admin.Csrf");
        return ExtractToken(await response.Content.ReadAsStringAsync());
    }

    private static async Task<string> OpenEditorAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/admin");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, string? token,
        params (string Key, string Value)[] fields)
    {
        var values = fields.ToDictionary(field => field.Key, field => field.Value);
        if (token is not null) values[TokenField] = token;
        using var form = new FormUrlEncodedContent(values);
        return await client.PostAsync(path, form);
    }

    private static string ExtractToken(string page)
    {
        var token = Regex.Match(page, $"name=\"{TokenField}\" value=\"([^\"]+)\"");
        Assert.True(token.Success, "Missing antiforgery form token.");
        return WebUtility.HtmlDecode(token.Groups[1].Value);
    }


    private static string AssertSecureCookie(HttpResponseMessage response, string name)
    {
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith(name + "=", StringComparison.Ordinal));
        Assert.Contains("; path=/admin;", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        return cookie;
    }

    private static void AssertRedirect(HttpResponseMessage response, string location)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(location, response.Headers.Location?.OriginalString);
    }
}
