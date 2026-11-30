using MarketEra.Economy.Accounts;
using MarketEra.Economy.Ledger;
using MarketEra.Economy.Market;
using MarketEra.Economy.Scenario;

namespace MarketEra.Economy.Simulation;

public partial class EconomySimulation
{
    private readonly ScenarioDefinition _scenario;
    private readonly EconomyParameters _p;
    private readonly Dictionary<string, PlayerAccount> _players = new();
    private readonly LoanBook _loanBook = new();
    private readonly OrderBook _orderBook = new();
    private readonly FlowLedger _ledger = new();
    private readonly RejectCounters _rejects = new();
    private readonly TradeVolumeMetrics _volume = new();
    private readonly Dictionary<string, long> _npcBasePrices = new();
    private readonly List<DaySnapshot> _daySnapshots = [];
    private readonly Dictionary<int, List<ScheduledAction>> _actionsByTick = new();
    private readonly Dictionary<string, GuildAccount> _guilds = new(StringComparer.Ordinal);
    private readonly bool _liveWorld;
    private SeededRng _rng = null!;
    private int _currentTick;
    private bool _initialized;
    private DaySnapshot? _lastCompletedDay;

    public EconomySimulation(ScenarioDefinition scenario)
    {
        _scenario = scenario;
        _p = scenario.Parameters;
        _liveWorld = false;
    }

    private EconomySimulation(ScenarioDefinition scenario, bool liveWorld)
    {
        _scenario = scenario;
        _p = scenario.Parameters;
        _liveWorld = liveWorld;
    }

    public static EconomySimulation CreateLiveWorld(
        EconomyParameters parameters,
        IReadOnlyList<string> categories,
        long seed)
    {
        parameters.Validate(categories);
        var scenario = new ScenarioDefinition
        {
            Seed = seed,
            Parameters = parameters,
            Categories = categories.ToList(),
            Players = [],
            Schedule = [],
        };
        return new EconomySimulation(scenario, liveWorld: true);
    }

    public int CurrentTick => _currentTick;

    public int OpenTick => _currentTick + 1;

    public IReadOnlyList<string> Categories => _scenario.Categories;

    public EconomyParameters EconomyParameters => _p;

    public long ConservationDifference => CirculatingCash() - _ledger.ExpectedCirculating();

    public DaySnapshot? LastCompletedDayMetrics => _liveWorld ? _lastCompletedDay : _daySnapshots.Count > 0 ? _daySnapshots[^1] : null;

    public long GuildPoolCashTotal => _guilds.Values.Sum(g => g.PoolCash);

    public IReadOnlyDictionary<string, GuildAccount> Guilds => _guilds;

    public bool TryGetPlayer(string id, out PlayerAccount player) => _players.TryGetValue(id, out player!);

    public bool TryGetGuild(string guildId, out GuildAccount guild) => _guilds.TryGetValue(guildId, out guild!);

    public IReadOnlyList<PlayerAccount> AllPlayers => _players.Values.ToList();

    public NpcQuote GetNpcQuote(string category)
    {
        var basePrice = _npcBasePrices[category];
        return new NpcQuote
        {
            BaseFen = basePrice,
            BidFen = MoneyMath.NpcBid(basePrice, _p.NpcSpreadBps),
            AskFen = MoneyMath.NpcAsk(basePrice, _p.NpcSpreadBps),
        };
    }

    public IReadOnlyList<Order> GetRestingOrdersForRegion(string region) =>
        _orderBook.RestingOrdersForRegion(region);

    public RejectCounters RejectCountersSnapshot() => _rejects.Clone();

    public void AddPlayer(string id, long cashFen)
    {
        EnsureInitialized();
        if (_players.ContainsKey(id))
            throw new InvalidOperationException($"duplicate player id {id}");

        _players[id] = new PlayerAccount { Id = id, Cash = cashFen };
        RefreshOpeningCirculating();
    }

    public ActionSubmitResult Submit(ScheduledAction action)
    {
        EnsureInitialized();
        if (!_players.TryGetValue(action.PlayerId, out var player))
            return new ActionSubmitResult { Accepted = false, Reason = "invalid", CashFen = 0 };

        if (action is SetInstallmentAction setInst)
        {
            player.DailyBankPrincipalFen = Math.Max(0, setInst.DailyAmountFen);
            return new ActionSubmitResult { Accepted = true, CashFen = player.Cash };
        }

        if (action is PlaceOrderAction po)
        {
            var reason = ValidatePlaceOrder(player, po);
            if (reason != null)
                return new ActionSubmitResult { Accepted = false, Reason = reason, CashFen = player.Cash };
        }

        var openTick = OpenTick;
        if (!_actionsByTick.TryGetValue(openTick, out var list))
        {
            list = [];
            _actionsByTick[openTick] = list;
        }

        list.Add(action);
        return new ActionSubmitResult { Accepted = true, CashFen = player.Cash };
    }

