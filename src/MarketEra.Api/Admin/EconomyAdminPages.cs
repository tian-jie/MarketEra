using System.Text.Encodings.Web;
using MarketEra.Economy.Trading;
using Microsoft.AspNetCore.Antiforgery;

namespace MarketEra.Api.Admin;

internal static class EconomyAdminPages
{
    internal const string Style = """
        :root{color-scheme:light;--blue:#1d4ed8;--deep:#112a58;--muted:#485c7a;--line:#dbe5f3;--paper:#fff}
        *{box-sizing:border-box}body{margin:0;background:#eef4fc;color:#142646;font:16px/1.55 system-ui,sans-serif}
        a{color:var(--blue);text-decoration:none}a:hover{text-decoration:underline}a:focus-visible,button:focus-visible,input:focus-visible,select:focus-visible{outline:3px solid #6497ff;outline-offset:3px}
        .hero{background:linear-gradient(115deg,#112a58,#1d4ed8);color:white;padding:1.5rem max(1rem,calc((100% - 76rem)/2)) 2.25rem}
        .hero-top,.section-top,.actions{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:.75rem}.hero p{color:#e0ebff;margin:0}.brand{font-size:.83rem;letter-spacing:.14em;font-weight:750}.hero h1{margin:1rem 0 .15rem;font-size:clamp(1.75rem,4vw,2.65rem);line-height:1.25}
        main{max-width:78rem;margin:0 auto;padding:1rem 1rem 3rem}.login{max-width:32rem;margin:1.5rem auto}.tabs{display:flex;flex-wrap:wrap;gap:.45rem;margin:0 0 1rem;padding:0;list-style:none}
        .tabs a{display:block;padding:.6rem .95rem;background:white;border:1px solid var(--line);border-radius:.65rem;color:var(--deep);font-weight:650}.tabs a[aria-current=page]{background:var(--blue);border-color:var(--blue);color:white}
        .card{background:var(--paper);border:1px solid var(--line);border-radius:1rem;box-shadow:0 .4rem 1.4rem #173b7710;padding:clamp(.9rem,3vw,1.6rem)}
        h2{margin:0;font-size:1.45rem}p{margin:.45rem 0 1rem}.hint,.count{color:var(--muted)}.count{font-size:.88rem}.badge{color:#1e40af;background:#eaf1ff;border-radius:4rem;padding:.15rem .65rem;margin-left:.35rem;white-space:nowrap}
        .scroll{overflow:auto;border:1px solid var(--line);border-radius:.65rem}table{border-collapse:collapse;width:100%;text-align:left}th,td{padding:.65rem .85rem;border-bottom:1px solid var(--line);overflow-wrap:anywhere}th{background:#edf4ff;color:var(--deep);white-space:nowrap;font-size:.89rem}tbody tr:last-child td{border-bottom:0}tbody tr:nth-child(even){background:#f8faff}td:last-child{white-space:nowrap}.edit{font-weight:650}
        .grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,16rem),1fr));gap:1rem;margin:1.15rem 0}.login .grid{grid-template-columns:1fr}label{display:block;font-weight:650}input:not([type=checkbox]),select{display:block;width:100%;margin-top:.3rem;padding:.62rem .7rem;border:1px solid #acbfd9;border-radius:.5rem;background:white;color:#142646;font:inherit}input[readonly]{background:#eef4fc}fieldset{border:1px solid var(--line);border-radius:.65rem;margin:0 0 1rem;padding:.85rem 1rem}legend{font-weight:700;color:var(--deep)}
        button,.button{display:inline-flex;align-items:center;justify-content:center;background:var(--blue);color:white;border:1px solid transparent;border-radius:.55rem;padding:.55rem .9rem;font:inherit;font-weight:700;cursor:pointer}button:hover,.button:hover{background:#1e40af;text-decoration:none}.secondary{background:white;border-color:var(--line);color:var(--deep)}.secondary:hover{background:#eaf1ff}.hero button{background:transparent;border-color:#a7c3ff}.hero button:hover{background:#ffffff20}.actions{justify-content:flex-start}
        .notice{padding:.75rem 1rem;border-radius:.55rem;margin:0 0 .9rem;background:#e7f6ef;color:#155338}.error{background:#fff0ed;color:#962b23}
        .input-group{padding:1rem 0;border-top:1px solid var(--line)}.input-group h3{margin:.25rem 0}.input-group .scroll{margin-top:.65rem}.danger{background:#a52a2a}.danger:hover{background:#7f1d1d}
        """;

