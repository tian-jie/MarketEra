using System.Globalization;
using MarketEra.Api.Data;
using MarketEra.Economy.Trading;
using Microsoft.AspNetCore.Antiforgery;

namespace MarketEra.Api.Admin;

internal static partial class EconomyAdminPages
{
    private static readonly string[] CityDemandItems =
        ["ration", "fine-ration", "clothes", "fine-clothes", "jewelry", "decoration", "fine-furnishing"];

    internal static IResult City(AntiforgeryTokenSet tokens, LivingRules rules, TradingCityOverview? city)
    {
        if (city is null)
            return AdminPage(tokens, $"""
                {Navigation("city", rules)}
                <section class="card">
                  <div class="section-top"><h2>城市概况</h2>{CityHistoryLink}</div>
                  <p class="hint">当前世界未启用城市，暂无居民或城市仓库数据。</p>
                </section>
                """, 200, "城市概况");

        var names = rules.Catalog.ToDictionary(item => item.Id, item => item.Name);
        var rows = string.Concat(city.Warehouse.Select(stock =>
        {
            var coverage = stock.DailyDemand == 0 ? 0m : (decimal)stock.Quantity / stock.DailyDemand;
            var status = coverage >= 30 ? "储备充足"
                : coverage > 10 ? "补货中"
                : coverage > 0 ? "库存偏低"
                : "库存告急";
            var demand = stock.DailyDemand.ToString(
                stock.DailyDemand == decimal.Truncate(stock.DailyDemand) ? "0" : "0.##",
                CultureInfo.InvariantCulture);
            return $"""
                <tr><th scope="row">{ItemLabel(names, stock.Item)}</th><td>{stock.Quantity}</td>
                <td>{demand}</td><td>{coverage.ToString("0.0", CultureInfo.InvariantCulture)} 天</td>
                <td>{stock.PendingDemand}</td><td>{stock.ReserveTarget}</td><td>{status}</td></tr>
                """;
        }));
        return AdminPage(tokens, $"""
            {Navigation("city", rules)}
            <section class="card">
              <div class="section-top"><h2>城市概况</h2><div class="actions">{CityHistoryLink}<a class="button secondary" href="/admin/city">刷新现况</a></div></div>
              <p class="hint">{GameTime(city.Hour)}，数据来自当前世界快照。</p>
              <dl class="metrics">
                <div class="metric"><dt>居民数</dt><dd>{city.Population} 人</dd></div>
                <div class="metric"><dt>仓库品类</dt><dd>{city.Warehouse.Length} 类</dd></div>
              </dl>
              <div class="scroll" tabindex="0" role="region" aria-label="城市仓库库存">
                <table><thead><tr><th scope="col">物资</th><th scope="col">当前库存</th><th scope="col">日均需求</th>
                <th scope="col">可维持</th><th scope="col">本轮未满足</th><th scope="col">30 天目标</th><th scope="col">状态</th></tr></thead>
                <tbody>{rows}</tbody></table>
              </div>
              <p class="hint">库存可用天数按“实际库存 ÷ 日均需求”计算；不计在制品、卖盘和未来采购。本轮未满足需求不会滚入下一轮。</p>
            </section>
            """, 200, "城市概况");
    }

    private const string CityHistoryLink = """<a class="button secondary" href="/admin/city/history">查看城市历史</a>""";

    internal static IResult CityHistory(AntiforgeryTokenSet tokens, LivingRules rules, CityWarehouseDay[] days, int page)
    {
        var names = rules.Catalog.ToDictionary(item => item.Id, item => item.Name);
        static string Units(long? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "—";
        static string Stock(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "—";
        var headers = string.Concat(CityDemandItems.Select(item =>
            $"""<th scope="colgroup" colspan="3">{ItemLabel(names, item)}</th>"""));
        var subheaders = string.Concat(Enumerable.Repeat(
            """<th scope="col">当日入库</th><th scope="col">当日出库</th><th scope="col">日末结余</th>""", CityDemandItems.Length));
        var rows = string.Concat(days.Take(CityWarehouseDays.PageSize).Select(day =>
        {
            static string Flows(long? received, long? issued, int? closing) =>
                $"<td>{Units(received)}</td><td>{Units(issued)}</td><td>{Stock(closing)}</td>";
            return $"""
                <tr><th scope="row">第 {day.Day + 1} 天</th><td>{day.Population}</td>
                {Flows(day.RationsReceived, day.RationsIssued, day.Rations)}
                {Flows(day.FineRationReceived, day.FineRationIssued, day.FineRation)}
                {Flows(day.ClothesReceived, day.ClothesIssued, day.Clothes)}
                {Flows(day.FineClothesReceived, day.FineClothesIssued, day.FineClothes)}
                {Flows(day.JewelryReceived, day.JewelryIssued, day.Jewelry)}
                {Flows(day.DecorationReceived, day.DecorationIssued, day.Decoration)}
                {Flows(day.FineFurnishingReceived, day.FineFurnishingIssued, day.FineFurnishing)}</tr>
                """;
        }));
        var newer = page > 1 ? $"<a class=\"button secondary\" href=\"/admin/city/history?page={page - 1}\">较新记录</a>" : "";
        var older = days.Length > CityWarehouseDays.PageSize
            ? $"<a class=\"button secondary\" href=\"/admin/city/history?page={page + 1}\">较早记录</a>" : "";
        var colspan = 2 + CityDemandItems.Length * 3;
        return AdminPage(tokens, $"""
            {Navigation("city-history", rules)}
            <section class="card">
              <div class="section-top"><h2>城市历史</h2><a class="button secondary" href="/admin/city">返回城市概况</a></div>
              <p class="hint">入库按实际买入量，出库按实际发放量；买入后立即发放的数量也计入两者。缺少完整日流水时显示「—」。</p>
              <div class="scroll" tabindex="0" role="region" aria-label="城市日末历史">
                <table><thead><tr><th scope="col" rowspan="2">游戏日</th><th scope="col" rowspan="2">居民数（人）</th>{headers}</tr>
                <tr>{subheaders}</tr></thead>
                <tbody>{(days.Length == 0 ? $"<tr><td colspan=\"{colspan}\">此页暂无城市历史记录。</td></tr>" : rows)}</tbody></table>
              </div>
              {(newer.Length + older.Length == 0 ? "" : $"<p class=\"actions\">{newer}{older}</p>")}
            </section>
            """, 200, "城市历史");
    }
}