    public AdvanceResult Advance(int ticks)
    {
        if (ticks is < 1 or > Constants.TicksPerDay)
            throw new ArgumentOutOfRangeException(nameof(ticks), "ticks must be 1..24");

        EnsureInitialized();
        for (var i = 0; i < ticks; i++)
        {
            _currentTick++;
            ProcessScheduledActions(_currentTick);
            MatchAtTick(_currentTick);
            BookTick();

            if (_currentTick % Constants.TicksPerDay == 0)
            {
                var day = _currentTick / Constants.TicksPerDay;
                SettleEndOfDay(day);
                var snap = BuildDaySnapshot(day);
                if (_liveWorld)
                    _lastCompletedDay = snap;
                else
                    _daySnapshots.Add(snap);

                _ledger.ResetDaily();
                _rejects.ResetDaily();
                _volume.ResetDaily();
            }
        }

        return new AdvanceResult
        {
            CurrentTick = _currentTick,
            ConservationDifference = ConservationDifference,
        };
    }

    private void RefreshOpeningCirculating() =>
        _ledger.SetOpeningCirculating(CirculatingCash() - _ledger.CumulativeMint + _ledger.CumulativeBurn);

    public SimulationResult Run()
    {
        EnsureInitialized();
        AdvanceThroughTick(Constants.Phase0Ticks);
        var (mintEx, burnEx) = ComputeTotalsExcludingDay1();
        var ratioOk = burnEx > 0 && mintEx * 10_000 / burnEx >= 11_000 && mintEx * 10_000 / burnEx <= 13_000;
        return new SimulationResult
        {
            Seed = _scenario.Seed,
            Days = _daySnapshots,
            MintExcludingDay1 = mintEx,
            BurnExcludingDay1 = burnEx,
            RatioWithinBand = ratioOk,
            FinalConservationDifference = CirculatingCash() - _ledger.ExpectedCirculating(),
        };
    }

    private void EnsureInitialized()
    {
        if (_initialized) return;
        _rng = new SeededRng(_scenario.Seed);
        InitializeWorld();
        _ledger.ResetDaily();
        _rejects.ResetDaily();
        _volume.ResetDaily();
        _initialized = true;
    }

    private void AdvanceThroughTick(int targetTick)
    {
        while (_currentTick < targetTick)
        {
            _currentTick++;
            ProcessScheduledActions(_currentTick);
            MatchAtTick(_currentTick);
            BookTick();

            if (_currentTick % Constants.TicksPerDay == 0)
            {
                var day = _currentTick / Constants.TicksPerDay;
                SettleEndOfDay(day);
                var snap = BuildDaySnapshot(day);
                _daySnapshots.Add(snap);
                _ledger.ResetDaily();
                _rejects.ResetDaily();
                _volume.ResetDaily();
            }
        }
    }

    private void InitializeWorld()
    {
        foreach (var cat in _scenario.Categories)
            _npcBasePrices[cat] = _p.NpcBasePrice[cat];

        _loanBook.Initialize(_p.LoanBookEndowment);

        if (!_liveWorld)
        {
            foreach (var def in _scenario.Players)
            {
                var player = new PlayerAccount
                {
                    Id = def.Id,
                    Cash = def.InitialCash,
                    OpeningDay = def.OpeningDay,
                    Skills = new Accounts.SkillLevels
                    {
                        Commerce = def.Skills.Commerce,
                        Negotiation = def.Skills.Negotiation,
                        Craft = def.Skills.Craft,
                        Finance = def.Skills.Finance,
                        Management = def.Skills.Management,
                    },
                };

                foreach (var (cat, qty) in def.InitialInventory)
                {
                    if (qty <= 0) continue;
                    player.Inventory.Add(new InventoryLot
                    {
                        LotId = $"{def.Id}-{cat}-init",
                        Category = cat,
                        Quantity = qty,
                        TotalCostFen = def.InitialInventoryCostPerUnit * qty,
                    });
                }

                _players[def.Id] = player;
            }

            foreach (var action in _scenario.Schedule)
            {
                if (!_actionsByTick.TryGetValue(action.Tick, out var list))
                {
                    list = [];
                    _actionsByTick[action.Tick] = list;
                }

                list.Add(action);
            }
        }

        _ledger.SetOpeningCirculating(CirculatingCash());
    }

    public long CirculatingCash()
    {
        var playerCash = _players.Values.Sum(p => p.Cash + p.VoluntaryInvestmentExposure);
        return playerCash + _loanBook.Cash + GuildPoolCashTotal;
    }

    private void ProcessScheduledActions(int tick)
    {
        if (!_actionsByTick.TryGetValue(tick, out var actions))
            return;

        foreach (var action in actions)
        {
            if (!_players.TryGetValue(action.PlayerId, out var player))
                continue;

            switch (action)
            {
                case PlaceOrderAction po:
                    TryPlaceOrder(player, po, tick);
                    break;
                case BuyFromNpcAction buy:
                    TryBuyFromNpc(player, buy);
                    break;
                case SellToNpcAction sell:
                    TrySellToNpc(player, sell);
                    break;
                case TrainSkillAction train:
                    TryTrainSkill(player, train);
                    break;
                case DrawLoanAction draw:
                    TryDrawLoan(player, draw);
                    break;
                case RepayLoanAction repay:
                    TryRepayLoan(player, repay);
                    break;
                case BuyInsuranceAction ins:
                    TryBuyInsurance(player, ins);
                    break;
                case CompleteNpcContractAction complete:
                    TryCompleteNpcContract(player, complete);
                    break;
                case AcceptNpcContractAction accept:
                    TryAcceptNpcContract(player, accept, tick);
                    break;
                case InvestAction invest:
                    TryInvest(player, invest);
                    break;
                case ProcessCraftAction craft:
                    TryProcessCraft(player, craft);
                    break;
                case SetInstallmentAction setInst:
                    player.DailyBankPrincipalFen = Math.Max(0, setInst.DailyAmountFen);
                    break;
                case GuildDonateAction donate:
                    TryGuildDonate(player, donate);
                    break;
                case GuildBorrowAction borrow:
                    TryGuildBorrow(player, borrow);
                    break;
                case GuildRepayAction grepay:
                    TryGuildRepay(player, grepay);
                    break;
            }
        }
    }