    internal static IResult Login(AntiforgeryTokenSet tokens, bool invalid = false) => Page("管理员登录", $"""
        <div class="card login">
          <h2>管理员登录</h2><p class="hint">请使用独立的后台账号，不使用游戏账号。</p>
          {Message(invalid ? "Invalid admin credentials." : null)}
          <form method="post" action="/admin/login">
            {Token(tokens)}
            <div class="grid">
              <label>用户名<input name="username" autocomplete="username" required></label>
              <label>密码<input name="password" type="password" autocomplete="current-password" required></label>
            </div>
            <button type="submit">登录</button>
          </form>
        </div>
        """, invalid ? 401 : 200);

    internal static IResult Dashboard(AntiforgeryTokenSet tokens, LivingRules? rules, string table, bool saved = false, int status = 200)
    {
        if (rules is null) return AdminPage(tokens, "<div class=\"card\"><p>Living economy is disabled.</p></div>", status);
        var section = EconomyAdminTables.Sections.Single(s => s.Id == table);
        var model = EconomyAdminTables.Describe(table, rules);
        var rows = model.Rows.ToArray();
        var headers = string.Concat(model.Headers.Select(h => $"<th scope=\"col\">{Encode(h)}</th>"));
        var body = string.Concat(rows.Select(r => $"<tr>{string.Concat(r.Cells.Select(c => $"<td>{(c.Length == 0 ? "—" : Encode(c))}</td>"))}<td><a class=\"edit\" href=\"{Encode(Url(table, r.Key, r.Parent))}\" aria-label=\"{Encode($"编辑 {r.Parent} {r.Key}")}\">编辑</a>" +
            (table == "catalog" && rules.Recipes.Any(recipe => recipe.Item == r.Key)
                ? $" · <a href=\"{Encode(Url("recipes", r.Key))}\">配置产量和工时</a>" : "") +
            (table == "city-consumption" ? $" · <a href=\"{Encode(Url(table, r.Key, deleting: true))}\">删除</a>" : "") + "</td></tr>"));
        var add = table != "inputs" && model.AddLabel is { } label ? $"<a class=\"button\" href=\"{Encode(Url(table, adding: true))}\">{Encode(label)}</a>" : "";
        var content = table == "inputs" ? InputGroups(rules) : $"""
              <div class="scroll" tabindex="0" role="region" aria-label="{Encode(section.Title)}">
                <table><thead><tr>{headers}<th scope="col">操作</th></tr></thead><tbody>
                {(rows.Length == 0 ? $"<tr><td colspan=\"{model.Headers.Length + 1}\">暂无记录。</td></tr>" : body)}
                </tbody></table>
              </div>
            """;
        return AdminPage(tokens, $"""
            {Navigation(table)}
            {(saved ? "<p class=\"notice\" role=\"status\">记录已保存并生效。</p>" : "")}
            <section class="card">
              <div class="section-top"><h2>{Encode(section.Title)} <span class="count badge">{rows.Length} 条记录</span></h2>{add}</div>
              <p class="hint">{Encode(section.Description)}</p>
              {content}
            </section>
            """, status);
    }

