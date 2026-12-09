import { ApiError, tradePageSize, type Account, type Category, type Credentials, type Market, type MarketApi, type LivingAction, type MarketChart, type Order, type OrderId, type OrderTerms, type Portfolio, type RequestTime, type Side, type TradePage } from "./api.ts";
import type { ConnectMarketStream } from "./market-stream.ts";
import { readLiving, type LivingView } from "./living.ts";
import { parseLimitPrice, parseQuantity, quoteFor } from "./view.ts";

interface StorageLike {
  getItem(key: string): string | null;
  setItem(key: string, value: string): void;
  removeItem(key: string): void;
}

type StreamConnection = { close?: () => void; timeout?: ReturnType<typeof setTimeout> };
const RECONNECT_DELAY = 3_000;
const INITIAL_SNAPSHOT_TIMEOUT = 10_000;
const CHART_PUSH_DELAY = 500;
const codeFor = (error: unknown) => error instanceof ApiError ? error.code : "request_failed";
const unauthorized = (error: unknown) => error instanceof ApiError && error.status === 401;

export class MarketScreen {
  account: Account | null = null;
  authBusy = false;
  authError = "";
  canRetrySession = false;
  market: Market | null = null;
  marketError = "";
  portfolio: Portfolio | null = null;
  portfolioError = "";
  tradeHistory: TradePage | null = null;
  tradeHistoryOffset = 0;
  tradeHistoryBusy = false;
  tradeHistoryError = "";
  category: Category = "grain";
  chart: MarketChart | null = null;
  chartError = "";
  orderSide: Side = "buy";
  get pendingOrder() { return this.orderReview?.terms ?? null; }
  orderBusy = false;
  orderError = "";
  lastOrder: Order | null = null;
  orders: Order[] | null = null;
  ordersError = "";
  living: LivingView | null = null;
  livingLoading = false;
  livingBusy = false;
  livingError = "";
  livingActionError = "";
  livingActionDone = false;

  private orderReview: { terms: OrderTerms; fromPortfolio: boolean } | null = null;
  private token = "";
  private disposed = false;
  private stream?: ConnectMarketStream;
  private connection?: StreamConnection;
  private reconnectTimer?: ReturnType<typeof setTimeout>;
  private streamActive = false;
  private pushVersion = 0;
  private serverOffset = 0;
  private measuredOffset = false;
  private now: () => number;
  private key: string;
  private accountVersion = 0;
  private chartVersion = 0;
  private chartRequest: Promise<void> | null = null;
  private chartTimer?: ReturnType<typeof setTimeout>;
  private chartDirty = false;
  private tradeHistoryVersion = 0;
  private marketRequest: Promise<{ chart?: Promise<void> }> | null = null;
  private accountDataVersion = 0;
  private accountDataRequest: Promise<void> | null = null;
  private accountDataDirty = false;
  private api: MarketApi;
  private storage: StorageLike;
  private changed: () => void;

  constructor(api: MarketApi, storage: StorageLike, baseUrl: string, changed: () => void, stream?: ConnectMarketStream, now = Date.now) {
    this.api = api;
    this.storage = storage;
    this.key = `marketera-session:${baseUrl.trim().replace(/\/+$/, "")}`;
    this.changed = changed;
    this.stream = stream;
    this.now = now;
  }

  dispose() {
    this.disposed = true;
    this.stopStream();
    this.accountVersion++;
    this.invalidateAccountData();
    clearTimeout(this.chartTimer);
    this.chartVersion++;
    this.tradeHistoryVersion++;
    this.token = "";
  }

  private connectStream() {
    if (!this.stream || !this.token || this.disposed || this.connection) return;
    const connection: StreamConnection = {};
    const { token, accountVersion } = this;
    this.connection = connection;
    const disconnect = (checkSession: boolean) => {
      if (this.connection !== connection) return;
      this.stopStream();
      this.reconnectTimer = setTimeout(() => {
        this.reconnectTimer = undefined;
        this.connectStream();
      }, RECONNECT_DELAY);
      // A server-side session rejection may look like an ordinary disconnect.
      if (checkSession) void this.api.session(token).catch((error) => {
        if (accountVersion === this.accountVersion && unauthorized(error)) this.signOut("session_expired");
      });
    };
    connection.timeout = setTimeout(() => disconnect(false), INITIAL_SNAPSHOT_TIMEOUT);
    try {
      const close = this.stream(token, (market) => {
        if (this.connection !== connection || this.olderSnapshot(market)) return;
        clearTimeout(connection.timeout);
        this.streamActive = true;
        this.pushVersion++;
        // Push has no RTT sample; prefer an existing HTTP estimate.
        if (!this.measuredOffset) this.serverOffset = market.serverTime - this.now();
        if (this.applyMarket(market) || this.chartNeedsRetry()) this.queueChart();
        // An order can change without moving the best bid/ask.
        void this.refreshAccountData();
      }, () => disconnect(true));
      if (this.connection === connection) connection.close = close;
      else close();
    } catch { disconnect(false); }
  }