    private string? ValidatePlaceOrder(PlayerAccount player, PlaceOrderAction po)
    {
        if (player.InDistress && po.Side == OrderSide.Buy)
            return "distress";

        if (po.Quantity <= 0)
            return "invalid";

        var basePrice = _npcBasePrices[po.Category];
        var bandLow = MoneyMath.HardBandLow(basePrice, _p.BandLowBps);
        var bandHigh = MoneyMath.HardBandHigh(basePrice, _p.BandHighBps);

        var extra = _p.LookupLevel(_p.QuoteExtraBandBps, player.Skills.Negotiation);
        var personalLow = Math.Max(bandLow, MoneyMath.ApplyBps(basePrice, _p.BandLowBps - extra));
        var personalHigh = Math.Min(bandHigh, MoneyMath.ApplyBps(basePrice, _p.BandHighBps + extra));

        if (po.LimitPriceFen < personalLow || po.LimitPriceFen > personalHigh)
            return "band";

        if (po.Side == OrderSide.Buy)
        {
            var notional = po.LimitPriceFen * po.Quantity;
            if (player.Cash < notional)
                return "insufficientCash";
        }
        else if (player.CategoryQuantity(po.Category) < po.Quantity)
            return "insufficientCash";

        return null;
    }

    private void TryPlaceOrder(PlayerAccount player, PlaceOrderAction po, int tick)
    {
        var reason = ValidatePlaceOrder(player, po);
        if (reason != null)
        {
            switch (reason)
            {
                case "distress": _rejects.DistressBlocked++; break;
                case "invalid": _rejects.InvalidQuantity++; break;
                case "band": _rejects.Band++; break;
                case "insufficientCash": _rejects.InsufficientCash++; break;
            }

            return;
        }

        var region = string.IsNullOrEmpty(po.Region) ? "main" : po.Region;
        _orderBook.AddRestingOrder(player.Id, po.Side, po.Category, region, po.LimitPriceFen, po.Quantity, tick);
    }

    private void MatchAtTick(int tick)
    {
        foreach (var cat in _scenario.Categories)
        {
            MatchCategory(cat, "main");
            MatchCategory(cat, "east");
            MatchCategory(cat, "west");
        }

        _orderBook.RemoveFilledOrders();
        foreach (var cat in _scenario.Categories)
            TradeResidualWithNpc(cat);
    }

    private void MatchCategory(string category, string region)
    {
        var buys = _orderBook.BuysForCategory(category, region)
            .OrderByDescending(o => o.LimitPriceFen)
            .ThenBy(o => o.ArrivalSequence)
            .ToList();
        var sells = _orderBook.SellsForCategory(category, region)
            .OrderBy(o => o.LimitPriceFen)
            .ThenBy(o => o.ArrivalSequence)
            .ToList();

        while (buys.Count > 0 && sells.Count > 0)
        {
            var buy = buys[0];
            var sell = sells[0];
            if (buy.LimitPriceFen < sell.LimitPriceFen)
                break;

            if (buy.AccountId == sell.AccountId)
            {
                _rejects.SelfTrade++;
                if (buy.LimitPriceFen <= sell.LimitPriceFen)
                    sells.RemoveAt(0);
                else
                    buys.RemoveAt(0);
                continue;
            }

            var resting = buy.ArrivalSequence < sell.ArrivalSequence ? buy : sell;
            var price = resting.LimitPriceFen;
            var qty = Math.Min(buy.RemainingQuantity, sell.RemainingQuantity);

            var buyer = _players[buy.AccountId];
            var seller = _players[sell.AccountId];

            var maxBuyerQty = MaxTradableBuyQuantity(buyer, category, qty);
            var maxSellerQty = MaxTradableSellQuantity(seller, category, qty);
            qty = Math.Min(qty, Math.Min(maxBuyerQty, maxSellerQty));

            if (qty <= 0)
            {
                if (maxBuyerQty < buy.RemainingQuantity)
                {
                    _rejects.PositionCap++;
                    buy.RemainingQuantity = 0;
                    buys.RemoveAt(0);
                    continue;
                }
                if (maxSellerQty < sell.RemainingQuantity)
                {
                    sellerInventoryShort(sell, sells);
                    continue;
                }
            }

            ExecutePlayerTrade(buyer, seller, category, price, qty);

            buy.RemainingQuantity -= qty;
            sell.RemainingQuantity -= qty;
            if (buy.RemainingQuantity <= 0) buys.RemoveAt(0);
            if (sell.RemainingQuantity <= 0) sells.RemoveAt(0);
        }
    }

    private void sellerInventoryShort(Order sell, List<Order> sells)
    {
        sell.RemainingQuantity = 0;
        sells.RemoveAt(0);
    }

    private int MaxTradableBuyQuantity(PlayerAccount buyer, string category, int desired)
    {
        var current = buyer.CategoryQuantity(category);
        var room = _p.CategoryPositionCap - current;
        if (room <= 0) return 0;
        return (int)Math.Min(room, desired);
    }