    private static string InputGroups(LivingRules rules) => string.Concat(rules.Catalog.Select(item =>
    {
        var recipe = rules.Recipes.FirstOrDefault(entry => entry.Item == item.Id);
        var title = $"{item.Name} · {item.Id}";
        string content;
        if (recipe is null)
            content = $"<p class=\"hint\">暂无生产配方。<a href=\"{Encode(Url("recipes", adding: true))}\">新增生产配方</a></p>";
        else
        {
            var add = item.Kind == LivingItemKind.Raw
                ? "<p class=\"hint\">基础原料生产不允许耗材。</p>"
                : $"<a class=\"button\" href=\"{Encode(Url("inputs", parent: item.Id, adding: true))}\">新增耗材</a>";
            var rows = string.Concat(recipe.Inputs.Select(input =>
            {
                var name = rules.Catalog.First(entry => entry.Id == input.Item).Name;
                var edit = Url("inputs", input.Item, item.Id);
                var delete = Url("inputs", input.Item, item.Id, deleting: true);
                return $"<tr><td>{Encode($"{name} · {input.Item}")}</td><td>{input.Quantity}</td><td>" +
                    $"<a class=\"edit\" href=\"{Encode(edit)}\">编辑</a> · <a href=\"{Encode(delete)}\">删除</a></td></tr>";
            }));
            content = $"""
                <p><a href="{Encode(Url("recipes", item.Id))}">配置产量和工时</a> · 每批 {recipe.Quantity}，耗时 {recipe.Hours} 游戏小时</p>
                {add}
                <div class="scroll" tabindex="0" role="region" aria-label="{Encode(title)}耗材">
                  <table><thead><tr><th scope="col">耗材商品</th><th scope="col">用量</th><th scope="col">操作</th></tr></thead><tbody>
                  {(recipe.Inputs.Length == 0 ? "<tr><td colspan=\"3\">暂无耗材。</td></tr>" : rows)}
                  </tbody></table>
                </div>
                """;
        }
        return $"<section class=\"input-group\"><h3>{Encode(title)}</h3>{content}</section>";
    }));

    internal static IResult ConfirmInputDeletion(AntiforgeryTokenSet tokens, LivingRules rules, string key, string? parent,
        string? error = null, int status = 200)
    {
        if (parent is null)
        {
            _ = EconomyAdminTables.Editor("city-consumption", rules, key, null);
            var consumed = rules.Catalog.Single(item => item.Id == key);
            return AdminPage(tokens, $"""
                {Navigation("city-consumption")}
                <section class="card">
                  <h2>确认删除城市消耗规则</h2>
                  <p>删除居民对 {Encode(consumed.Name)}（{Encode(key)}）的消耗规则？</p>
                  <p class="hint">删除后立即生效；已记录的消耗和税收不受影响。规则校验失败时不会删除。</p>
                  {Message(error)}
                  <form method="post" action="{Encode(Url("city-consumption", key, post: true, deleting: true))}">
                    {Token(tokens)}
                    <div class="actions"><button class="danger" type="submit">确认删除</button><a class="button secondary" href="{Encode(Url("city-consumption"))}">取消</a></div>
                  </form>
                </section>
                """, status);
        }
        _ = EconomyAdminTables.Editor("inputs", rules, key, parent);
        var product = rules.Catalog.Single(item => item.Id == parent);
        var ingredient = rules.Catalog.Single(item => item.Id == key);
        return AdminPage(tokens, $"""
            {Navigation("inputs")}
            <section class="card">
              <h2>确认删除耗材</h2>
              <p>从 {Encode(product.Name)}（{Encode(parent)}）的配方中删除 {Encode(ingredient.Name)}（{Encode(key)}）？</p>
              <p class="hint">删除后立即生效；已开工任务的投入不变。规则校验失败时不会删除。</p>
              {Message(error)}
              <form method="post" action="{Encode(Url("inputs", key, parent, post: true, deleting: true))}">
                {Token(tokens)}
                <div class="actions"><button class="danger" type="submit">确认删除</button><a class="button secondary" href="{Encode(Url("inputs"))}">取消</a></div>
              </form>
            </section>
            """, status);
    }

