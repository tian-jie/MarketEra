using MarketEra.Economy.Accounts;
using MarketEra.Economy.Scenario;
using MarketEra.Economy.State;

namespace MarketEra.Economy.Simulation;

public partial class EconomySimulation
{
    public WorldExportState ExportState()
    {
        EnsureInitialized();
        return new WorldExportState
        {
            Seed = _scenario.Seed,
            Parameters = _p,
            Categories = _scenario.Categories.ToList(),
            CurrentTick = _currentTick,
            LoanBookCash = _loanBook.Cash,
            OpeningCirculatingCash = _ledger.OpeningCirculatingCash,
            CumulativeMint = _ledger.CumulativeMint,
            CumulativeBurn = _ledger.CumulativeBurn,
            NpcBasePrices = new Dictionary<string, long>(_npcBasePrices),
            Players = _players.Values.Select(ExportPlayer).ToList(),
            Guilds = _guilds.Values.Select(g => new ExportedGuild
            {
                Id = g.Id,
                Name = g.Name,
                PoolCash = g.PoolCash,
                MemberIds = g.MemberIds.ToList(),
            }).ToList(),
            OpenOrders = _orderBook.Orders.Where(o => o.RemainingQuantity > 0).ToList(),
            NextOrderId = _orderBook.NextOrderId,
            NextArrivalSequence = _orderBook.NextArrivalSequence,
            PendingActionsByTick = _actionsByTick.ToDictionary(kv => kv.Key, kv => kv.Value.ToList()),
            RngState = _rng.ExportState(),
        };
    }

    public static EconomySimulation ImportState(WorldExportState state)
    {
        state.Parameters.Validate(state.Categories);
        var scenario = new ScenarioDefinition
        {
            Seed = state.Seed,
            Parameters = state.Parameters,
            Categories = state.Categories,
            Players = [],
            Schedule = [],
        };
        var sim = new EconomySimulation(scenario, liveWorld: true)
        {
            _initialized = true,
            _currentTick = state.CurrentTick,
            _rng = SeededRng.FromState(state.RngState),
        };

        foreach (var cat in state.Categories)
            sim._npcBasePrices[cat] = state.NpcBasePrices[cat];
        sim._loanBook.Initialize(0);
        sim._loanBook.RestoreCash(state.LoanBookCash);

        foreach (var ep in state.Players)
            sim._players[ep.Id] = ImportPlayer(ep);

        foreach (var eg in state.Guilds)
        {
            var g = new GuildAccount { Id = eg.Id, Name = eg.Name, PoolCash = eg.PoolCash };
            foreach (var m in eg.MemberIds)
                g.MemberIds.Add(m);
            sim._guilds[eg.Id] = g;
        }

        sim._orderBook.Restore(state.OpenOrders, state.NextOrderId, state.NextArrivalSequence);
        sim._actionsByTick.Clear();
        foreach (var (tick, actions) in state.PendingActionsByTick)
            sim._actionsByTick[tick] = actions.ToList();

        sim._ledger.SetOpeningCirculating(state.OpeningCirculatingCash);
        sim._ledger.RestoreCumulative(state.CumulativeMint, state.CumulativeBurn);

        return sim;
    }

    private static ExportedPlayer ExportPlayer(PlayerAccount p) => new()
    {
        Id = p.Id,
        Cash = p.Cash,
        OpeningDay = p.OpeningDay,
        InDistress = p.InDistress,
        InsuranceActive = p.InsuranceActive,
        CumulativeInsurancePremiumPaid = p.CumulativeInsurancePremiumPaid,
        CumulativeInsurancePayoutReceived = p.CumulativeInsurancePayoutReceived,
        LoanPrincipal = p.LoanPrincipal,
        UnpaidInterest = p.UnpaidInterest,
        GuildLoanPrincipal = p.GuildLoanPrincipal,
        UnpaidGuildInterest = p.UnpaidGuildInterest,
        DailyBankPrincipalFen = p.DailyBankPrincipalFen,
        VoluntaryInvestmentExposure = p.VoluntaryInvestmentExposure,
        Reputation = p.Reputation,
        GuildId = p.GuildId,
        Skills = new Accounts.SkillLevels
        {
            Commerce = p.Skills.Commerce,
            Negotiation = p.Skills.Negotiation,
            Craft = p.Skills.Craft,
            Finance = p.Skills.Finance,
            Management = p.Skills.Management,
        },
        Inventory = p.Inventory.Select(l => new InventoryLot
        {
            LotId = l.LotId,
            Category = l.Category,
            Quantity = l.Quantity,
            TotalCostFen = l.TotalCostFen,
            NpcDirectSaleMintedUnits = l.NpcDirectSaleMintedUnits,
        }).ToList(),
        AcceptedContracts = p.AcceptedContracts.ToList(),
        OverdueContracts = p.OverdueContracts.ToList(),
        CashLedger = p.CashLedger.ToList(),
    };

    private static PlayerAccount ImportPlayer(ExportedPlayer ep)
    {
        var player = new PlayerAccount
        {
            Id = ep.Id,
            Cash = ep.Cash,
            OpeningDay = ep.OpeningDay,
            InDistress = ep.InDistress,
            InsuranceActive = ep.InsuranceActive,
            CumulativeInsurancePremiumPaid = ep.CumulativeInsurancePremiumPaid,
            CumulativeInsurancePayoutReceived = ep.CumulativeInsurancePayoutReceived,
            LoanPrincipal = ep.LoanPrincipal,
            UnpaidInterest = ep.UnpaidInterest,
            GuildLoanPrincipal = ep.GuildLoanPrincipal,
            UnpaidGuildInterest = ep.UnpaidGuildInterest,
            DailyBankPrincipalFen = ep.DailyBankPrincipalFen,
            VoluntaryInvestmentExposure = ep.VoluntaryInvestmentExposure,
            Reputation = ep.Reputation,
            GuildId = ep.GuildId,
            Skills = ep.Skills,
        };
        foreach (var lot in ep.Inventory)
            player.Inventory.Add(lot);
        foreach (var c in ep.AcceptedContracts)
            player.AcceptedContracts.Add(c);
        foreach (var c in ep.OverdueContracts)
            player.OverdueContracts.Add(c);
        foreach (var line in ep.CashLedger)
            player.CashLedger.Add(line);
        return player;
    }
}