  private stopStream() {
    clearTimeout(this.reconnectTimer);
    this.reconnectTimer = undefined;
    this.streamActive = false;
    const connection = this.connection;
    this.connection = undefined;
    clearTimeout(connection?.timeout);
    connection?.close?.();
  }

  async start() {
    await Promise.all([this.restoreSession(), this.refresh(true)]);
  }

  private storeToken(token: string) {
    try {
      if (token) this.storage.setItem(this.key, token);
      else this.storage.removeItem(this.key);
    } catch { /* The current session still works if storage is unavailable. */ }
  }

  async restoreSession() {
    if (this.disposed || this.authBusy || this.account) return;
    let token: string | null;
    try { token = this.storage.getItem(this.key); } catch { return; }
    if (!token) return;
    const version = this.accountVersion;
    this.authBusy = true;
    this.canRetrySession = false;
    this.authError = "";
    this.changed();
    try {
      const account = await this.api.session(token);
      if (version !== this.accountVersion) return;
      this.token = token;
      this.account = account;
      this.connectStream();
      void this.refreshAccountData();
    } catch (error) {
      if (version !== this.accountVersion) return;
      if (unauthorized(error)) {
        this.storeToken("");
        this.authError = "session_expired";
      } else {
        this.canRetrySession = true;
        this.authError = "restore_failed";
      }
    } finally {
      if (version === this.accountVersion) {
        this.authBusy = false;
        this.changed();
      }
    }
  }

  async authenticate(kind: "login" | "register", credentials: Credentials) {
    if (this.disposed || this.authBusy || this.account) return;
    const username = credentials.username.trim();
    if (!username || !credentials.password) {
      this.authError = "invalid_input";
      this.changed();
      return;
    }
    const version = this.accountVersion;
    this.authBusy = true;
    this.authError = "";
    this.changed();
    try {
      const session = await this.api[kind]({ username, password: credentials.password });
      if (version !== this.accountVersion) return;
      this.token = session.token;
      this.account = { username: session.username };
      this.canRetrySession = false;
      this.storeToken(session.token);
      this.connectStream();
      void this.refreshAccountData();
    } catch (error) {
      if (version === this.accountVersion) this.authError = codeFor(error);
    } finally {
      if (version === this.accountVersion) {
        this.authBusy = false;
        this.changed();
      }
    }
  }

  signOut(reason = "") {
    this.accountVersion++;
    this.stopStream();
    this.token = "";
    this.storeToken("");
    this.account = null;
    this.canRetrySession = false;
    this.authBusy = false;
    this.authError = reason;
    this.portfolio = null;
    this.portfolioError = "";
    this.invalidateAccountData();
    this.tradeHistoryVersion++;
    this.tradeHistory = null;
    this.tradeHistoryOffset = 0;
    this.tradeHistoryBusy = false;
    this.tradeHistoryError = "";
    this.orderSide = "buy";
    this.orderBusy = false;
    this.clearOrderReview();
    this.orders = null;
    this.ordersError = "";
    this.living = null;
    this.livingLoading = this.livingBusy = this.livingActionDone = false;
    this.livingError = this.livingActionError = "";
    this.changed();
  }

  async refreshLiving() {
    if (!this.token || this.livingLoading || this.livingBusy) return;
    const version = this.accountVersion;
    this.livingLoading = true;
    this.changed();
    try {
      const started = this.now();
      const response = await this.api.living(this.token);
      const view = readLiving(response, Math.round((started + this.now()) / 2));
      if (version !== this.accountVersion) return;
      if (!view) throw new ApiError(200, "request_failed");
      this.living = view;
      this.livingError = "";
    } catch (error) {
      if (version !== this.accountVersion) return;
      if (unauthorized(error)) this.signOut("session_expired");
      else {
        const code = codeFor(error);
        this.livingError = code === "request_failed" && error instanceof ApiError && [404, 405].includes(error.status)
          ? "living_unavailable" : code;
      }
    } finally {
      if (version === this.accountVersion) {
        this.livingLoading = false;
        this.changed();
      }
    }
  }