    internal static IResult Editor(AntiforgeryTokenSet tokens, LivingRules rules, string table, string? key, string? parent,
        IFormCollection? form = null, string? error = null, int status = 200)
    {
        var section = EconomyAdminTables.Sections.Single(s => s.Id == table);
        var adding = key is null;
        var fields = EconomyAdminTables.Editor(table, rules, key, parent);
        var optionalRecipe = adding && table == "catalog";
        var title = adding ? EconomyAdminTables.Describe(table, rules).AddLabel! : $"编辑 · {section.Title}";
        string Render(IEnumerable<EconomyAdminTables.Field> group) => string.Concat(group.Select(f => RenderField(f, form)));
        var primary = Render(optionalRecipe ? fields.Take(6) : fields);
        var recipe = optionalRecipe ? $"""
            <fieldset><legend>同时新增生产配方</legend>
              <label><input type="checkbox" name="withRecipe" value="1" {(form is not null && form["withRecipe"] == "1" ? "checked" : "")}> 为此商品建立配方</label>
              <p class="hint">奢侈品必须同时保存有效配方，且要求技能和至少一项耗材。其他商品可稍后新增配方。保存后可在耗材表添加更多耗材。</p>
              <div class="grid">{Render(fields.Skip(6))}</div>
            </fieldset>
            """ : "";
        return AdminPage(tokens, $"""
            {Navigation(table)}
            <section class="card">
              <h2>{Encode(title)}</h2><p class="hint">{Encode(adding && table == "housing" ? "启用时建立默认住房商品及配方，可在商品目录和生产配方中编辑。" : section.Description)}</p>
              {Message(error)}
              <form method="post" action="{Encode(Url(table, key, parent, adding, post: true))}">
                {Token(tokens)}<div class="grid">{primary}</div>{recipe}
                <div class="actions"><button type="submit">保存记录</button><a class="button secondary" href="{Encode(Url(table))}">返回列表</a></div>
              </form>
            </section>
            """, status);
    }

    internal static string Url(string table, string? key = null, string? parent = null, bool adding = false, bool post = false, bool deleting = false) =>
        $"/admin{(post ? "/economy" : "")}?table={Uri.EscapeDataString(table)}" +
        (key is null ? "" : $"&key={Uri.EscapeDataString(key)}") +
        (parent is null ? "" : $"&parent={Uri.EscapeDataString(parent)}") +
        (adding ? "&new=1" : "") + (deleting ? "&delete=1" : "");

