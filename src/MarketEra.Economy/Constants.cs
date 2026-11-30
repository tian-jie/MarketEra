namespace MarketEra.Economy;

public static class Constants
{
    public const int TicksPerDay = 24;
    public const int Phase0Days = 7;
    public const int Phase0Ticks = Phase0Days * TicksPerDay;
    public const int BpsScale = 10_000;
    public const long LossDivisor = 1_000_000_000_000L;
    public const int MinorPerGold = 100;
    public const int MinPhase0Categories = 3;
}