namespace MarketEra.Economy;

public static class MoneyMath
{
    public static long FloorDivide(Int128 numerator, long divisor)
    {
        if (divisor == 0)
            throw new DivideByZeroException();
        var q = numerator / divisor;
        return (long)q;
    }

    public static long ApplyBps(long amount, int bps)
    {
        return FloorDivide((Int128)amount * bps, Constants.BpsScale);
    }

    public static int ClampMitigation(int bps, int mitigationCapBps)
    {
        if (bps < 0) return 0;
        if (bps > mitigationCapBps) return mitigationCapBps;
        return bps;
    }

    public static long ComputeFormulaLoss(long exposure, int probabilityBps, int abilityBps, int hedgeBps, int mitigationCapBps)
    {
        if (exposure <= 0 || probabilityBps <= 0)
            return 0;

        var ability = ClampMitigation(abilityBps, mitigationCapBps);
        var hedge = ClampMitigation(hedgeBps, mitigationCapBps);
        var factorA = Constants.BpsScale - ability;
        var factorH = Constants.BpsScale - hedge;

        var product = (Int128)exposure * probabilityBps * factorA * factorH;
        return FloorDivide(product, Constants.LossDivisor);
    }

    public static long CapLoss(long formulaLoss, long netWorth, int lossCapBps)
    {
        if (formulaLoss <= 0)
            return 0;
        if (netWorth < 0)
            netWorth = 0;
        var cap = ApplyBps(netWorth, lossCapBps);
        return Math.Min(formulaLoss, cap);
    }

    public static long TradeTax(long sellerNotional, int tradeTaxBps)
    {
        return ApplyBps(sellerNotional, tradeTaxBps);
    }

    public static long NpcBid(long basePrice, int spreadBps)
    {
        return FloorDivide((Int128)basePrice * (Constants.BpsScale - spreadBps), Constants.BpsScale);
    }

    public static long NpcAsk(long basePrice, int spreadBps)
    {
        return FloorDivide((Int128)basePrice * (Constants.BpsScale + spreadBps) + 9_999, Constants.BpsScale);
    }

    public static long DriftBase(long basePrice, int driftBpsPerDay, bool up)
    {
        if (up)
            return FloorDivide((Int128)basePrice * (Constants.BpsScale + driftBpsPerDay), Constants.BpsScale);
        return FloorDivide((Int128)basePrice * (Constants.BpsScale - driftBpsPerDay), Constants.BpsScale);
    }

    public static long HardBandLow(long basePrice, int bandLowBps)
    {
        return ApplyBps(basePrice, bandLowBps);
    }

    public static long HardBandHigh(long basePrice, int bandHighBps)
    {
        return ApplyBps(basePrice, bandHighBps);
    }

    public static long EffectiveNewbieProbability(int baseProbabilityBps, int newbieFactorBps)
    {
        return ApplyBps(baseProbabilityBps, newbieFactorBps);
    }

    public static long ProcessOutputQuantity(long inputQty, int outputPerInput, int processLossBps)
    {
        var gross = inputQty * outputPerInput;
        var retained = FloorDivide((Int128)gross * (Constants.BpsScale - processLossBps), Constants.BpsScale);
        return retained;
    }
}