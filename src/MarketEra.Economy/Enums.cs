namespace MarketEra.Economy;

public enum OrderSide
{
    Buy = 0,
    Sell = 1,
}

public enum SkillLine
{
    Commerce = 0,
    Negotiation = 1,
    Craft = 2,
    Finance = 3,
    Management = 4,
}

public enum RiskEventType
{
    InventoryMarkdown = 0,
    OrderDefault = 1,
    InvestmentLoss = 2,
}

public enum FaucetFlow
{
    NpcOrderCompletion = 0,
    SellToNpc = 1,
    InsurancePayout = 2,
}

public enum SinkFlow
{
    BuyFromNpc = 0,
    TradeTax = 1,
    Rent = 2,
    SkillTraining = 3,
    LoanInterest = 4,
    InsurancePremium = 5,
    UninsuredRiskLoss = 6,
}

public enum RejectReason
{
    Band = 0,
    PositionCap = 1,
    SelfTrade = 2,
    InsufficientCash = 3,
    InsufficientLoanBook = 4,
    DistressBlocked = 5,
    InvalidQuantity = 6,
}

public enum CashLedgerKind
{
    BuyFromNpc = 0,
    SellToNpc = 1,
    TradeTax = 2,
    Rent = 3,
    LoanInterest = 4,
    BankLoanDraw = 5,
    BankLoanRepay = 6,
    InsurancePremium = 7,
    InsurancePayout = 8,
    NpcContract = 9,
    SkillTraining = 10,
    PlayerTrade = 11,
    GuildDonate = 12,
    GuildBorrow = 13,
    GuildPrincipalRepay = 14,
    GuildInterestPay = 15,
    Investment = 16,
    BankInstallment = 17,
    UninsuredRiskLoss = 18,
}