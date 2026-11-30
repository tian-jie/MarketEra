namespace MarketEra.Economy.Tests;

public class MoneyMathTests
{
    [Fact]
    public void LossFormula_WorkedExample_Equals_1000()
    {
        var loss = MoneyMath.ComputeFormulaLoss(10_000, 1_000, 0, 0, 9_000);
        Assert.Equal(1_000, loss);
    }

    [Fact]
    public void LossFormula_WithMitigation_ReducesLoss()
    {
        var raw = MoneyMath.ComputeFormulaLoss(10_000, 1_000, 0, 0, 9_000);
        var mitigated = MoneyMath.ComputeFormulaLoss(10_000, 1_000, 500, 300, 9_000);
        Assert.Equal(1_000, raw);
        Assert.True(mitigated < raw);
        Assert.True(mitigated > 0);
    }

    [Fact]
    public void NpcAsk_Uses_CeilingStyleRounding()
    {
        var bid = MoneyMath.NpcBid(10_000, 200);
        var ask = MoneyMath.NpcAsk(10_000, 200);
        Assert.Equal(9_800, bid);
        Assert.Equal(10_200, ask);
        Assert.True(bid < ask);
    }
}