  async performLiving(action: LivingAction) {
    if (!this.token || !this.living || this.livingLoading || this.livingBusy || this.livingError) return;
    const version = this.accountVersion;
    this.livingBusy = true;
    this.livingActionDone = false;
    this.livingActionError = "";
    this.changed();
    try {
      const started = this.now();
      const response = await this.api.livingAction(this.token, action);
      const view = readLiving(response, Math.round((started + this.now()) / 2));
      if (version !== this.accountVersion) return;
      if (!view) throw new ApiError(200, "request_failed");
      this.living = view;
      this.livingActionDone = true;
    } catch (error) {
      if (version !== this.accountVersion) return;
      if (unauthorized(error)) { this.signOut("session_expired"); return; }
      const code = codeFor(error);
      this.livingActionError = error instanceof ApiError && error.status >= 400 && error.status < 500 && code !== "request_failed"
        ? action.action === "buy-used" && code === "price_out_of_band" ? "used_price_changed" : code
        : "living_action_unknown";
    } finally {
      if (version === this.accountVersion) {
        this.livingBusy = false;
        if (this.livingActionDone || this.livingActionError === "living_action_unknown") {
          this.invalidateAccountData();
          void this.refreshAccountData();
        }
        if (this.livingActionError === "living_action_unknown") await this.refreshLiving();
        else this.changed();
      }
    }
  }

  poll() {
    if (!this.streamActive) return this.refresh();
    if (this.chartNeedsRetry() || (this.market?.revision === undefined && !this.chartRequest)) return this.loadChart();
  }

  async refresh(forceChart = false) {
    if (this.disposed) return;
    const { chart } = await this.loadMarket();
    // Poll even unchanged prices if the server cannot tell us about same-hour fills.
    const chartRead = chart ?? (forceChart || this.market?.revision === undefined
      ? this.chartRequest ?? this.loadChart() : undefined);
    await Promise.all([chartRead, this.refreshAccountData()]);
  }

  private olderSnapshot(market: Market) {
    const previous = this.market;
    if (!previous || market.hour > previous.hour) return false;
    if (market.hour < previous.hour) return true;
    return market.revision != null && previous.revision != null && market.revision !== previous.revision
      ? market.revision < previous.revision && market.serverTime <= previous.serverTime
      : market.serverTime < previous.serverTime;
  }

  private applyMarket(market: Market) {
    const previous = this.market;
    const chartChanged = market.hour !== previous?.hour || market.revision !== previous?.revision
      || quoteFor(market, this.category)?.price !== quoteFor(previous, this.category)?.price;
    this.market = market;
    if (this.chart && this.chart.day < Math.floor(market.hour / 24)) {
      this.chart = null;
      this.chartError = "";
    }
    this.marketError = "";
    this.changed();
    return chartChanged;
  }

  private loadMarket() {
    if (this.marketRequest) return this.marketRequest;
    const started = this.now();
    const pushVersion = this.pushVersion;
    this.marketRequest = this.api.market().then((market) => {
      if (this.disposed || this.olderSnapshot(market)) return {};
      // If HTTP and a concurrent push are tied, keep the push.
      if (pushVersion !== this.pushVersion && this.market && market.hour === this.market.hour
        && market.serverTime === this.market.serverTime && (market.revision ?? 0) <= (this.market.revision ?? 0)) return {};
      const finished = this.now();
      this.serverOffset = market.serverTime - (started + finished) / 2;
      this.measuredOffset = true;
      return { chart: this.applyMarket(market) || this.chartNeedsRetry() ? this.loadChart() : undefined };
    }, () => {
      if (this.disposed || this.streamActive || pushVersion !== this.pushVersion) return {};
      this.marketError = "request_failed";
      this.changed();
      return { chart: this.chartNeedsRetry() ? this.loadChart() : undefined };
    }).finally(() => { this.marketRequest = null; });
    return this.marketRequest;
  }

  refreshTradeHistory() { return this.loadTradeHistory(0); }

