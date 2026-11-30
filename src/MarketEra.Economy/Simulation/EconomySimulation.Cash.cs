using MarketEra.Economy.Accounts;

namespace MarketEra.Economy.Simulation;

public partial class EconomySimulation
{
    private void MutateCash(PlayerAccount player, CashLedgerKind kind, long delta)
    {
        if (delta == 0) return;
        player.Cash += delta;
        player.CashLedger.Add(new PlayerCashLedgerLine
        {
            Tick = _currentTick,
            Kind = kind,
            AmountFen = delta,
        });
    }
}