    private int MaxTradableSellQuantity(PlayerAccount seller, string category, int desired)
    {
        var have = seller.CategoryQuantity(category);
        return Math.Min(have, desired);
    }

    private void ExecutePlayerTrade(PlayerAccount buyer, PlayerAccount seller, string category, long priceFen, int qty)
    {
        var notional = priceFen * qty;
        var tax = MoneyMath.TradeTax(notional, _p.TradeTaxBps);
        var sellerProceeds = notional - tax;

        if (buyer.Cash < notional)
        {
            _rejects.InsufficientCash++;
            return;
        }

        MutateCash(buyer, CashLedgerKind.PlayerTrade, -notional);
        MutateCash(seller, CashLedgerKind.PlayerTrade, sellerProceeds);

        TransferInventory(seller, buyer, category, qty, notional);

        if (tax > 0)
            _ledger.RecordBurn(SinkFlow.TradeTax, tax);

        buyer.AdjustReputation(qty);
        seller.AdjustReputation(qty);
        _volume.PlayerPlayerQuantity += qty;
        _volume.RecordTrade(category, priceFen, qty);
    }

    private void TransferInventory(PlayerAccount seller, PlayerAccount buyer, string category, int qty, long costFen)
    {
        var remaining = qty;
        long costAllocated = 0;
        foreach (var lot in seller.Inventory.Where(l => l.Category == category && l.Quantity > 0).ToList())
        {
            var take = Math.Min(remaining, lot.Quantity);
            var lotCost = take * lot.UnitCostFen;
            lot.Quantity -= take;
            lot.TotalCostFen -= lotCost;
            remaining -= take;
            costAllocated += lotCost;

            var buyerLot = buyer.Inventory.FirstOrDefault(l => l.Category == category && l.LotId == lot.LotId);
            if (buyerLot == null)
            {
                buyer.Inventory.Add(new InventoryLot
                {
                    LotId = lot.LotId,
                    Category = category,
                    Quantity = take,
                    TotalCostFen = lotCost,
                    NpcDirectSaleMintedUnits = lot.NpcDirectSaleMintedUnits,
                });
            }
            else
            {
                buyerLot.Quantity += take;
                buyerLot.TotalCostFen += lotCost;
            }

            if (remaining <= 0) break;
        }

        if (costAllocated == 0)
        {
            buyer.Inventory.Add(new InventoryLot
            {
                LotId = $"{buyer.Id}-{category}-{Guid.NewGuid():N}",
                Category = category,
                Quantity = qty,
                TotalCostFen = costFen,
            });
        }
    }

    private void TradeResidualWithNpc(string category)
    {
        var basePrice = _npcBasePrices[category];
        var npcBid = MoneyMath.NpcBid(basePrice, _p.NpcSpreadBps);
        var npcAsk = MoneyMath.NpcAsk(basePrice, _p.NpcSpreadBps);

        foreach (var sell in _orderBook.SellsForCategory(category).Where(o => o.LimitPriceFen <= npcBid).ToList())
        {
            var qty = sell.RemainingQuantity;
            var seller = _players[sell.AccountId];
            qty = Math.Min(qty, seller.CategoryQuantity(category));
            if (qty <= 0) continue;

            var mint = npcBid * qty;
            _ledger.RecordMint(FaucetFlow.SellToNpc, mint);
            var tax = MoneyMath.TradeTax(mint, _p.TradeTaxBps);
            if (tax > 0)
                _ledger.RecordBurn(SinkFlow.TradeTax, tax);

            MutateCash(seller, CashLedgerKind.SellToNpc, mint - tax);
            MarkNpcSaleMint(seller, category, qty);
            RemoveInventory(seller, category, qty);

            sell.RemainingQuantity -= qty;
            _volume.PlayerNpcQuantity += qty;
            _volume.RecordTrade(category, npcBid, qty);
        }

        foreach (var buy in _orderBook.BuysForCategory(category).Where(o => o.LimitPriceFen >= npcAsk).ToList())
        {
            var buyer = _players[buy.AccountId];
            if (buyer.InDistress)
            {
                _rejects.DistressBlocked++;
                continue;
            }

            var room = _p.CategoryPositionCap - buyer.CategoryQuantity(category);
            var qty = Math.Min(buy.RemainingQuantity, room);
            if (qty <= 0)
            {
                _rejects.PositionCap++;
                continue;
            }

            var cost = npcAsk * qty;
            if (buyer.Cash < cost)
            {
                _rejects.InsufficientCash++;
                continue;
            }

            MutateCash(buyer, CashLedgerKind.BuyFromNpc, -cost);
            _ledger.RecordBurn(SinkFlow.BuyFromNpc, cost);
            buyer.Inventory.Add(new InventoryLot
            {
                LotId = $"{buyer.Id}-{category}-npc-{Guid.NewGuid():N}",
                Category = category,
                Quantity = qty,
                TotalCostFen = cost,
            });

            buy.RemainingQuantity -= qty;
            _volume.PlayerNpcQuantity += qty;
            _volume.RecordTrade(category, npcAsk, qty);
        }
    }

    private void MarkNpcSaleMint(PlayerAccount seller, string category, int qty)
    {
        var remaining = qty;
        foreach (var lot in seller.Inventory.Where(l => l.Category == category && l.Quantity > 0))
        {
            var take = Math.Min(remaining, lot.Quantity);
            lot.NpcDirectSaleMintedUnits = Math.Min(lot.Quantity, lot.NpcDirectSaleMintedUnits + take);
            remaining -= take;
            if (remaining <= 0) break;
        }
    }