  nextTradePage() {
    const offset = this.tradeHistory?.nextOffset;
    if (!this.tradeHistoryBusy && offset != null) return this.loadTradeHistory(offset);
  }

  previousTradePage() {
    if (!this.tradeHistoryBusy && this.tradeHistoryOffset > 0) {
      return this.loadTradeHistory(Math.max(0, this.tradeHistoryOffset - tradePageSize));
    }
  }

  private async loadTradeHistory(offset: number) {
    if (!this.token) return;
    const version = ++this.tradeHistoryVersion;
    this.tradeHistoryBusy = true;
    this.tradeHistoryError = "";
    this.changed();
    try {
      const page = await this.api.portfolioTrades(this.token, offset);
      if (version !== this.tradeHistoryVersion) return;
      this.tradeHistory = page;
      this.tradeHistoryOffset = offset;
    } catch (error) {
      if (version !== this.tradeHistoryVersion) return;
      if (unauthorized(error)) this.signOut("session_expired");
      else this.tradeHistoryError = "request_failed";
    } finally {
      if (version === this.tradeHistoryVersion) {
        this.tradeHistoryBusy = false;
        this.changed();
      }
    }
  }

  private invalidateAccountData() {
    this.accountDataVersion++;
    this.accountDataRequest = null;
    this.accountDataDirty = false;
  }

  refreshAccountData() {
    if (!this.token) return;
    if (this.accountDataRequest) {
      this.accountDataDirty = true;
      return this.accountDataRequest;
    }
    const version = this.accountDataVersion;
    const token = this.token;
    const load = async <T>(request: () => Promise<T>, apply: (data: T) => void, fail: () => void) => {
      try {
        const data = await request();
        if (version !== this.accountDataVersion) return;
        apply(data);
      } catch (error) {
        if (version !== this.accountDataVersion) return;
        if (unauthorized(error)) { this.signOut("session_expired"); return; }
        fail();
      }
      this.changed();
    };
    this.accountDataRequest = Promise.all([
      load(() => this.api.portfolio(token), (portfolio) => {
        this.portfolio = portfolio;
        this.portfolioError = "";
      }, () => { this.portfolioError = "request_failed"; }),
      load(() => this.api.orders(token), (orders) => {
        this.orders = orders;
        this.ordersError = "";
      }, () => { this.ordersError = "request_failed"; }),
    ]).then(() => {
      if (version !== this.accountDataVersion) return;
      this.accountDataRequest = null;
      // Collapse pushes while a read is in flight into one follow-up read.
      if (this.accountDataDirty) {
        this.accountDataDirty = false;
        void this.refreshAccountData();
      }
    });
    return this.accountDataRequest;
  }

  selectCategory(category: Category) {
    if (this.orderBusy) return;
    if (category !== this.category) {
      this.category = category;
      this.chart = null;
      this.chartError = "";
      this.chartVersion++;
      this.clearOrderReview();
      this.changed();
    } else if (!this.chartNeedsRetry()) return;
    void this.loadChart();
  }

  private chartNeedsRetry() {
    return !this.chartRequest && (!this.chart || !!this.chartError);
  }

  private queueChart() {
    if (this.disposed) return;
    if (this.chartRequest) {
      this.chartDirty = true;
    } else if (this.chartTimer === undefined) {
      // Coalesce push bursts without postponing the read indefinitely.
      this.chartTimer = setTimeout(() => { void this.loadChart(); }, CHART_PUSH_DELAY);
    }
  }

  private loadChart() {
    if (this.disposed) return;
    if (this.chartRequest) {
      this.chartDirty = true;
      return this.chartRequest;
    }
    clearTimeout(this.chartTimer);
    this.chartTimer = undefined;
    const version = this.chartVersion;
    this.chartError = "";
    this.chartRequest = this.api.chart(this.category).then((chart) => {
      if (version !== this.chartVersion) return;
      if (chart.day < Math.floor((this.market?.hour ?? 0) / 24)) {
        if (!this.chartDirty) this.chartError = "request_failed";
        return;
      }
      this.chart = chart;
    }, (error: unknown) => {
      if (version === this.chartVersion) {
        this.chartError = error instanceof ApiError && (error.status === 404 || error.status === 405)
          ? "chart_unavailable" : "request_failed";
      }
    }).finally(() => {
      this.chartRequest = null;
      const dirty = this.chartDirty;
      this.chartDirty = false;
      if (dirty) this.queueChart();
      if (!this.disposed) this.changed();
    });
    this.changed();
    return this.chartRequest;
  }

