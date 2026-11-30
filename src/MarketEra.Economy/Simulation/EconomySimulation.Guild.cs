using MarketEra.Economy.Accounts;
using MarketEra.Economy.Scenario;

namespace MarketEra.Economy.Simulation;

public partial class EconomySimulation
{
    public GuildAccount CreateGuild(string guildId, string name, string founderPlayerId)
    {
        EnsureInitialized();
        if (_guilds.ContainsKey(guildId))
            throw new InvalidOperationException($"duplicate guild id {guildId}");
        if (!_players.TryGetValue(founderPlayerId, out var founder))
            throw new InvalidOperationException("founder not found");
        if (founder.GuildId != null)
            throw new InvalidOperationException("founder already in guild");

        var guild = new GuildAccount { Id = guildId, Name = name };
        guild.MemberIds.Add(founderPlayerId);
        founder.GuildId = guildId;
        _guilds[guildId] = guild;
        return guild;
    }

    public bool TryJoinGuild(string playerId, string guildId)
    {
        EnsureInitialized();
        if (!_players.TryGetValue(playerId, out var player))
            return false;
        if (player.GuildId != null)
            return false;
        if (!_guilds.TryGetValue(guildId, out var guild))
            return false;
        guild.MemberIds.Add(playerId);
        player.GuildId = guildId;
        return true;
    }

    private void TryGuildDonate(PlayerAccount player, GuildDonateAction action)
    {
        if (player.GuildId == null || !_guilds.TryGetValue(player.GuildId, out var guild))
        {
            _rejects.InsufficientCash++;
            return;
        }

        if (action.AmountFen <= 0 || player.Cash < action.AmountFen)
        {
            _rejects.InsufficientCash++;
            return;
        }

        MutateCash(player, CashLedgerKind.GuildDonate, -action.AmountFen);
        guild.PoolCash += action.AmountFen;
    }

    private void TryGuildBorrow(PlayerAccount player, GuildBorrowAction action)
    {
        if (player.GuildId == null || !_guilds.TryGetValue(player.GuildId, out var guild))
        {
            _rejects.InsufficientLoanBook++;
            return;
        }

        if (action.AmountFen <= 0)
            return;

        if (player.GuildLoanPrincipal + action.AmountFen > _p.LoanPrincipalCap)
        {
            _rejects.InsufficientLoanBook++;
            return;
        }

        if (guild.PoolCash < action.AmountFen)
        {
            _rejects.InsufficientLoanBook++;
            return;
        }

        guild.PoolCash -= action.AmountFen;
        MutateCash(player, CashLedgerKind.GuildBorrow, action.AmountFen);
        player.GuildLoanPrincipal += action.AmountFen;
    }

    private void TryGuildRepay(PlayerAccount player, GuildRepayAction action)
    {
        if (player.GuildId == null || !_guilds.TryGetValue(player.GuildId, out var guild))
        {
            _rejects.InsufficientCash++;
            return;
        }

        var principal = Math.Min(action.PrincipalAmountFen, player.GuildLoanPrincipal);
        var interest = Math.Min(action.InterestAmountFen, player.UnpaidGuildInterest);
        var total = principal + interest;
        if (total <= 0 || player.Cash < total)
        {
            _rejects.InsufficientCash++;
            return;
        }

        if (principal > 0)
        {
            MutateCash(player, CashLedgerKind.GuildPrincipalRepay, -principal);
            guild.PoolCash += principal;
            player.GuildLoanPrincipal -= principal;
        }

        if (interest > 0)
        {
            MutateCash(player, CashLedgerKind.GuildInterestPay, -interest);
            player.UnpaidGuildInterest -= interest;
            _ledger.RecordBurn(SinkFlow.LoanInterest, interest);
        }
    }

    private void SettleGuildInterest(PlayerAccount player)
    {
        var rateReduction = _p.LookupLevel(_p.LoanRateReductionBps, player.Skills.Finance);
        var dailyRateBps = Math.Max(0, _p.LoanInterestBpsPerDay - rateReduction);
        if (player.GuildLoanPrincipal <= 0 || dailyRateBps <= 0)
            return;

        var interestDue = MoneyMath.ApplyBps(player.GuildLoanPrincipal, dailyRateBps);
        if (interestDue <= 0)
            return;

        if (player.Cash >= interestDue)
        {
            MutateCash(player, CashLedgerKind.GuildInterestPay, -interestDue);
            _ledger.RecordBurn(SinkFlow.LoanInterest, interestDue);
        }
        else
            player.UnpaidGuildInterest += interestDue;
    }
}