    private void RemoveInventory(PlayerAccount player, string category, int qty)
    {
        var remaining = qty;
        foreach (var lot in player.Inventory.Where(l => l.Category == category && l.Quantity > 0).ToList())
        {
            var take = Math.Min(remaining, lot.Quantity);
            var lotCost = take * lot.UnitCostFen;
            lot.Quantity -= take;
            lot.TotalCostFen -= lotCost;
            lot.NpcDirectSaleMintedUnits = Math.Max(0, lot.NpcDirectSaleMintedUnits - take);
            remaining -= take;
        }
    }

    private void TryBuyFromNpc(PlayerAccount player, BuyFromNpcAction action)
    {
        if (player.InDistress)
        {
            _rejects.DistressBlocked++;
            return;
        }

        var basePrice = _npcBasePrices[action.Category];
        var ask = MoneyMath.NpcAsk(basePrice, _p.NpcSpreadBps);
        var cost = ask * action.Quantity;
        if (player.Cash < cost)
        {
            _rejects.InsufficientCash++;
            return;
        }

        if (player.CategoryQuantity(action.Category) + action.Quantity > _p.CategoryPositionCap)
        {
            _rejects.PositionCap++;
            return;
        }

        MutateCash(player, CashLedgerKind.BuyFromNpc, -cost);
        _ledger.RecordBurn(SinkFlow.BuyFromNpc, cost);
        player.Inventory.Add(new InventoryLot
        {
            LotId = $"{player.Id}-{action.Category}-npc",
            Category = action.Category,
            Quantity = action.Quantity,
            TotalCostFen = cost,
        });
        _volume.PlayerNpcQuantity += action.Quantity;
        _volume.RecordTrade(action.Category, ask, action.Quantity);
    }

    private void TrySellToNpc(PlayerAccount player, SellToNpcAction action)
    {
        if (player.CategoryQuantity(action.Category) < action.Quantity)
        {
            _rejects.InsufficientCash++;
            return;
        }

        var basePrice = _npcBasePrices[action.Category];
        var bid = MoneyMath.NpcBid(basePrice, _p.NpcSpreadBps);
        var mint = bid * action.Quantity;
        _ledger.RecordMint(FaucetFlow.SellToNpc, mint);
        var tax = MoneyMath.TradeTax(mint, _p.TradeTaxBps);
        if (tax > 0)
            _ledger.RecordBurn(SinkFlow.TradeTax, tax);
        MutateCash(player, CashLedgerKind.SellToNpc, mint - tax);

        if (!string.IsNullOrEmpty(action.LotId))
        {
            var lot = player.Inventory.FirstOrDefault(l => l.LotId == action.LotId);
            if (lot != null && lot.Quantity >= action.Quantity)
                lot.NpcDirectSaleMintedUnits += action.Quantity;
        }
        else
        {
            MarkNpcSaleMint(player, action.Category, action.Quantity);
        }

        RemoveInventory(player, action.Category, action.Quantity);
        _volume.PlayerNpcQuantity += action.Quantity;
        _volume.RecordTrade(action.Category, bid, action.Quantity);
    }

    private void TryTrainSkill(PlayerAccount player, TrainSkillAction action)
    {
        var current = player.Skills.Get(action.Skill);
        if (action.DestinationLevel <= current)
            return;
        var cost = _p.SkillTrainCostForLevel(action.DestinationLevel);
        if (player.Cash < cost)
        {
            _rejects.InsufficientCash++;
            return;
        }

        MutateCash(player, CashLedgerKind.SkillTraining, -cost);
        _ledger.RecordBurn(SinkFlow.SkillTraining, cost);
        player.Skills.Set(action.Skill, action.DestinationLevel);
    }

    private void TryDrawLoan(PlayerAccount player, DrawLoanAction action)
    {
        if (player.LoanPrincipal + action.Amount > _p.LoanPrincipalCap)
        {
            _rejects.InsufficientLoanBook++;
            return;
        }

        if (!_loanBook.TryDraw(action.Amount))
        {
            _rejects.InsufficientLoanBook++;
            return;
        }

        MutateCash(player, CashLedgerKind.BankLoanDraw, action.Amount);
        player.LoanPrincipal += action.Amount;
    }

    private void TryRepayLoan(PlayerAccount player, RepayLoanAction action)
    {
        var principal = Math.Min(action.PrincipalAmount, player.LoanPrincipal);
        var interest = Math.Min(action.InterestAmount, player.UnpaidInterest);
        var total = principal + interest;
        if (player.Cash < total)
        {
            _rejects.InsufficientCash++;
            return;
        }

        if (principal > 0)
            MutateCash(player, CashLedgerKind.BankLoanRepay, -principal);
        if (interest > 0)
            MutateCash(player, CashLedgerKind.LoanInterest, -interest);
        player.LoanPrincipal -= principal;
        player.UnpaidInterest -= interest;
        if (interest > 0)
            _ledger.RecordBurn(SinkFlow.LoanInterest, interest);
        _loanBook.ReceiveRepayment(principal);
    }

