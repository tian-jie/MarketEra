using MarketEra.Api.Data;
using MarketEra.Api.Services;
using MarketEra.Economy.Trading;
using Microsoft.AspNetCore.Antiforgery;

namespace MarketEra.Api.Admin;

internal static partial class EconomyAdminPages
{
    private static readonly (string Key, string Label)[] WorkChartSeries =
        [("grain", "采粮"), ("ration", "做口粮"), ("clothes", "做衣服"), ("other", "其他生产"), ("idle", "空闲")];

    internal static IResult Bots(AntiforgeryTokenSet tokens, BotWorkNow now)
    {
        var names = now.Rules.Catalog.ToDictionary(item => item.Id, item => item.Name);
        var busy = now.Bots.Count(bot => bot.Job is not null);
        var rows = string.Concat(now.Bots.Select(bot =>
        {
            var job = bot.Job;
            var work = job is null ? "空闲" : $"{ItemLabel(names, job.Item)} × {job.Quantity}";
            var started = job is null ? "—" : GameTime(job.StartedHour);
            var remaining = job is null ? "—" : $"{Math.Max(0, job.CompletesHour - now.Hour)} 小时";
            return $"<tr><th scope=\"row\">{bot.Index}</th><td>{work}</td><td>{ItemLabel(names, bot.Target)}</td>" +
                $"<td>{(bot.Funding ? "筹款中" : "—")}</td><td>{started}</td><td>{remaining}</td></tr>";
        }));
        return AdminPage(tokens, $"""
            {Navigation("bots", now.Rules)}
            <section class="card">
              <div class="section-top"><h2>当前工单</h2><a class="button secondary" href="/admin/bots">刷新现况</a></div>
              <p class="hint">{GameTime(now.Hour)} · {now.Bots.Length} 台 · {busy} 台忙碌 · {now.Bots.Length - busy} 台空闲</p>
              <div class="scroll" tabindex="0" role="region" aria-label="机器人当前工单">
                <table><thead><tr><th scope="col">机器人编号</th><th scope="col">当前工单及产量</th><th scope="col">生产目标</th><th scope="col">筹款</th><th scope="col">开工时间</th><th scope="col">剩余游戏时间</th></tr></thead>
                <tbody>{(now.Bots.Length == 0 ? """<tr><td colspan="6">暂无机器人。</td></tr>""" : rows)}</tbody></table>
              </div>
            </section>
            """, 200, "机器人现况");
    }

