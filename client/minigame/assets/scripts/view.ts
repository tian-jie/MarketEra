import { categories, depthLevelCount, type Category, type DailyCandle, type DailyTurnover, type Holding, type Market, type OrderStatus, type Phase, type IntradayPoint, type Quote, type Side } from "./api.ts";

const categoryNames = new Map<string, string>([
  ["grain", "粮食"], ["cloth", "布匹"], ["iron", "铁料"], ["wood", "木料"],
  ["ration", "基础口粮"], ["fine-ration", "高级口粮"], ["farm-tool", "农具"], ["clothes", "普通衣服"], ["fine-clothes", "华丽衣服"],
]);
export const categoryName = (category: Category) => categoryNames.get(category) ?? category;
export function marketCategories(market: Market | null): Category[] {
  // Array spread of a Set compiles to concat under the Creator bundler and yields [Set].
  const seen: string[] = [];
  const add = (category: Category) => { if (!seen.includes(category)) seen.push(category); };
  categories.forEach(add);
  market?.quotes.forEach(({ category }) => add(category));
  return seen;
}
export const sideName: Record<Side, string> = { buy: "买入", sell: "卖出" };
export const phaseName: Record<Phase, string> = { closed: "休市", auction: "集合竞价", continuous: "连续交易" };
export const orderStatusName: Record<OrderStatus, string> = {
  open: "待成交", partial: "部分成交", filled: "已成交", cancelled: "已撤单", queued: "排队中",
};

export type ThemeName = "orange" | "tech";
export type ThemePalette = {
  name: string;
  pageBg: string; panelBg: string; panelAlt: string;
  ink: string; muted: string; accent: string; onAccent: string; bright: string; balance: string;
  header: string; headerSoft: string; line: string; track: string; tile: string;
  workActive: string; green: string; positive: string; warning: string; warningBg: string;
  inputBorder: string; heroFrom: string; heroMid: string; heroTo: string;
  candleUp: string; auction: string;
};
export const themes: Record<ThemeName, ThemePalette> = {
  orange: {
    name: "橘红经典",
    pageBg: "#fff4e9", panelBg: "#fffdf9", panelAlt: "#ffffff",
    ink: "#382820", muted: "#947c6d", accent: "#9d2e16", onAccent: "#fff8f2", bright: "#ffffff", balance: "#681f16",
    header: "#681f16", headerSoft: "#f2d6c5", line: "#f0dfd2", track: "#f1e7de", tile: "#fae7d9",
    workActive: "#b34d2c", green: "#557c58", positive: "#276342", warning: "#921e24", warningBg: "#921e24",
    inputBorder: "#9c604b", heroFrom: "#f8d9c5", heroMid: "#ffe6d6", heroTo: "#f6d4bd",
    candleUp: "#a62b26", auction: "#79746f",
  },
  tech: {
    name: "深蓝科技",
    pageBg: "#0b1424", panelBg: "#121e33", panelAlt: "#16223a",
    ink: "#dce8f7", muted: "#7c8fb0", accent: "#38bdf8", onAccent: "#052036", bright: "#eaf6ff", balance: "#7dd3fc",
    header: "#0e1c31", headerSoft: "#7fa8d8", line: "#223252", track: "#1a2942", tile: "#1a2a44",
    workActive: "#22d3ee", green: "#34d399", positive: "#34d399", warning: "#f87171", warningBg: "#57222a",
    inputBorder: "#2c4066", heroFrom: "#142844", heroMid: "#1d3a63", heroTo: "#122743",
    candleUp: "#f87171", auction: "#64748b",
  },
};
export const isThemeName = (value: unknown): value is ThemeName => value === "orange" || value === "tech";
export const nextTheme = (current: ThemeName): ThemeName => current === "orange" ? "tech" : "orange";

type EntryPage = "home" | "market";

export class GameNavigation {
  private current: EntryPage | "portfolio" | "portfolioSale" | "orders" | "commodity" | "depth" | "living" = "home";
  private portfolioOrigin: EntryPage = "home";
  private livingOrigin: EntryPage = "home";
  private ordersOrigin: EntryPage = "market";

  get page() { return this.current; }
  get backPage(): EntryPage | "commodity" | "portfolio" {
    if (this.current === "depth") return "commodity";
    if (this.current === "portfolioSale") return "portfolio";
    if (this.current === "orders") return this.ordersOrigin;
    if (this.current === "commodity") return "market";
    if (this.current === "living") return this.livingOrigin;
    return this.current === "portfolio" ? this.portfolioOrigin : "home";
  }