    private void TryBuyInsurance(PlayerAccount player, BuyInsuranceAction action)
    {
        var premium = _p.InsurancePremium;
        if (player.Cash < premium)
        {
            _rejects.InsufficientCash++;
            return;
        }

        MutateCash(player, CashLedgerKind.InsurancePremium, -premium);
        _ledger.RecordBurn(SinkFlow.InsurancePremium, premium);
        player.CumulativeInsurancePremiumPaid += premium;
        player.InsuranceActive = true;
    }

    private long NpcContractPayoutFen(string category, int quantity)
    {
        if (_p.NpcContractMarginBps <= 0)
        {
            _rejects.InsufficientCash++;
            return 0;
        }

        var basePrice = _npcBasePrices[category];
        var ask = MoneyMath.NpcAsk(basePrice, _p.NpcSpreadBps);
        return MoneyMath.FloorDivide(
            (Int128)ask * quantity * (Constants.BpsScale + _p.NpcContractMarginBps),
            Constants.BpsScale);
    }

    private void TryCompleteNpcContract(PlayerAccount player, CompleteNpcContractAction action)
    {
        if (player.CategoryQuantity(action.Category) < action.Quantity)
        {
            _rejects.InsufficientCash++;
            return;
        }

        var lots = player.Inventory
            .Where(l => l.Category == action.Category && l.Quantity > 0)
            .ToList();

        var alreadyMintedQty = 0;
        var remaining = action.Quantity;
        foreach (var lot in lots)
        {
            if (remaining <= 0) break;
            var take = Math.Min(remaining, lot.Quantity);
            var freshInLot = Math.Max(0, lot.Quantity - lot.NpcDirectSaleMintedUnits);
            alreadyMintedQty += take - Math.Min(take, freshInLot);
            remaining -= take;
        }

        var freshQty = action.Quantity - alreadyMintedQty;
        var payout = action.PayoutUsesAskMargin
            ? NpcContractPayoutFen(action.Category, action.Quantity)
            : action.PayoutFen;
        if (freshQty > 0)
        {
            var mintAmount = payout * freshQty / action.Quantity;
            _ledger.RecordMint(FaucetFlow.NpcOrderCompletion, mintAmount);
            MutateCash(player, CashLedgerKind.NpcContract, mintAmount);
        }

        RemoveInventory(player, action.Category, action.Quantity);
        player.AdjustReputation(action.Quantity);
        player.AcceptedContracts.RemoveAll(c => c.Category == action.Category);
    }

    private void TryAcceptNpcContract(PlayerAccount player, AcceptNpcContractAction action, int tick)
    {
        if (player.InDistress)
        {
            _rejects.DistressBlocked++;
            return;
        }

        var margin = _p.OrderMargin;
        if (player.Cash < margin)
        {
            _rejects.InsufficientCash++;
            return;
        }

        player.AcceptedContracts.Add(new AcceptedNpcContract
        {
            Category = action.Category,
            Quantity = action.Quantity,
            PayoutFen = action.ContractCostFen,
            DueTick = action.DueTick > 0 ? action.DueTick : tick + Constants.TicksPerDay,
            MarginHeld = margin,
        });
    }

    private void TryInvest(PlayerAccount player, InvestAction action)
    {
        if (player.InDistress)
        {
            _rejects.DistressBlocked++;
            return;
        }

        if (player.Cash < action.PrincipalFen)
        {
            _rejects.InsufficientCash++;
            return;
        }

        MutateCash(player, CashLedgerKind.Investment, -action.PrincipalFen);
        player.VoluntaryInvestmentExposure += action.PrincipalFen;
    }

    private void TryProcessCraft(PlayerAccount player, ProcessCraftAction action)
    {
        var recipe = _p.ProcessingRecipe;
        if (recipe == null) return;

        var lossBps = _p.LookupLevel(_p.ProcessLossBps, player.Skills.Craft);

        for (var i = 0; i < action.Runs; i++)
        {
            var inputNeeded = recipe.InputQuantity;
            if (player.CategoryQuantity(recipe.InputCategory) < inputNeeded)
                break;

            RemoveInventory(player, recipe.InputCategory, inputNeeded);
            var outputQtyLong = MoneyMath.ProcessOutputQuantity(1, recipe.OutputPerInput * inputNeeded, lossBps);
            if (outputQtyLong <= 0) continue;
            var outputQty = (int)outputQtyLong;

            if (player.CategoryQuantity(recipe.OutputCategory) + outputQty > _p.CategoryPositionCap)
            {
                _rejects.PositionCap++;
                break;
            }

            player.Inventory.Add(new InventoryLot
            {
                LotId = $"{player.Id}-{recipe.OutputCategory}-craft",
                Category = recipe.OutputCategory,
                Quantity = outputQty,
                TotalCostFen = 0,
            });
        }
    }

