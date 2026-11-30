namespace MarketEra.Economy.Accounts;

public sealed class LoanBook
{
    public long Cash { get; private set; }

    public void Initialize(long endowment)
    {
        if (endowment < 0)
            throw new ArgumentOutOfRangeException(nameof(endowment));
        Cash = endowment;
    }

    public bool TryDraw(long amount)
    {
        if (amount <= 0 || amount > Cash)
            return false;
        Cash -= amount;
        return true;
    }

    public void ReceiveRepayment(long amount)
    {
        if (amount < 0)
            throw new ArgumentOutOfRangeException(nameof(amount));
        Cash += amount;
    }

    public void RestoreCash(long cash)
    {
        if (cash < 0)
            throw new ArgumentOutOfRangeException(nameof(cash));
        Cash = cash;
    }
}