  openMarket() { this.current = "market"; }

  goHome() { this.current = "home"; }

  openLiving(signedIn: boolean) {
    if (!signedIn || (this.current !== "home" && this.current !== "market")) return false;
    this.livingOrigin = this.current;
    this.current = "living";
    return true;
  }

  openCommodity() {
    if (this.current !== "market") return false;
    this.current = "commodity";
    return true;
  }

  openDepth() {
    if (this.current !== "commodity") return false;
    this.current = "depth";
    return true;
  }

  openPortfolio(signedIn: boolean) {
    if (!signedIn || (this.current !== "home" && this.current !== "market")) return false;
    this.portfolioOrigin = this.current;
    this.current = "portfolio";
    return true;
  }

  openPortfolioSale(signedIn: boolean) {
    if (!signedIn || this.current !== "portfolio") return false;
    this.current = "portfolioSale";
    return true;
  }

  openOrders(signedIn: boolean) {
    if (!signedIn || (this.current !== "home" && this.current !== "market")) return false;
    this.ordersOrigin = this.current;
    this.current = "orders";
    return true;
  }

  back() { this.current = this.backPage; }

  syncAccount(signedIn: boolean) {
    if (signedIn) return;
    if (this.current === "living") this.current = this.livingOrigin;
    if (this.current === "portfolio" || this.current === "portfolioSale") this.current = "home";
    if (this.current === "orders") this.current = this.ordersOrigin;
  }
}

export function formatMoney(fen: number): string {
  const amount = Math.abs(fen);
  return `${fen < 0 ? "-" : ""}${Math.floor(amount / 100)}.${String(amount % 100).padStart(2, "0")}`;
}

export function formatAverageCost(fen: number | null): string {
  return fen == null ? "—" : (fen / 100).toFixed(4).replace(/0{1,2}$/, "");
}

export function formatSignedMoney(fen: number | null): string {
  return fen == null ? "—" : `${fen > 0 ? "+" : ""}${formatMoney(fen)}`;
}

export function formatSignedPercent(percent: number | null): string {
  return percent == null ? "—" : `${percent > 0 ? "+" : ""}${percent.toFixed(2)}%`;
}

export function formatGameHour(hour: number): string {
  return `第 ${Math.floor(hour / 24) + 1} 天 ${formatHourOfDay(hour % 24)}`;
}

export function formatHourOfDay(hour: number): string {
  return `${String(hour).padStart(2, "0")}:00`;
}

// One real second advances one game minute; the clock ticks between market snapshots.
export function formatWorldClock(hour: number, serverTime: number | undefined, now: number): string {
  const elapsed = serverTime !== undefined && Number.isSafeInteger(serverTime) && Number.isFinite(now)
    ? Math.max(0, Math.floor((now - serverTime) / 1000)) : 0;
  const total = hour * 60 + elapsed;
  const day = Math.floor(total / 1440) + 1;
  const minuteOfDay = total % 1440;
  return `第 ${day} 天 ${String(Math.floor(minuteOfDay / 60)).padStart(2, "0")}:${String(minuteOfDay % 60).padStart(2, "0")}`;
}

export function estimateHolding(holding: Holding, market: Market | null): Holding {
  const quote = quoteFor(market, holding.category);
  if (!quote) return holding;
  const { bid } = quote;
  const marketValue = (bid ?? quote.price) * holding.quantity;
  if (bid === holding.bid && marketValue === holding.marketValue) return holding;
  const { totalCost } = holding;
  const unrealizedPnl = totalCost == null ? null : marketValue - totalCost;
  // The backend rounds the total to fen but calculates percent from the unrounded basis.
  const basis = holding.averageCost == null ? totalCost : holding.averageCost * holding.quantity;
  const unrealizedPnlPercent = basis != null && basis > 0 ? (marketValue - basis) * 100 / basis : null;
  return { ...holding, bid, marketValue, unrealizedPnl, unrealizedPnlPercent };
}

export function parseQuantity(input: string): number | undefined {
  const text = input.trim();
  if (!/^\d+$/.test(text)) return;
  const quantity = Number(text);
  if (Number.isSafeInteger(quantity) && quantity > 0) return quantity;
}

