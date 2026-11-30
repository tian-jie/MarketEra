export const STORAGE_KEY = "marketera-locale";

const zhCN = {
  "app.title": "MarketEra — 新建玩家，然后开发登录",
  "status.setPlayerIdFirst": "请先设置玩家 ID",
  "status.devTokenIssued": "开发令牌已签发",
  "status.playerCreated": "玩家 {id}",
  "status.playerCreatedLoggedIn": "玩家 {id} 已创建并已登录",
  "status.actionAccepted": "已接受。现金：{cash}",
  "status.actionRejected": "已拒绝：{reason}。现金：{cash}",
  "status.dayNotClosed": "今日尚未日结",
  "status.dailySummary": "日结完成（第 {day} 日）：铸币 {mint}，销毁 {burn}，困境率 {distress} bps",
  "prompt.guildId": "商会 ID",
  "guild.defaultMessage": "商会你好",
  "money.goldFen": "{gold} 金 {fen} 分",
  "reason.band": "价格带限制",
  "reason.positionCap": "仓位上限",
  "reason.insufficientCash": "现金不足",
  "reason.insufficientLoanBook": "贷款额度不足",
  "reason.distress": "困境状态禁止",
  "reason.selfTrade": "不能自成交",
  "reason.invalid": "无效操作",
  "category.grain": "粮食",
  "category.cloth": "布匹",
  "category.iron": "铁矿",
  "ledger.BuyFromNpc": "向 NPC 购买",
  "ledger.SellToNpc": "卖给 NPC",
  "ledger.TradeTax": "交易税",
  "ledger.Rent": "租金",
  "ledger.LoanInterest": "贷款利息",
  "ledger.BankLoanDraw": "银行贷款",
  "ledger.BankLoanRepay": "偿还银行贷款",
  "ledger.InsurancePremium": "保险费",
  "ledger.InsurancePayout": "保险赔付",
  "ledger.NpcContract": "NPC 合约",
  "ledger.SkillTraining": "技能训练",
  "ledger.PlayerTrade": "玩家交易",
  "ledger.GuildDonate": "商会捐赠",
  "ledger.GuildBorrow": "商会借款",
  "ledger.GuildPrincipalRepay": "偿还商会本金",
  "ledger.GuildInterestPay": "商会利息",
  "ledger.Investment": "投资",
  "ledger.BankInstallment": "银行分期",
  "ledger.UninsuredRiskLoss": "未保风险损失",
  "board.dayTick": "第 {day} 日 · 回合 {tick}",
  "board.cash": "现金：{amount}",
  "board.netWorth": "净资产：{amount}",
  "board.inventoryEmpty": "库存：（空）",
  "board.inventoryLine": "  {name} ×{qty} 成本 {cost}",
  "board.skills": "技能：商 {commerce} 谈 {negotiation} 工 {craft} 财 {finance} 管 {management}",
  "board.reputation": "声望：{value}",
  "board.distress": "困境：{value}",
  "board.distressYes": "是",
  "board.distressNo": "否",
  "board.bankLoan": "银行贷款：{principal}（欠息 {interest}）",
  "board.guildLoan": "商会贷款：{principal}（欠息 {interest}）",
  "board.contractsEmpty": "合约：（无）",
  "board.contractsHeader": "已接合约：",
  "board.contractLine": "  {name} ×{qty} 截止回合 {due}",
  "board.marketHeader": "主市行情：",
  "board.marketLine": "  {name} 买 {bid} / 卖 {ask}",
  "board.ledgerHeader": "最近账本：",
  "board.ledgerEmpty": "  （无记录）",
  "board.ledgerLine": "  回合 {tick} {kind} {amount}",
  "menu.shop": "店铺",
  "menu.trade": "交易",
  "menu.produce": "生产",
  "menu.finance": "资金",
  "menu.guild": "商会",
  "menu.world": "世界",
  "menu.back": "返回",
  "btn.langZh": "中文",
  "btn.langEn": "English",
  "btn.newPlayer": "新建玩家",
  "btn.devLogin": "开发登录",
  "btn.refreshPlayer": "刷新玩家",
  "btn.ledger": "账本",
  "btn.buyNpc": "向 NPC 购买",
  "btn.sellNpc": "卖给 NPC",
  "btn.placeBuy": "主市挂买单",
  "btn.placeSell": "主市挂卖单",
  "btn.acceptContract": "接受 NPC 合约",
  "btn.completeContract": "完成 NPC 合约",
  "btn.craft": "加工",
  "btn.train": "商业技能 L1",
  "btn.market": "主市行情",
  "btn.createGuild": "创建商会",
  "btn.joinGuild": "加入商会",
  "btn.guildMsg": "商会消息",
  "btn.guildDonate": "商会捐赠",
  "btn.guildBorrow": "商会借款",
  "btn.guildRepay": "商会还款",
  "btn.installment": "设置分期",
  "btn.drawLoan": "提取贷款",
  "btn.repayLoan": "偿还贷款",
  "btn.insurance": "购买保险",
  "btn.invest": "投资",
  "btn.assetsBoard": "资产排行榜",
  "btn.repBoard": "声望排行榜",
  "btn.advanceTick": "推进 1 回合",
  "btn.settleDay": "结算本日",
  "btn.opsDaily": "运营日报",
};

