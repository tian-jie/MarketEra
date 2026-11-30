using System.Text.Json;
using MarketEra.Economy;
using MarketEra.Economy.Scenario;
using MarketEra.Economy.Simulation;

namespace MarketEra.Api;

public static class ActionParsing
{
  public static (ScheduledAction? Action, string? Error) Parse(
    string playerId,
    int openTick,
    JsonElement body,
    EconomySimulation simulation)
  {
    if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("type", out var typeEl))
      return (null, "invalid");

    var type = typeEl.GetString();
    return type switch
    {
      "buyFromNpc" => ParseBuyFromNpc(playerId, openTick, body),
      "sellToNpc" => ParseSellToNpc(playerId, openTick, body),
      "placeOrder" => ParsePlaceOrder(playerId, openTick, body),
      "completeNpcContract" => ParseCompleteNpcContract(playerId, openTick, body),
      "acceptNpcContract" => ParseAcceptNpcContract(playerId, openTick, body, simulation),
      "trainSkill" => ParseTrainSkill(playerId, openTick, body),
      "drawLoan" => ParseDrawLoan(playerId, openTick, body),
      "repayLoan" => ParseRepayLoan(playerId, openTick, body),
      "buyInsurance" => ParseBuyInsurance(playerId, openTick, body),
      "invest" => ParseInvest(playerId, openTick, body),
      "processCraft" => ParseProcessCraft(playerId, openTick, body),
      "setInstallment" => ParseSetInstallment(playerId, openTick, body),
      "guildDonate" => ParseGuildDonate(playerId, openTick, body),
      "guildBorrow" => ParseGuildBorrow(playerId, openTick, body),
      "guildRepay" => ParseGuildRepay(playerId, openTick, body),
      _ => (null, "invalid"),
    };
  }

  private static (ScheduledAction?, string?) ParseBuyFromNpc(string playerId, int tick, JsonElement body)
  {
    if (!TryGetString(body, "category", out var category) || !TryGetInt(body, "quantity", out var quantity))
      return (null, "invalid");
    return (new BuyFromNpcAction { Tick = tick, PlayerId = playerId, Category = category, Quantity = quantity }, null);
  }

  private static (ScheduledAction?, string?) ParseSellToNpc(string playerId, int tick, JsonElement body)
  {
    if (!TryGetString(body, "category", out var category) || !TryGetInt(body, "quantity", out var quantity))
      return (null, "invalid");
    body.TryGetProperty("lotId", out var lotEl);
    string? lotId = lotEl.ValueKind == JsonValueKind.String ? lotEl.GetString() : null;
    return (new SellToNpcAction { Tick = tick, PlayerId = playerId, Category = category, Quantity = quantity, LotId = lotId }, null);
  }

  private static (ScheduledAction?, string?) ParsePlaceOrder(string playerId, int tick, JsonElement body)
  {
    if (!TryGetString(body, "region", out var region) || !WorldHost.IsKnownRegion(region))
      return (null, "invalid");
    if (!TryGetString(body, "category", out var category))
      return (null, "invalid");
    if (!TryGetString(body, "side", out var sideStr) || !Enum.TryParse<OrderSide>(sideStr, ignoreCase: true, out var side))
      return (null, "invalid");
    if (!TryGetLong(body, "limitPriceFen", out var limitPriceFen))
      return (null, "invalid");
    if (!TryGetInt(body, "quantity", out var quantity))
      return (null, "invalid");

    return (new PlaceOrderAction
    {
      Tick = tick,
      PlayerId = playerId,
      Region = region,
      Side = side,
      Category = category,
      LimitPriceFen = limitPriceFen,
      Quantity = quantity,
    }, null);
  }

  private static (ScheduledAction?, string?) ParseCompleteNpcContract(string playerId, int tick, JsonElement body)
  {
    if (!TryGetString(body, "category", out var category) || !TryGetInt(body, "quantity", out var quantity))
      return (null, "invalid");

    return (new CompleteNpcContractAction
    {
      Tick = tick,
      PlayerId = playerId,
      Category = category,
      Quantity = quantity,
      PayoutUsesAskMargin = true,
      PayoutFen = 0,
    }, null);
  }

  private static (ScheduledAction?, string?) ParseAcceptNpcContract(
    string playerId,
    int tick,
    JsonElement body,
    EconomySimulation simulation)
  {
    if (!TryGetString(body, "category", out var category) || !TryGetInt(body, "quantity", out var quantity))
      return (null, "invalid");

    if (!simulation.Categories.Contains(category, StringComparer.Ordinal))
      return (null, "invalid");

    var ask = simulation.GetNpcQuote(category).AskFen;
    var contractCostFen = ask * quantity;

    return (new AcceptNpcContractAction
    {
      Tick = tick,
      PlayerId = playerId,
      Category = category,
      Quantity = quantity,
      ContractCostFen = contractCostFen,
      DueTick = tick + Constants.TicksPerDay,
    }, null);
  }

  private static (ScheduledAction?, string?) ParseTrainSkill(string playerId, int tick, JsonElement body)
  {
    if (!TryGetString(body, "skill", out var skillStr) || !Enum.TryParse<SkillLine>(skillStr, ignoreCase: true, out var skill))
      return (null, "invalid");
    if (!TryGetInt(body, "destinationLevel", out var destinationLevel))
      return (null, "invalid");

    return (new TrainSkillAction { Tick = tick, PlayerId = playerId, Skill = skill, DestinationLevel = destinationLevel }, null);
  }

  private static (ScheduledAction?, string?) ParseDrawLoan(string playerId, int tick, JsonElement body)
  {
    if (!TryGetLong(body, "amount", out var amount))
      return (null, "invalid");
    return (new DrawLoanAction { Tick = tick, PlayerId = playerId, Amount = amount }, null);
  }

  private static (ScheduledAction?, string?) ParseRepayLoan(string playerId, int tick, JsonElement body)
  {
    if (!TryGetLong(body, "principalAmount", out var principalAmount))
      return (null, "invalid");
    var interestAmount = body.TryGetProperty("interestAmount", out var interestEl) && interestEl.TryGetInt64(out var v) ? v : 0L;
    return (new RepayLoanAction { Tick = tick, PlayerId = playerId, PrincipalAmount = principalAmount, InterestAmount = interestAmount }, null);
  }

  private static (ScheduledAction?, string?) ParseBuyInsurance(string playerId, int tick, JsonElement body)
  {
    if (!TryGetString(body, "riskType", out var riskStr) || !Enum.TryParse<RiskEventType>(riskStr, ignoreCase: true, out var riskType))
      return (null, "invalid");
    return (new BuyInsuranceAction { Tick = tick, PlayerId = playerId, RiskType = riskType }, null);
  }

  private static (ScheduledAction?, string?) ParseInvest(string playerId, int tick, JsonElement body)
  {
    if (!TryGetLong(body, "principalFen", out var principalFen))
      return (null, "invalid");
    return (new InvestAction { Tick = tick, PlayerId = playerId, PrincipalFen = principalFen }, null);
  }

  private static (ScheduledAction?, string?) ParseProcessCraft(string playerId, int tick, JsonElement body)
  {
    if (!TryGetInt(body, "runs", out var runs))
      return (null, "invalid");
    return (new ProcessCraftAction { Tick = tick, PlayerId = playerId, Runs = runs }, null);
  }

  private static (ScheduledAction?, string?) ParseSetInstallment(string playerId, int tick, JsonElement body)
  {
    if (!TryGetLong(body, "dailyAmountFen", out var daily))
      return (null, "invalid");
    return (new SetInstallmentAction { Tick = tick, PlayerId = playerId, DailyAmountFen = daily }, null);
  }

  private static (ScheduledAction?, string?) ParseGuildDonate(string playerId, int tick, JsonElement body)
  {
    if (!TryGetLong(body, "amountFen", out var amount))
      return (null, "invalid");
    return (new GuildDonateAction { Tick = tick, PlayerId = playerId, AmountFen = amount }, null);
  }

  private static (ScheduledAction?, string?) ParseGuildBorrow(string playerId, int tick, JsonElement body)
  {
    if (!TryGetLong(body, "amountFen", out var amount))
      return (null, "invalid");
    return (new GuildBorrowAction { Tick = tick, PlayerId = playerId, AmountFen = amount }, null);
  }

  private static (ScheduledAction?, string?) ParseGuildRepay(string playerId, int tick, JsonElement body)
  {
    if (!TryGetLong(body, "principalAmountFen", out var principal))
      return (null, "invalid");
    var interest = body.TryGetProperty("interestAmountFen", out var interestEl) && interestEl.TryGetInt64(out var v) ? v : 0L;
    return (new GuildRepayAction { Tick = tick, PlayerId = playerId, PrincipalAmountFen = principal, InterestAmountFen = interest }, null);
  }

  private static bool TryGetString(JsonElement body, string name, out string value)
  {
    value = "";
    if (!body.TryGetProperty(name, out var el) || el.ValueKind != JsonValueKind.String)
      return false;
    value = el.GetString() ?? "";
    return value.Length > 0;
  }

  private static bool TryGetInt(JsonElement body, string name, out int value)
  {
    value = 0;
    return body.TryGetProperty(name, out var el) && el.TryGetInt32(out value);
  }

  private static bool TryGetLong(JsonElement body, string name, out long value)
  {
    value = 0;
    return body.TryGetProperty(name, out var el) && el.TryGetInt64(out value);
  }
}