    private void SettleEndOfDay(int day)
    {
        foreach (var player in _players.Values)
        {
            var failedRent = false;
            if (_p.RentPerDay > 0)
            {
                if (player.Cash >= _p.RentPerDay)
                {
                    MutateCash(player, CashLedgerKind.Rent, -_p.RentPerDay);
                    _ledger.RecordBurn(SinkFlow.Rent, _p.RentPerDay);
                }
                else
                    failedRent = true;
            }

            var rateReduction = _p.LookupLevel(_p.LoanRateReductionBps, player.Skills.Finance);
            var dailyRateBps = Math.Max(0, _p.LoanInterestBpsPerDay - rateReduction);
            if (player.LoanPrincipal > 0 && dailyRateBps > 0)
            {
                var interestDue = MoneyMath.ApplyBps(player.LoanPrincipal, dailyRateBps);
                if (interestDue > 0)
                {
                    if (player.Cash >= interestDue)
                    {
                        MutateCash(player, CashLedgerKind.LoanInterest, -interestDue);
                        _ledger.RecordBurn(SinkFlow.LoanInterest, interestDue);
                    }
                    else
                        player.UnpaidInterest += interestDue;
                }
            }

            SettleGuildInterest(player);

            if (player.DailyBankPrincipalFen > 0 && player.LoanPrincipal > 0 && player.Cash > 0)
            {
                var installment = Math.Min(player.DailyBankPrincipalFen,
                    Math.Min(player.LoanPrincipal, player.Cash));
                if (installment > 0)
                {
                    MutateCash(player, CashLedgerKind.BankInstallment, -installment);
                    player.LoanPrincipal -= installment;
                    _loanBook.ReceiveRepayment(installment);
                }
            }

            var failedInterestPayment = player.UnpaidInterest > 0 || player.UnpaidGuildInterest > 0;
            player.InDistress = player.Cash == 0 && (failedRent || failedInterestPayment);
        }

        foreach (var player in _players.Values)
            RunDailyRisk(player, day);

        CheckOverdueContracts(_currentTick);

        var driftIndex = day - 1;
        if (driftIndex >= 0 && driftIndex < _p.NpcDriftDirections.Length)
        {
            var direction = _p.NpcDriftDirections[driftIndex];
            var up = direction >= 0;
            foreach (var cat in _scenario.Categories)
            {
                _npcBasePrices[cat] = MoneyMath.DriftBase(_npcBasePrices[cat], _p.NpcDriftBpsPerDay, up);
            }
        }
    }

    private void CheckOverdueContracts(int tick)
    {
        foreach (var player in _players.Values)
        {
            foreach (var contract in player.AcceptedContracts.ToList())
            {
                if (contract.DueTick < tick)
                {
                    player.OverdueContracts.Add(new PendingOrderDefault
                    {
                        Category = contract.Category,
                        ExposureFen = contract.MarginHeld + contract.PayoutFen / 2,
                    });
                }
            }
        }
    }

    private void RunDailyRisk(PlayerAccount player, int day)
    {
        var dayIndex = day - player.OpeningDay + 1;
        var newbie = dayIndex <= _p.NewbieDays;

        var exposures = new (RiskEventType Type, long Exposure)[]
        {
            (RiskEventType.InventoryMarkdown, player.InventoryCostTotal()),
            (RiskEventType.OrderDefault, player.OverdueContracts.Sum(c => c.ExposureFen)),
            (RiskEventType.InvestmentLoss, player.VoluntaryInvestmentExposure),
        };

        foreach (var (type, exposure) in exposures)
        {
            if (exposure <= 0) continue;

            var baseProb = type switch
            {
                RiskEventType.InventoryMarkdown => _p.InventoryRisk.ProbabilityForExposure(exposure),
                RiskEventType.OrderDefault => _p.OrderDefaultRisk.ProbabilityForExposure(exposure),
                RiskEventType.InvestmentLoss => _p.InvestmentRisk.ProbabilityForExposure(exposure),
                _ => 0,
            };

            if (baseProb <= 0) continue;

            var prob = newbie
                ? (int)MoneyMath.EffectiveNewbieProbability(baseProb, _p.NewbieProbabilityFactorBps)
                : baseProb;

            if (!_rng.RollBps(prob))
                continue;

            var ability = AbilityMitigation(player);
            var hedge = ComputeHedgeBps(player, type);
            var formula = MoneyMath.ComputeFormulaLoss(exposure, prob, ability, hedge, _p.MitigationCapBps);
            var actual = MoneyMath.CapLoss(formula, player.NetWorth(), _p.LossCapBps);
            if (actual <= 0) continue;

            actual = ApplyLoss(player, actual, type);
            break;
        }
    }

    private int AbilityMitigation(PlayerAccount player)
    {
        var finance = _p.LookupLevel(_p.FinanceMitigationBps, player.Skills.Finance);
        var management = _p.LookupLevel(_p.ManagementMitigationBps, player.Skills.Management);
        return Math.Min(finance + management, _p.MitigationCapBps);
    }

    private int ComputeHedgeBps(PlayerAccount player, RiskEventType type)
    {
        var hedge = 0;
        if (player.InsuranceActive)
        {
            var key = char.ToLowerInvariant(type.ToString()[0]) + type.ToString()[1..];
            if (_p.InsuranceHedgeBps.TryGetValue(key, out var insBps))
                hedge += insBps;
        }

        if (player.Cash > _p.ReserveThreshold)
            hedge += _p.ReserveHedgeBps;

        if (player.DistinctInventoryCategories() >= _p.DiversifyMinCategories)
            hedge += _p.DiversifyHedgeBps;

        return MoneyMath.ClampMitigation(hedge, _p.MitigationCapBps);
    }