const enUS = {
  "app.title": "MarketEra — New player, then Dev login",
  "status.setPlayerIdFirst": "Set player id first",
  "status.devTokenIssued": "Dev token issued",
  "status.playerCreated": "Player {id}",
  "status.playerCreatedLoggedIn": "Player {id} created and logged in",
  "status.actionAccepted": "Accepted. Cash: {cash}",
  "status.actionRejected": "Rejected: {reason}. Cash: {cash}",
  "status.dayNotClosed": "Day not closed yet",
  "status.dailySummary": "Day {day} settled: mint {mint}, burn {burn}, distress {distress} bps",
  "prompt.guildId": "Guild id",
  "guild.defaultMessage": "Hello guild",
  "money.goldFen": "{gold} gold {fen} fen",
  "reason.band": "Price band",
  "reason.positionCap": "Position cap",
  "reason.insufficientCash": "Insufficient cash",
  "reason.insufficientLoanBook": "Insufficient loan book",
  "reason.distress": "Distress blocked",
  "reason.selfTrade": "Self-trade",
  "reason.invalid": "Invalid action",
  "category.grain": "Grain",
  "category.cloth": "Cloth",
  "category.iron": "Iron",
  "ledger.BuyFromNpc": "Buy from NPC",
  "ledger.SellToNpc": "Sell to NPC",
  "ledger.TradeTax": "Trade tax",
  "ledger.Rent": "Rent",
  "ledger.LoanInterest": "Loan interest",
  "ledger.BankLoanDraw": "Bank loan draw",
  "ledger.BankLoanRepay": "Bank loan repay",
  "ledger.InsurancePremium": "Insurance premium",
  "ledger.InsurancePayout": "Insurance payout",
  "ledger.NpcContract": "NPC contract",
  "ledger.SkillTraining": "Skill training",
  "ledger.PlayerTrade": "Player trade",
  "ledger.GuildDonate": "Guild donate",
  "ledger.GuildBorrow": "Guild borrow",
  "ledger.GuildPrincipalRepay": "Guild principal repay",
  "ledger.GuildInterestPay": "Guild interest pay",
  "ledger.Investment": "Investment",
  "ledger.BankInstallment": "Bank installment",
  "ledger.UninsuredRiskLoss": "Uninsured risk loss",
  "board.dayTick": "Day {day} · tick {tick}",
  "board.cash": "Cash: {amount}",
  "board.netWorth": "Net worth: {amount}",
  "board.inventoryEmpty": "Inventory: (empty)",
  "board.inventoryLine": "  {name} ×{qty} cost {cost}",
  "board.skills": "Skills: com {commerce} neg {negotiation} crf {craft} fin {finance} mgmt {management}",
  "board.reputation": "Reputation: {value}",
  "board.distress": "Distress: {value}",
  "board.distressYes": "yes",
  "board.distressNo": "no",
  "board.bankLoan": "Bank loan: {principal} (interest {interest})",
  "board.guildLoan": "Guild loan: {principal} (interest {interest})",
  "board.contractsEmpty": "Contracts: (none)",
  "board.contractsHeader": "Accepted contracts:",
  "board.contractLine": "  {name} ×{qty} due tick {due}",
  "board.marketHeader": "Main market:",
  "board.marketLine": "  {name} bid {bid} / ask {ask}",
  "board.ledgerHeader": "Recent ledger:",
  "board.ledgerEmpty": "  (no entries)",
  "board.ledgerLine": "  tick {tick} {kind} {amount}",
  "menu.shop": "Shop",
  "menu.trade": "Trade",
  "menu.produce": "Produce",
  "menu.finance": "Finance",
  "menu.guild": "Guild",
  "menu.world": "World",
  "menu.back": "Back",
  "btn.langZh": "中文",
  "btn.langEn": "English",
  "btn.newPlayer": "New player",
  "btn.devLogin": "Dev login",
  "btn.refreshPlayer": "Refresh player",
  "btn.ledger": "Ledger",
  "btn.buyNpc": "Buy from NPC",
  "btn.sellNpc": "Sell to NPC",
  "btn.placeBuy": "Place buy (main)",
  "btn.placeSell": "Place sell (main)",
  "btn.acceptContract": "Accept NPC contract",
  "btn.completeContract": "Complete NPC contract",
  "btn.craft": "Process craft",
  "btn.train": "Train commerce L1",
  "btn.market": "Market main",
  "btn.createGuild": "Create guild",
  "btn.joinGuild": "Join guild",
  "btn.guildMsg": "Guild message",
  "btn.guildDonate": "Guild donate",
  "btn.guildBorrow": "Guild borrow",
  "btn.guildRepay": "Guild repay",
  "btn.installment": "Set installment",
  "btn.drawLoan": "Draw loan",
  "btn.repayLoan": "Repay loan",
  "btn.insurance": "Buy insurance",
  "btn.invest": "Invest",
  "btn.assetsBoard": "Assets leaderboard",
  "btn.repBoard": "Reputation leaderboard",
  "btn.advanceTick": "Advance 1 tick",
  "btn.settleDay": "Settle today",
  "btn.opsDaily": "Ops daily",
};

