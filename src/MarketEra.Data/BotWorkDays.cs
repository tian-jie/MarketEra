using System.Text.Json;
using MarketEra.Economy.Trading;
using Microsoft.EntityFrameworkCore;

namespace MarketEra.Api.Data;

public static class BotWorkDays
{
    public const int PageSize = 30;

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<BotWorkDayRow>(entity =>
        {
            entity.ToTable("trading_bot_work_days");
            entity.HasKey(row => row.Day);
            entity.Property(row => row.Day).ValueGeneratedNever();
        });
    }

    internal static async Task RecordHourAsync(WorldDbContext db, long hour, LivingAccountSnapshot[] bots)
    {
        var day = hour / 24;
        var row = await db.Set<BotWorkDayRow>().FindAsync(day);
        if (row is null)
        {
            row = new() { Day = day, WorkHours = "{}" };
            db.Add(row);
        }

        var work = ReadWorkHours(row);
        foreach (var bot in bots)
        {
            if (bot.Dormant) continue;
            if (bot.Job is { } job) work[job.Item] = work.GetValueOrDefault(job.Item) + 1;
            else row.IdleHours++;
        }
        row.WorkHours = JsonSerializer.Serialize(work);
        row.HoursObserved++;
    }

    internal static async Task<BotWorkDay[]> ReadPageAsync(WorldDbContext db, int page)
    {
        var rows = await db.Set<BotWorkDayRow>().AsNoTracking().OrderByDescending(row => row.Day)
            .Skip((page - 1) * PageSize).Take(PageSize + 1).ToArrayAsync();
        return rows.Select(row => new BotWorkDay(row.Day, row.HoursObserved, row.IdleHours, ReadWorkHours(row))).ToArray();
    }

    private static Dictionary<string, int> ReadWorkHours(BotWorkDayRow row) =>
        JsonSerializer.Deserialize<Dictionary<string, int>>(row.WorkHours)
        ?? throw new InvalidDataException($"Missing bot work totals for game day {row.Day + 1}.");

    private sealed class BotWorkDayRow
    {
        public long Day { get; init; }
        public int HoursObserved { get; set; }
        public int IdleHours { get; set; }
        public required string WorkHours { get; set; }
    }
}

public sealed record BotWorkDay(long Day, int HoursObserved, int IdleHours, Dictionary<string, int> WorkHours);