export function parseLimitPrice(input: string): number | undefined {
  const match = /^(\d+)(?:\.(\d{1,2}))?$/.exec(input.trim());
  if (!match) return;
  const fen = Number(match[1] + (match[2] ?? "").padEnd(2, "0"));
  if (Number.isSafeInteger(fen) && fen > 0) return fen;
}

export function quoteFor(market: Market | null, category: Category) {
  return market?.quotes.find((quote) => quote.category === category);
}

export function depthRows(quote: Quote | undefined, side: Side) {
  const levels = side === "buy" ? quote?.bids : quote?.asks;
  const prefix = side === "buy" ? "买" : "卖";
  return Array.from({ length: depthLevelCount }, (_, i) => {
    const level = levels?.[i];
    return {
      label: prefix + "一二三四五"[i],
      price: level ? formatMoney(level.price) : "--",
      quantity: level ? String(level.quantity) : "--",
    };
  });
}

export type ChartTab = "daily" | "intraday";

function priceChangePercent(price: number, previousClose: number | null): number | null {
  return previousClose !== null && previousClose > 0 ? (price - previousClose) * 100 / previousClose : null;
}

export function dailyCandleChange(candle: DailyCandle, chartDay: number, todayPreviousClose: number) {
  const previousClose = candle.previousClose === undefined && candle.day === chartDay
    ? todayPreviousClose : candle.previousClose ?? null;
  return { previousClose, percent: priceChangePercent(candle.close, previousClose) };
}

export function percentScale(min: number, max: number, previousClose: number | null) {
  const ticks = min === max ? [0.5] : [0, 0.5, 1];
  return ticks.map((y) => ({ y, label: formatSignedPercent(priceChangePercent(min + (max - min) * y, previousClose)) }));
}

export function turnoverLabels(turnover?: DailyTurnover | null) {
  const amount = (fen?: number) => fen !== undefined && Number.isSafeInteger(fen) ? formatMoney(fen) : "—";
  return {
    buy: `主动买入 ${amount(turnover?.buy)}`,
    sell: `主动卖出 ${amount(turnover?.sell)}`,
    auction: `集合竞价 ${amount(turnover?.auction)}`,
  };
}

export function dailyCandleSelection(candles: DailyCandle[], day?: number) {
  if (!candles.length) return null;
  const found = candles.findIndex((candle) => candle.day === day);
  const index = found < 0 ? candles.length - 1 : found;
  return { candle: candles[index], index, previousDay: candles[index - 1]?.day, nextDay: candles[index + 1]?.day };
}

const turnoverKinds = ["buy", "sell", "auction"] as const;

function turnoverChart(positions: { x: number }[], rows: { turnover?: DailyTurnover | null }[], slots: number) {
  const amounts = rows.map(({ turnover }) => turnover && turnoverKinds.every((kind) => Number.isSafeInteger(turnover[kind]))
    ? turnover : null);
  const max = amounts.reduce((largest, amount) => amount
    ? Math.max(largest, amount.buy + amount.sell + amount.auction) : largest, 0);
  return {
    max,
    width: 0.68 / slots,
    hasKnown: amounts.some((amount) => amount !== null),
    bars: positions.map(({ x }, index) => {
      const amount = amounts[index];
      let lower = 0;
      const segments = amount ? turnoverKinds.flatMap((kind) => {
        if (!amount[kind]) return [];
        const start = lower / max;
        lower += amount[kind];
        return [{ kind, start, end: lower / max }];
      }) : null;
      return { x, segments };
    }),
  };
}

export function formatTurnoverScale(fen: number): string {
  if (fen >= 10_000_000_000) return `${(fen / 10_000_000_000).toFixed(1)}亿`;
  if (fen >= 1_000_000) return `${(fen / 1_000_000).toFixed(1)}万`;
  return formatMoney(fen);
}

function priceScale(min: number, max: number) {
  return { min, max, y: (price: number) => max === min ? 0.5 : (price - min) / (max - min) };
}

export function dailyChart(candles: DailyCandle[]) {
  if (!candles.length) return null;
  const first = candles[0];
  const latest = candles[candles.length - 1];
  const slots = latest.day - first.day + 1;
  const { min, max, y } = priceScale(
    Math.min(...candles.map(({ low }) => low)), Math.max(...candles.map(({ high }) => high)),
  );
  const bars = candles.map(({ day, open, high, low, close }) => ({
    x: (day - first.day + 0.5) / slots,
    open: y(open), high: y(high), low: y(low), close: y(close),
    direction: close > open ? "up" as const : close < open ? "down" as const : "flat" as const,
  }));
  return { min, max, first, latest, slots, bars, turnover: turnoverChart(bars, candles, slots) };
}

