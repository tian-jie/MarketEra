export const categories = ["grain", "cloth", "iron"] as const;
export type Category = string;
const isCategory = (value: unknown): value is Category => typeof value === "string" && /^[a-z][a-z0-9_-]*$/.test(value);

export type LivingAction = { action: string; item?: string; reference?: string; quantity?: number; limitPrice?: number };
export type Side = "buy" | "sell";
export type Account = { username: string };
export type Session = Account & { token: string };
export type Credentials = { username: string; password: string };
export type Holding = {
  category: Category;
  quantity: number;
  availableQuantity: number;
  totalCost: number | null;
  averageCost: number | null;
  bid: number | null;
  marketValue: number;
  unrealizedPnl: number | null;
  unrealizedPnlPercent: number | null;
};
export type Portfolio = { cash: number; availableCash: number; holdings: Holding[] };
export type Phase = "closed" | "auction" | "continuous";
export type DepthLevel = { price: number; quantity: number };
export const depthLevelCount = 5;
export type Quote = {
  category: Category;
  price: number;
  bid: number | null;
  ask: number | null;
  bids?: DepthLevel[];
  asks?: DepthLevel[];
  previousClose: number;
  lowerLimit: number;
  upperLimit: number;
  open: number | null;
  close: number | null;
};
export type Market = { hour: number; quotes: Quote[]; serverTime: number; phase: Phase; revision?: number };
export type DailyTurnover = { buy: number; sell: number; auction: number };
export type IntradayPoint = { hour: number; price: number; turnover?: DailyTurnover | null };
export type DailyCandle = { day: number; open: number; high: number; low: number; close: number; turnover?: DailyTurnover | null; previousClose?: number | null; volume?: number | null };
export type MarketChart = { category: Category; day: number; previousClose: number; intraday: IntradayPoint[]; candles: DailyCandle[]; turnover?: DailyTurnover | null };
export type OrderTerms = { category: Category; side: Side; quantity: number; limitPrice: number };
export type RequestTime = { sentAt: number; gameDay: number };
export type OrderId = number | string;
export type OrderStatus = "open" | "partial" | "filled" | "cancelled" | "queued";
export type Order = OrderTerms & { id: OrderId; remaining: number; status: OrderStatus; hour: number };
export type PortfolioTrade = Omit<OrderTerms, "limitPrice"> & {
  price: number;
  cash: number;
  hour: number;
  total: number;
  fee: number | null;
  realizedPnl: number | null;
};
export type TradePage = { trades: PortfolioTrade[]; nextOffset: number | null };
export const tradePageSize = 20;

const nonnegativeInt = (n: unknown): n is number => typeof n === "number" && Number.isSafeInteger(n) && n >= 0;

function isOptionalDepth(value: unknown): boolean {
  return value === undefined || (Array.isArray(value) && value.length <= depthLevelCount && value.every((level: unknown) => {
    if (!level || typeof level !== "object") return false;
    const { price, quantity } = level as Partial<DepthLevel>;
    return nonnegativeInt(price) && price > 0 && nonnegativeInt(quantity) && quantity > 0;
  }));
}

export function isMarket(value: unknown): value is Market {
  if (!value || typeof value !== "object") return false;
  const { hour, quotes, serverTime, phase, revision } = value as Partial<Market>;
  const optionalPrice = (n: unknown) => n === null || nonnegativeInt(n);
  return (phase === "closed" || phase === "auction" || phase === "continuous")
    && nonnegativeInt(hour) && typeof serverTime === "number" && Number.isFinite(serverTime) && serverTime >= 0
    && (revision === undefined || nonnegativeInt(revision))
    && Array.isArray(quotes) && quotes.every((q) => q && isCategory(q.category)
      && nonnegativeInt(q.price) && optionalPrice(q.bid) && optionalPrice(q.ask)
      && isOptionalDepth(q.bids) && isOptionalDepth(q.asks)
      && nonnegativeInt(q.previousClose) && nonnegativeInt(q.lowerLimit) && nonnegativeInt(q.upperLimit)
      && q.lowerLimit <= q.upperLimit && optionalPrice(q.open) && optionalPrice(q.close));
}

function isOptionalTurnover(value: unknown): boolean {
  if (value == null) return true;
  if (typeof value !== "object") return false;
  const { buy, sell, auction } = value as Partial<DailyTurnover>;
  return [buy, sell, auction].every((amount) => typeof amount === "number" && Number.isInteger(amount) && amount >= 0);
}

export function isMarketChart(value: unknown): value is MarketChart {
  if (!value || typeof value !== "object") return false;
  const { category, day, previousClose, intraday, candles, turnover } = value as Partial<MarketChart>;
  if (!isCategory(category) || !nonnegativeInt(day) || !nonnegativeInt(previousClose)
    || !isOptionalTurnover(turnover) || !Array.isArray(intraday) || !Array.isArray(candles)) return false;
  return intraday.every((point, i) => point && nonnegativeInt(point.hour) && point.hour <= 23
    && nonnegativeInt(point.price) && isOptionalTurnover(point.turnover)
    && (i === 0 || intraday[i - 1].hour < point.hour))
    && candles.every((candle, i) => candle && nonnegativeInt(candle.day) && candle.day <= day
      && nonnegativeInt(candle.open) && nonnegativeInt(candle.high) && nonnegativeInt(candle.low) && nonnegativeInt(candle.close)
      && candle.low <= Math.min(candle.open, candle.close) && candle.high >= Math.max(candle.open, candle.close)
      && (candle.previousClose == null || nonnegativeInt(candle.previousClose))
      && (candle.volume == null || (Number.isInteger(candle.volume) && candle.volume >= 0))
      && isOptionalTurnover(candle.turnover) && (i === 0 || candles[i - 1].day < candle.day));
}

