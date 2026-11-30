namespace MarketEra.Economy.Ledger;

public sealed class FlowLedger
{
    public long OpeningCirculatingCash { get; private set; }
    public long CumulativeMint { get; private set; }
    public long CumulativeBurn { get; private set; }

    public Dictionary<FaucetFlow, long> DailyMint { get; } = new();
    public Dictionary<SinkFlow, long> DailyBurn { get; } = new();
    public Dictionary<FaucetFlow, long> CumulativeMintByFlow { get; } = new();
    public Dictionary<SinkFlow, long> CumulativeBurnByFlow { get; } = new();

    public void SetOpeningCirculating(long amount) => OpeningCirculatingCash = amount;

    public void RecordMint(FaucetFlow flow, long amount)
    {
        if (amount <= 0) return;
        CumulativeMint += amount;
        CumulativeMintByFlow[flow] = CumulativeMintByFlow.GetValueOrDefault(flow) + amount;
        DailyMint[flow] = DailyMint.GetValueOrDefault(flow) + amount;
    }

    public void RecordBurn(SinkFlow flow, long amount)
    {
        if (amount <= 0) return;
        CumulativeBurn += amount;
        CumulativeBurnByFlow[flow] = CumulativeBurnByFlow.GetValueOrDefault(flow) + amount;
        DailyBurn[flow] = DailyBurn.GetValueOrDefault(flow) + amount;
    }

    public long ExpectedCirculating() =>
        OpeningCirculatingCash + CumulativeMint - CumulativeBurn;

    public void ResetDaily()
    {
        DailyMint.Clear();
        DailyBurn.Clear();
    }

    public void RestoreCumulative(long cumulativeMint, long cumulativeBurn)
    {
        CumulativeMint = cumulativeMint;
        CumulativeBurn = cumulativeBurn;
    }
}