    private static string RenderField(EconomyAdminTables.Field field, IFormCollection? form)
    {
        var submitted = form?[field.Name];
        var value = !field.Locked && submitted is { Count: 1 } input ? input[0] ?? "" : field.Value;
        var name = Encode(field.Name);
        var required = field.Optional || field.Locked ? "" : " required";
        var content = field.Options is { } options && !field.Locked
            ? $"<select name=\"{name}\"{required}><option value=\"\">{(field.Optional ? "无" : "请选择")}</option>" +
                string.Concat(options.Select(o => $"<option value=\"{Encode(o.Value)}\"{(value == o.Value ? " selected" : "")}>{Encode(o.Label)}</option>")) + "</select>"
            : $"<input name=\"{name}\" value=\"{Encode(field.Locked && field.Options is { } lockedOptions ? lockedOptions.Single(x => x.Value == value).Label : value)}\"{(field.Numeric ? " inputmode=\"numeric\"" : "")}{(field.Locked ? " readonly" : required)}>";
        return $"<label>{Encode(field.Label)}{content}</label>";
    }

    private static string Navigation(string table) => "<nav aria-label=\"配置分类\"><ul class=\"tabs\">" +
        string.Concat(EconomyAdminTables.Sections.Select(s => $"<li><a href=\"{Encode(Url(s.Id))}\"{(s.Id == table ? " aria-current=\"page\"" : "")}>{Encode(s.Title)}</a></li>")) +
        $"<li><a href=\"/admin/city-records\"{(table == "city-records" ? " aria-current=\"page\"" : "")}>城市记录</a></li></ul></nav>";

    internal static IResult CityRecords(AntiforgeryTokenSet tokens, CitySnapshot city)
    {
        var holdings = string.Concat(city.Portfolio.Holdings.Select(holding =>
            $"<tr><td>{Encode(holding.Category)}</td><td>{holding.Quantity}</td></tr>"));
        var days = string.Concat(city.Days.Reverse().Select(day =>
        {
            var items = string.Concat(day.Items.Select(item =>
                $"<tr><td>{Encode(item.Item)}</td><td>{item.Demand}</td><td>{item.Consumed}</td><td>{item.Shortfall}</td>" +
                $"<td>{item.StockAfter}</td><td>{(item.BuyOrderId is { } id ? $"{id} ×{item.BuyQuantity} @{item.BuyLimitPrice}" : "—")}</td></tr>"));
            return $"""
                <section class="input-group"><h3>游戏日 {day.Day} · 居民 {day.Residents} · 税收 {day.TaxFen} 分</h3>
                  <div class="scroll" tabindex="0" role="region" aria-label="游戏日 {day.Day} 消耗记录">
                    <table><thead><tr><th scope="col">商品</th><th scope="col">需求</th><th scope="col">实际消耗</th><th scope="col">缺口</th><th scope="col">消耗后库存</th><th scope="col">采购单</th></tr></thead><tbody>
                    {(day.Items.Length == 0 ? "<tr><td colspan=\"6\">当日无消耗配置。</td></tr>" : items)}
                    </tbody></table>
                  </div>
                </section>
                """;
        }));
        return AdminPage(tokens, $"""
            {Navigation("city-records")}
            <section class="card">
              <div class="section-top"><h2>城市记录 <span class="count badge">{city.Days.Length} 天</span></h2></div>
              <p class="hint">虚拟城市的税收、每日消耗与采购记录；金币储备 {city.Portfolio.Cash} 分。</p>
              <div class="scroll" tabindex="0" role="region" aria-label="城市库存">
                <table><thead><tr><th scope="col">库存商品</th><th scope="col">数量</th></tr></thead><tbody>
                {(city.Portfolio.Holdings.Length == 0 ? "<tr><td colspan=\"2\">库存为空。</td></tr>" : holdings)}
                </tbody></table>
              </div>
            </section>
            {(days.Length == 0 ? "<section class=\"card\"><p class=\"hint\">暂无每日记录。</p></section>" : days)}
            """, 200);
    }

    private static IResult AdminPage(AntiforgeryTokenSet tokens, string body, int status) => Page("经济配置管理", body, status, $"""
        <form method="post" action="/admin/logout">{Token(tokens)}<button type="submit">退出登录</button></form>
        """);

    private static IResult Page(string title, string body, int status, string toolbar = "") => Results.Content($"""
        <!doctype html>
        <html lang="zh-CN">
        <head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>{Encode(title)} · MarketEra</title><link rel="stylesheet" href="/admin/style.css"></head>
        <body><header class="hero"><div class="hero-top"><span class="brand">MARKETERA / ADMIN</span>{toolbar}</div>
        <h1>{Encode(title)}</h1><p>MarketEra 实物经济后台</p></header><main>{body}</main></body></html>
        """, "text/html; charset=utf-8", statusCode: status);

    private static string Token(AntiforgeryTokenSet tokens) =>
        $"<input type=\"hidden\" name=\"{Encode(tokens.FormFieldName)}\" value=\"{Encode(tokens.RequestToken ?? "")}\">";

    private static string Message(string? text) => text is null ? "" : $"<p class=\"notice error\" role=\"alert\">{Encode(text)}</p>";

    private static string Encode(string text) => HtmlEncoder.Default.Encode(text);
}