const catalogs = { "zh-CN": zhCN, "en-US": enUS };
const DEFAULT_LOCALE = "zh-CN";

function canUseLocalStorage() {
  try {
    if (typeof globalThis.localStorage === "undefined") return false;
    return typeof globalThis.localStorage.getItem === "function";
  } catch {
    return false;
  }
}

function readStoredLocale() {
  if (!canUseLocalStorage()) return null;
  try {
    const stored = globalThis.localStorage.getItem(STORAGE_KEY);
    if (stored === "zh-CN" || stored === "en-US") return stored;
  } catch {
    /* ignore */
  }
  return null;
}

function writeStoredLocale(id) {
  if (!canUseLocalStorage()) return;
  try {
    globalThis.localStorage.setItem(STORAGE_KEY, id);
  } catch {
    /* ignore */
  }
}

let currentLocale = readStoredLocale() ?? DEFAULT_LOCALE;

export function getLocale() {
  return currentLocale;
}

export function setLocale(id) {
  if (id !== "zh-CN" && id !== "en-US") return;
  currentLocale = id;
  writeStoredLocale(id);
}

export function t(key, params) {
  const catalog = catalogs[currentLocale];
  let text = catalog[key] ?? key;
  if (params) {
    for (const [k, v] of Object.entries(params)) {
      text = text.replace(new RegExp(`\\{${k}\\}`, "g"), String(v));
    }
  }
  return text;
}

/** Reset locale for tests without touching real localStorage semantics. */
export function _setLocaleForTest(id) {
  currentLocale = id;
}