  selectSide(side: Side) {
    if (this.orderBusy || side === this.orderSide) return;
    this.orderSide = side;
    this.editOrder();
  }

  editOrder() {
    if (this.orderBusy) return;
    this.clearOrderReview();
    this.changed();
  }

  private clearOrderReview() {
    this.orderReview = null;
    this.orderError = "";
    this.lastOrder = null;
  }

  portfolioSellAvailable(category: Category) {
    if (!this.account || this.portfolioError || !this.portfolio) return null;
    return this.portfolio.holdings.find((holding) => holding.category === category)?.availableQuantity ?? 0;
  }

  private validationError({ category, quantity, limitPrice }: OrderTerms, fromPortfolio: boolean) {
    const quote = quoteFor(this.market, category);
    if (this.marketError || !quote) return "market_unavailable";
    if (limitPrice < quote.lowerLimit || limitPrice > quote.upperLimit) return "price_out_of_band";
    if (fromPortfolio) {
      const available = this.portfolioSellAvailable(category);
      if (available === null) return "portfolio_unavailable";
      if (quantity > available) return "insufficient_inventory";
    }
    return "";
  }

  reviewOrder(priceInput: string, quantityInput: string) {
    this.reviewTerms(this.category, this.orderSide, priceInput, quantityInput, false);
  }

  reviewPortfolioSale(category: Category, priceInput: string, quantityInput: string) {
    this.reviewTerms(category, "sell", priceInput, quantityInput, true);
  }

  private reviewTerms(category: Category, side: Side, priceInput: string, quantityInput: string, fromPortfolio: boolean) {
    if (!this.token || this.orderBusy) return;
    const limitPrice = parseLimitPrice(priceInput);
    const quantity = parseQuantity(quantityInput);
    this.clearOrderReview();
    if (limitPrice === undefined || quantity === undefined) {
      this.orderError = "invalid_input";
    } else {
      const terms = { category, side, quantity, limitPrice };
      this.orderError = this.validationError(terms, fromPortfolio);
      if (!this.orderError) this.orderReview = { terms, fromPortfolio };
    }
    this.changed();
  }

  confirmOrder() {
    const review = this.orderReview;
    if (!this.token || !review || this.orderBusy) return;
    this.orderReview = null;
    this.orderError = this.validationError(review.terms, review.fromPortfolio);
    if (this.orderError) { this.changed(); return; }
    return this.sendOrderAction((token, time) => this.api.placeOrder(token, { ...review.terms, ...time }));
  }

  cancelOrder(id: OrderId) {
    if (!this.token || this.orderBusy || this.ordersError || !this.orders?.some((order) => order.id === id)) return;
    this.orderReview = null;
    return this.sendOrderAction((token, time) => this.api.cancelOrder(token, id, time));
  }

  private async sendOrderAction(send: (token: string, time: RequestTime) => Promise<Order>) {
    const market = this.market;
    this.lastOrder = null;
    if (!market || this.marketError) {
      this.orderError = "market_unavailable";
      this.changed();
      return;
    }
    const token = this.token;
    const version = this.accountVersion;
    const time = { sentAt: Math.round(this.now() + this.serverOffset), gameDay: Math.floor(market.hour / 24) };
    this.orderBusy = true;
    this.orderError = "";
    this.changed();
    try {
      const order = await send(token, time);
      if (version === this.accountVersion) this.lastOrder = order;
    } catch (error) {
      if (version !== this.accountVersion) return;
      if (unauthorized(error)) { this.signOut("session_expired"); return; }
      const code = codeFor(error);
      this.orderError = error instanceof ApiError && error.status >= 400 && error.status < 500 && code !== "request_failed"
        ? code : "order_unknown";
    } finally {
      if (version === this.accountVersion) {
        // Reads started before the mutation may contain pre-mutation balances and orders.
        this.invalidateAccountData();
        const accountData = this.refreshAccountData();
        const history = this.lastOrder || this.orderError === "order_unknown" ? this.refreshTradeHistory() : undefined;
        await this.marketRequest;
        if (version === this.accountVersion) await Promise.all([accountData, this.loadMarket()]);
        if (version === this.accountVersion) {
          this.orderBusy = false;
          this.changed();
        }
        await history;
      }
    }
  }
}