export function intradayChart(points: IntradayPoint[], previousClose: number) {
  if (!points.length) return null;
  const latest = points[points.length - 1];
  const start = Math.min(7, points[0].hour);
  const end = Math.max(22, latest.hour);
  const prices = points.map(({ price }) => price);
  if (previousClose > 0) prices.push(previousClose);
  const { min, max, y } = priceScale(Math.min(...prices), Math.max(...prices));
  const slots = end - start + 1;
  const x = (hour: number) => (hour - start + 0.5) / slots;
  const plotted = points.map(({ hour, price }, i) => ({
    x: x(hour), y: y(price), joinsPrevious: i > 0 && hour === points[i - 1].hour + 1,
  }));
  return {
    min, max, latest, previousCloseY: previousClose > 0 ? y(previousClose) : null,
    latestChangePercent: priceChangePercent(latest.price, previousClose),
    ticks: [start, 12, 17, end].map((hour) => ({ hour, x: x(hour) })),
    points: plotted, turnover: turnoverChart(plotted, points, slots),
  };
}

const errors: Record<string, string> = {
  invalid_credentials: "用户名或密码不正确。",
  username_taken: "该用户名已被使用。",
  invalid_input: "输入不符合要求，请检查后再试。",
  price_out_of_band: "限价超出当前涨跌停区间，请调整后重新确认。",
  order_not_found: "订单已不在活动列表，请核对订单和成交记录。",
  market_unavailable: "暂时没有最新行情，请刷新后再试。",
  portfolio_unavailable: "暂时没有可用持仓数据，请刷新后再试。",
  stale_request: "请求已跨过游戏日且超时，请查看最新行情后重新确认操作。",
  insufficient_cash: "可用余额不足。",
  insufficient_inventory: "可用库存不足。",
  living_unavailable: "此服务器未开放经营接口。",
  living_disabled: "此交易世界未开启经营功能。",
  living_action_unknown: "无法确认操作结果。请先核对最新任务、库存或房源，勿重复提交。",
  job_in_progress: "已有生产任务进行中，请等待完成。",
  work_queue_full: "等待中的工作最多 100 批，请等待或取消排队任务。",
  work_not_queued: "任务已开始或不在队列中，请刷新后核对。",
  limit_exceeded: "超出支持的数量或容量限制。",
  tool_required: "缺少配方所需工具，或工具剩余耐久不足。",
  insufficient_skill: "技能等级尚未达到配方要求。",
  asset_unavailable: "该资产当前不可用，请刷新后核对。",
  luxury_active: "已有尊重加成，请先停止使用或等待到期。",
  luxury_inactive: "没有可停止使用的奢侈品。",
  batch_output_limit: "该配方每批产量超过 100 件，请联系管理员调整。",
  used_price_changed: "挂牌价超过了已确认的上限，请刷新后重新核对。",
  housing_disabled: "此交易世界尚未开放住房。",
  housing_instance_required: "住房按具体房源交易，请前往住房市场。",
  housing_repair_threshold: "房屋剩余耐久须低于 50% 才能维修。",
  housing_price_changed: "房源价格已变动，请刷新后重新核对。",
  housing_unavailable: "该房源状态不允许此操作，请刷新后核对。",
  housing_settlement_rejected: "房屋结算未成功，请检查可用资金或材料。",
  housing_not_owner: "只有房屋产权人可以执行此操作。",
  housing_not_listed: "房源已不在出售列表，请刷新后核对。",
  housing_not_found: "找不到该房源，请刷新后核对。",
  housing_same_party: "不能购买或租用自己持有的房源。",
  session_expired: "登录已失效，请重新登录。",
  restore_failed: "暂时无法验证登录，请重试。",
  order_unknown: "未能确认操作结果，请先核对活动订单和成交记录，勿重复提交。",
  network_error: "无法连接 API，请检查地址和网络权限。",
  auth_endpoint_missing: "找不到登录接口，请检查 API 地址和版本。",
  auth_server_error: "API 处理登录或注册时出错，请查看服务端日志。",
  auth_bad_response: "登录接口返回异常，请检查 API 地址。",
  request_failed: "请求失败，请稍后重试。"
};

export function errorMessage(code: string): string {
  return Object.prototype.hasOwnProperty.call(errors, code) ? errors[code] : errors.request_failed;
}