    internal static IResult BotHistory(AntiforgeryTokenSet tokens, LivingRules rules, BotWorkDay[] days, int page)
    {
        var names = rules.Catalog.ToDictionary(item => item.Id, item => item.Name);
        var visibleDays = days.Take(BotWorkDays.PageSize).ToArray();
        var rows = string.Concat(visibleDays.Select(day =>
        {
            var busy = day.WorkHours.Values.Sum();
            var total = busy + day.IdleHours;
            var rate = total == 0 ? "—" : FormattableString.Invariant($"{(decimal)busy / total:P1}");
            var work = string.Join("；", day.WorkHours.OrderByDescending(pair => pair.Value)
                .ThenBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{ItemLabel(names, pair.Key)} {pair.Value}"));
            return $"<tr><th scope=\"row\">第 {day.Day + 1} 天</th><td>{day.HoursObserved} / 24</td><td>{busy}</td>" +
                $"<td>{day.IdleHours}</td><td>{rate}</td><td>{(work.Length == 0 ? "无工单" : work)}</td></tr>";
        }));
        var newer = page > 1 ? $"<a class=\"button secondary\" href=\"/admin/bots/history?page={page - 1}\">较新记录</a>" : "";
        var older = days.Length > BotWorkDays.PageSize
            ? $"<a class=\"button secondary\" href=\"/admin/bots/history?page={page + 1}\">较早记录</a>" : "";
        return AdminPage(tokens, $"""
            {Navigation("bot-history", rules)}
            <section class="card">
              <h2>每日工作统计</h2>
              <p class="hint">每台机器人每经过 1 个游戏小时计 1 机器人工时，按该小时执行的工单归类；没有工单计为空闲。表格中的忙碌率只按已记录工时计算。旧版本的工时不回填。</p>
              {BotWorkChart(visibleDays)}
              <div class="scroll" tabindex="0" role="region" aria-label="机器人每日工作统计">
                <table><thead><tr><th scope="col">游戏日</th><th scope="col">已记录小时</th><th scope="col">忙碌工时</th><th scope="col">空闲工时</th><th scope="col">忙碌率</th><th scope="col">按生产商品统计工时</th></tr></thead>
                <tbody>{(days.Length == 0 ? """<tr><td colspan="6">此页暂无已记录的机器人工作。</td></tr>""" : rows)}</tbody></table>
              </div>
              {(newer.Length + older.Length == 0 ? "" : $"<p class=\"actions\">{newer}{older}</p>")}
            </section>
            """, 200, "机器人历史");
    }

    private static string BotWorkChart(BotWorkDay[] days)
    {
        if (days.Length == 0) return "";

        const int fullHeight = 100;
        const int hoursPerDay = 24;
        int[] ticks = [100, 75, 50, 25, 0];
        var chartDays = days.Reverse().Select(day =>
        {
            var grain = day.WorkHours.GetValueOrDefault("grain");
            var ration = day.WorkHours.GetValueOrDefault("ration");
            var clothes = day.WorkHours.GetValueOrDefault("clothes");
            var busy = day.WorkHours.Values.Sum();
            var total = busy + day.IdleHours;
            var capacity = day.HoursObserved == 0 ? 0 : (decimal)total * hoursPerDay / day.HoursObserved;
            return (Day: day, Total: total, Capacity: capacity,
                Hours: new[] { grain, ration, clothes, busy - grain - ration - clothes, day.IdleHours });
        }).ToArray();
        const int slot = 10;
        var width = chartDays.Length * slot;
        var barWidth = Math.Min(6m, width * .08m);
        var labelEvery = (chartDays.Length + 11) / 12;
        var compactLabelEvery = labelEvery * 2;

        static string Number(decimal value) => FormattableString.Invariant($"{value:0.###}");
        static decimal Percent(int value, decimal capacity) => capacity == 0 ? 0 : value * 100m / capacity;
        var grid = string.Concat(ticks.Select(tick =>
            $"""<path class="bot-chart-grid" vector-effect="non-scaling-stroke" d="M 0 {fullHeight - tick} H {width}"/>"""));
        var axis = string.Concat(ticks.Select(tick => $"<span>{tick}%</span>"));
        var dates = string.Concat(chartDays.Select((entry, index) =>
        {
            var partial = entry.Day.HoursObserved < hoursPerDay;
            var date = partial || index % labelEvery == 0 ? $"{entry.Day.Day + 1}{(partial ? "*" : "")}" : "";
            var compact = !partial && index % compactLabelEvery != 0 ? " class=\"bot-chart-sparse\"" : "";
            return $"<span{compact}>{date}</span>";
        }));
        var bars = string.Concat(chartDays.Select((entry, index) =>
        {
            var x = Number(slot * (index + .5m) - barWidth / 2);
            var cumulative = 0;
            return string.Concat(WorkChartSeries.Select((series, seriesIndex) =>
            {
                var previous = Percent(cumulative, entry.Capacity);
                cumulative += entry.Hours[seriesIndex];
                var current = Percent(cumulative, entry.Capacity);
                return previous == current ? "" : $"""<rect class="bot-chart-{series.Key}" x="{x}" y="{Number(fullHeight - current)}" width="{Number(barWidth)}" height="{Number(current - previous)}"/>""";
            }));
        }));
        var tooltips = string.Concat(chartDays.Select((entry, index) =>
        {
            var (day, total, capacity, hours) = entry;
            var tooltipId = $"bot-chart-day-{day.Day}";
            var align = index >= chartDays.Length / 2 ? " bot-chart-point-end" : "";
            var breakdown = string.Concat(WorkChartSeries.Select((series, i) =>
                FormattableString.Invariant($"""
                    <dt><span class="bot-chart-{series.Key}" aria-hidden="true"></span>{series.Label}</dt><dd><strong>{Percent(hours[i], capacity):0.##}%</strong> <small>{hours[i]} 工时</small></dd>
                    """)));
            return $"""
                <div class="bot-chart-point{align}">
                  <button type="button" class="bot-chart-hit" aria-label="第 {day.Day + 1} 天的工时占比" aria-describedby="{tooltipId}"></button>
                  <div class="bot-chart-tooltip" id="{tooltipId}" role="tooltip">
                    <strong>第 {day.Day + 1} 天</strong><small>记录 {day.HoursObserved}/{hoursPerDay} 小时，共 {total}/{Number(capacity)} 工时</small>
                    <dl>{breakdown}</dl>
                  </div>
                </div>
                """;
        }));
        var legend = string.Concat(WorkChartSeries.Select(series =>
            $"""<li><span class="bot-chart-{series.Key}" aria-hidden="true"></span>{series.Label}</li>"""));
        return $"""
            <figure class="bot-chart">
              <figcaption><strong>每日机器人工时占比</strong> <span class="hint">悬停或聚焦柱子查看明细。100% = 当日记录的平均机器人数量 × 24 小时。* 未记录满一天，未记录时段留白，不计为空闲。</span></figcaption>
              <ul class="bot-chart-legend" aria-label="图例">{legend}</ul>
              <div class="bot-chart-plot">
                <div class="bot-chart-y" aria-hidden="true">{axis}</div>
                <svg viewBox="0 0 {width} {fullHeight}" preserveAspectRatio="none" role="img" aria-labelledby="bot-chart-title bot-chart-description">
                  <title id="bot-chart-title">每日机器人工时占比</title>
                  <desc id="bot-chart-description">按游戏日显示各类工作和空闲占全天工时的百分比。全天工时按该日实际记录的机器人数量计算。星号和留白表示记录不满一天。原始工时见下表。</desc>
                  {grid}{bars}
                </svg>
                <div class="bot-chart-interactions">{tooltips}</div>
                <div class="bot-chart-x" aria-hidden="true">{dates}</div>
                <span class="bot-chart-axis-title" aria-hidden="true">游戏日</span>
              </div>
            </figure>
            """;
    }

    private static string GameTime(long hour) => $"第 {hour / 24 + 1} 天 {hour % 24:00}:00";
    private static string ItemLabel(Dictionary<string, string> names, string? id) =>
        id is null ? "—" : Encode(names.GetValueOrDefault(id, id));
}