    private long ApplyLoss(PlayerAccount player, long actual, RiskEventType type)
    {
        var maxPayout = player.InsuranceActive
            ? player.CumulativeInsurancePremiumPaid - player.CumulativeInsurancePayoutReceived
            : 0;
        var payout = Math.Min(actual, maxPayout);

        long circulatingLoss = 0;

        if (type == RiskEventType.InventoryMarkdown)
        {
            var remaining = actual;
            foreach (var lot in player.Inventory.ToList())
            {
                if (remaining <= 0) break;
                var cut = Math.Min(remaining, lot.TotalCostFen);
                lot.TotalCostFen -= cut;
                remaining -= cut;
            }
        }
        else if (type == RiskEventType.InvestmentLoss)
        {
            var uninsuredDestroyed = Math.Max(0, actual - payout);
            var fromExposure = Math.Min(uninsuredDestroyed, player.VoluntaryInvestmentExposure);
            player.VoluntaryInvestmentExposure -= fromExposure;
            circulatingLoss = fromExposure;

            var cashLoss = Math.Max(0, uninsuredDestroyed - fromExposure);
            if (cashLoss > 0)
            {
                var taken = Math.Min(player.Cash, cashLoss);
                MutateCash(player, CashLedgerKind.UninsuredRiskLoss, -taken);
                circulatingLoss += taken;
            }
        }
        else
        {
            var fromCash = Math.Min(player.Cash, actual);
            if (fromCash > 0)
            {
                MutateCash(player, CashLedgerKind.UninsuredRiskLoss, -fromCash);
                circulatingLoss = fromCash;
            }

            if (type == RiskEventType.OrderDefault)
                player.AdjustReputation(-5);
        }

        var uninsuredCirculating = Math.Max(0, circulatingLoss);
        if (uninsuredCirculating > 0)
            _ledger.RecordBurn(SinkFlow.UninsuredRiskLoss, uninsuredCirculating);

        if (payout > 0)
        {
            MutateCash(player, CashLedgerKind.InsurancePayout, payout);
            player.CumulativeInsurancePayoutReceived += payout;
            _ledger.RecordMint(FaucetFlow.InsurancePayout, payout);
        }

        return actual;
    }

    private void BookTick()
    {
        _ = CirculatingCash();
    }

    private DaySnapshot BuildDaySnapshot(int day)
    {
        var circulating = CirculatingCash();
        var conservation = circulating - _ledger.ExpectedCirculating();
        var playerCash = _players.Values.Sum(p => p.Cash);
        var distressCount = _players.Values.Count(p => p.InDistress);
        var distressRateBps = _players.Count == 0 ? 0 : (int)(distressCount * (long)Constants.BpsScale / _players.Count);

        var priceIndex = new Dictionary<string, long>();
        foreach (var cat in _scenario.Categories)
        {
            var basePrice = _npcBasePrices[cat];
            if (_volume.CategoryTradeQuantity.TryGetValue(cat, out var qty) && qty > 0 && basePrice > 0)
            {
                var notional = _volume.CategoryTradeNotional[cat];
                var vwap = notional / qty;
                priceIndex[cat] = vwap * Constants.BpsScale / basePrice;
            }
            else
            {
                priceIndex[cat] = Constants.BpsScale;
            }
        }

        return new DaySnapshot
        {
            Day = day,
            MintByFlow = new Dictionary<FaucetFlow, long>(_ledger.DailyMint),
            SinkByFlow = new Dictionary<SinkFlow, long>(_ledger.DailyBurn),
            PlayerCashTotal = playerCash,
            CirculatingCash = circulating,
            ConservationDifference = conservation,
            PriceIndexBpsByCategory = priceIndex,
            PlayerPlayerQuantity = _volume.PlayerPlayerQuantity,
            PlayerNpcQuantity = _volume.PlayerNpcQuantity,
            DistressRateBps = distressRateBps,
            Rejects = new RejectCounters
            {
                Band = _rejects.Band,
                PositionCap = _rejects.PositionCap,
                SelfTrade = _rejects.SelfTrade,
                InsufficientCash = _rejects.InsufficientCash,
                InsufficientLoanBook = _rejects.InsufficientLoanBook,
                DistressBlocked = _rejects.DistressBlocked,
            },
        };
    }

    private (long Mint, long Burn) ComputeTotalsExcludingDay1()
    {
        if (_daySnapshots.Count == 0)
            return (0, 0);

        var day1 = _daySnapshots[0];
        var day1Mint = day1.MintByFlow.Values.Sum();
        var day1Burn = day1.SinkByFlow.Values.Sum();
        return (_ledger.CumulativeMint - day1Mint, _ledger.CumulativeBurn - day1Burn);
    }

    public long NpcBasePrice(string category) => _npcBasePrices[category];

    public PlayerAccount GetPlayer(string id) => _players[id];

    public FlowLedger Ledger => _ledger;

    public EconomySimulation RunToTick(int tick)
    {
        EnsureInitialized();
        AdvanceThroughTick(tick);
        return this;
    }
}

internal sealed class SeededRng
{
    private ulong _state;

    public SeededRng(long seed)
    {
        _state = (ulong)seed;
        if (_state == 0) _state = 1;
    }

    public ulong ExportState() => _state;

    public static SeededRng FromState(ulong state)
    {
        var rng = new SeededRng(1);
        rng._state = state == 0 ? 1 : state;
        return rng;
    }

    public bool RollBps(int probabilityBps)
    {
        if (probabilityBps <= 0) return false;
        if (probabilityBps >= Constants.BpsScale) return true;
        var roll = (int)(Next() % Constants.BpsScale);
        return roll < probabilityBps;
    }

    private ulong Next()
    {
        _state ^= _state << 13;
        _state ^= _state >> 7;
        _state ^= _state << 17;
        return _state;
    }
}