function isOrder(value: unknown): value is Order {
  if (!value || typeof value !== "object") return false;
  const { id, category, side, quantity, limitPrice, remaining, status, hour } = value as Partial<Order>;
  return ((typeof id === "string" && id.length > 0) || nonnegativeInt(id))
    && isCategory(category) && (side === "buy" || side === "sell")
    && nonnegativeInt(quantity) && quantity > 0 && nonnegativeInt(limitPrice) && limitPrice > 0
    && nonnegativeInt(remaining) && remaining <= quantity && nonnegativeInt(hour)
    && (status === "open" || status === "partial" || status === "filled" || status === "cancelled" || status === "queued");
}

export class ApiError extends Error {
  readonly status: number;
  readonly code: string;

  constructor(status: number, code: string) {
    super(code);
    this.status = status;
    this.code = code;
  }
}

type RequestOptions = { method: "GET" | "POST"; headers: Record<string, string>; body?: string };
type WeChat = {
  request(options: {
    url: string;
    method: string;
    header: Record<string, string>;
    data?: string;
    success(result: { statusCode: number; data: unknown }): void;
    fail(error: unknown): void;
  }): void;
};

async function send(url: string, options: RequestOptions): Promise<{ status: number; data: unknown }> {
  const wx = (globalThis as typeof globalThis & { wx?: WeChat }).wx;
  if (wx?.request) {
    return new Promise((resolve, reject) => wx.request({
      url,
      method: options.method,
      header: options.headers,
      data: options.body,
      success: ({ statusCode, data }) => resolve({ status: statusCode, data }),
      fail: reject,
    }));
  }
  const response = await globalThis.fetch(url, options);
  return { status: response.status, data: await response.json().catch(() => undefined) };
}

export function resolveApiBaseUrl(configured: string): string {
  const sameOrigin = typeof document !== "undefined"
    && document.querySelector('meta[name="marketera-api"][content="same-origin"]') !== null;
  const origin = typeof location !== "undefined" ? location.origin : "";
  return sameOrigin ? origin : configured.trim() || origin;
}

export function createApi(baseUrl: string) {
  const base = baseUrl.trim().replace(/\/+$/, "");

  async function request<T>(path: string, token?: string, body?: object): Promise<T> {
    const headers: Record<string, string> = {};
    if (token) headers.Authorization = `Bearer ${token}`;
    if (body) headers["Content-Type"] = "application/json";
    let response: Awaited<ReturnType<typeof send>>;
    try {
      response = await send(`${base}${path}`, {
        method: body ? "POST" : "GET",
        headers,
        ...(body && { body: JSON.stringify(body) }),
      });
    } catch {
      throw new ApiError(0, "network_error");
    }
    const { status, data } = response;
    if (status < 200 || status >= 300) {
      const code = (data as { error?: unknown } | undefined)?.error;
      throw new ApiError(status, typeof code === "string" ? code : "request_failed");
    }
    if (!data || typeof data !== "object") throw new ApiError(status, "request_failed");
    return data as T;
  }

  async function authenticate(path: string, credentials: Credentials): Promise<Session> {
    try {
      const session = await request<Partial<Session>>(path, undefined, credentials);
      if (typeof session.username === "string" && session.username && typeof session.token === "string" && session.token)
        return { username: session.username, token: session.token };
      throw new ApiError(200, "auth_bad_response");
    } catch (error) {
      if (error instanceof ApiError && error.code === "request_failed") {
        const code = error.status === 404 || error.status === 405 ? "auth_endpoint_missing"
          : error.status >= 500 ? "auth_server_error"
          : error.status === 400 ? "invalid_input" : "auth_bad_response";
        throw new ApiError(error.status, code);
      }
      throw error;
    }
  }

  async function orderAction(path: string, token: string, body: object) {
    const order = await request<unknown>(path, token, body);
    if (!isOrder(order)) throw new ApiError(200, "request_failed");
    return order;
  }

  return {
    session: (token: string) => request<Account>("/session", token),
    register: (credentials: Credentials) => authenticate("/accounts", credentials),
    login: (credentials: Credentials) => authenticate("/sessions", credentials),
    portfolio: (token: string) => request<Portfolio>("/portfolio", token),
    living: (token: string) => request<unknown>("/living", token),
    livingAction: (token: string, action: LivingAction) => request<unknown>("/living/actions", token, action),
    portfolioTrades: (token: string, offset = 0, limit = tradePageSize) =>
      request<TradePage>(`/portfolio/trades?offset=${offset}&limit=${limit}`, token),
    market: async () => {
      const market = await request<unknown>("/market");
      if (!isMarket(market)) throw new ApiError(200, "request_failed");
      return market;
    },
    chart: async (category: Category) => {
      const chart = await request<unknown>(`/market/chart?category=${encodeURIComponent(category)}`);
      if (!isMarketChart(chart) || chart.category !== category) throw new ApiError(200, "request_failed");
      return chart;
    },
    orders: async (token: string): Promise<Order[]> => {
      const orders = await request<unknown>("/market/orders", token);
      if (!Array.isArray(orders) || !orders.every(isOrder)) throw new ApiError(200, "request_failed");
      return orders;
    },
    placeOrder: (token: string, order: OrderTerms & RequestTime) => orderAction("/market/orders", token, order),
    cancelOrder: (token: string, id: OrderId, time: RequestTime) =>
      orderAction(`/market/orders/${encodeURIComponent(id)}/cancel`, token, time),
  };
}

export type MarketApi = ReturnType<typeof createApi>;
