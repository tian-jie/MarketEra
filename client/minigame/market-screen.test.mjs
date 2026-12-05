import assert from "node:assert/strict";
import test from "node:test";
import { ApiError } from "./assets/scripts/api.ts";
import { MarketScreen } from "./assets/scripts/market-screen.ts";
import { depthRows, quoteFor } from "./assets/scripts/view.ts";

const base = "https://market.example";
const key = `marketera-session:${base}`;
const account = { username: "merchant" };
const session = { ...account, token: "token" };
const holding = { category: "grain", quantity: 3, availableQuantity: 3, totalCost: 3000, averageCost: 1000, bid: 998, marketValue: 2994, unrealizedPnl: -6, unrealizedPnlPercent: -0.2 };
const portfolio = { cash: 10_000, availableCash: 10_000, holdings: [holding] };
const tradePage = (hour, nextOffset = null) => ({
  trades: [{ category: "grain", side: "buy", quantity: 1, hour, price: 1000, total: 1000, fee: 50, cash: 9000, realizedPnl: null }],
  nextOffset,
});
const quote = { category: "grain", price: 999, bid: 998, ask: 1000, previousClose: 999, lowerLimit: 800, upperLimit: 1200, open: 1000, close: null };
const market = { hour: 10, serverTime: 1500, phase: "continuous", quotes: [quote] };
const openOrder = { id: 7, category: "grain", side: "buy", quantity: 3, limitPrice: 1001, remaining: 3, status: "open", hour: 10 };
const chart = (category, day = 0, high = 1000) => ({
  category, day, previousClose: 1000,
  intraday: [{ hour: 10, price: 999 }], candles: [{ day, open: 1000, high, low: 999, close: 999 }],
});
const credentials = { username: " merchant ", password: " pass " };

function setup(overrides, token, stream, now = () => 1000) {
  const tokens = new Map(token ? [[key, token]] : []);
  const storage = { getItem: (key) => tokens.get(key) ?? null, setItem: (key, value) => tokens.set(key, value), removeItem: (key) => tokens.delete(key) };
  const screen = new MarketScreen({
    session: async () => account, login: async () => session, register: async () => session,
    market: async () => market, chart: async (category) => chart(category), portfolio: async () => portfolio,
    orders: async () => [], portfolioTrades: async () => ({ trades: [], nextOffset: null }),
    ...overrides,
  }, storage, `${base}/`, () => {}, stream, now);
  return { screen, tokens };
}

const tick = () => new Promise(setImmediate);

test("guest sees public market and charts without calling authenticated endpoints", async () => {
  const fail = async () => assert.fail("guest used an authenticated endpoint");
  const { screen } = setup({ session: fail, portfolio: fail, portfolioTrades: fail, orders: fail, placeOrder: fail, cancelOrder: fail });
  await screen.start();
  await screen.refreshTradeHistory();
  screen.reviewOrder("10", "1");
  screen.reviewPortfolioSale("grain", "10", "1");
  await screen.confirmOrder();
  await screen.cancelOrder(7);
  assert.equal(screen.portfolioSellAvailable("grain"), null);
  assert.equal(screen.account, null);
  assert.equal(screen.pendingOrder, null);
  assert.equal(screen.market, market);
  assert.deepEqual(screen.chart, chart("grain"));
});

test("depth changes arrive in the market snapshots used by polling and push", async (t) => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const { connect, connections } = recordConnections();
  const snapshot = (revision, quantity) => ({ ...market, revision, quotes: [
    { ...quote, bids: [{ price: 998, quantity }] },
    { ...quote, category: "cloth", asks: [{ price: 1000, quantity: 12 }] },
  ] });
  let current = snapshot(1, 10);
  let marketReads = 0;
  let chartReads = 0;
  const { screen } = setup({
    market: async () => { marketReads++; return current; },
    chart: async (category) => { chartReads++; return chart(category); },
  }, undefined, connect);
  t.after(() => screen.dispose());
  const bidQuantity = () => depthRows(quoteFor(screen.market, "grain"), "buy")[0].quantity;
  await screen.start();
  assert.equal(bidQuantity(), "10");
  current = snapshot(2, 5);
  await screen.poll();
  assert.equal(bidQuantity(), "5");
  assert.equal(depthRows(quoteFor(screen.market, "cloth"), "sell")[0].quantity, "12");
  assert.equal(connections.length, 0);
  await screen.authenticate("login", credentials);
  connections[0].push(snapshot(3, 2));
  assert.equal(bidQuantity(), "2");
  connections[0].push(current);
  assert.equal(bidQuantity(), "2");
  await screen.poll();
  assert.equal(marketReads, 2);
  assert.equal(chartReads, 2);
  t.mock.timers.tick(500);
  await tick();
  assert.equal(chartReads, 3);
});

test("register/login validates input, sends credentials and persists only the token", async () => {
  const received = [];
  const { screen, tokens } = setup({
    register: async (body) => { received.push(body); throw new ApiError(409, "username_taken"); },
    login: async (body) => { received.push(body); return session; },
  });
  await screen.authenticate("register", { username: " ", password: "" });
  assert.equal(screen.authError, "invalid_input");
  assert.deepEqual(received, []);
  await screen.authenticate("register", credentials);
  assert.equal(screen.authError, "username_taken");
  assert.equal(tokens.size, 0);
  await screen.authenticate("login", credentials);
  assert.deepEqual(received, Array(2).fill({ username: "merchant", password: " pass " }));
  assert.deepEqual([...tokens], [[key, "token"]]);
  assert.deepEqual(screen.account, account);
  assert.equal(screen.portfolio, portfolio);
  screen.signOut();
  assert.equal(tokens.size, 0);
  assert.equal(screen.account, null);
  assert.equal(screen.portfolio, null);
});

test("successful account creation sets the account and saves the session", async () => {
  const { screen, tokens } = setup();
  await screen.authenticate("register", credentials);
  assert.deepEqual(screen.account, account);
  assert.equal(tokens.get(key), session.token);
});

test("saved token is validated and transient errors preserve it for retry", async () => {
  let requests = 0;
  const { screen, tokens } = setup({ session: async (token) => {
    assert.equal(token, "saved-token");
    if (++requests === 1) throw new Error("offline");
    return account;
  } }, "saved-token");
  await screen.start();
  assert.equal(screen.account, null);
  assert.equal(screen.canRetrySession, true);
  assert.equal(tokens.get(key), "saved-token");
  await screen.restoreSession();
  assert.equal(screen.account, account);
  assert.equal(screen.canRetrySession, false);
  assert.equal(screen.portfolio, portfolio);
});

test("unauthorized saved session, portfolio or orders is cleared", async () => {
  const reject = async () => { throw new ApiError(401, "unauthorized"); };
  for (const endpoint of ["session", "portfolio", "orders"]) {
    const { screen, tokens } = setup({ [endpoint]: reject }, "expired");
    await screen.start();
    assert.equal(screen.account, null);
    assert.equal(screen.portfolio, null);
    assert.equal(screen.authError, "session_expired");
    assert.equal(tokens.size, 0);
  }
});

test("review and confirmation place exact limit terms even with no bid or ask", async () => {
  const requests = [];
  let active = [];
  const reserved = { ...portfolio, availableCash: 6900 };
  const { screen } = setup({
    market: async () => ({ ...market, phase: "closed", quotes: [{ ...quote, bid: null, ask: null }] }),
    orders: async () => active,
    portfolio: async () => active.length ? reserved : portfolio,
    placeOrder: async (token, terms) => {
      requests.push([token, terms]);
      const queued = { ...openOrder, status: "queued" };
      active = [queued];
      return queued;
    },
  }, "token");
  await screen.start();
  await screen.confirmOrder();
  screen.reviewOrder("10.01", "3");
  assert.deepEqual(screen.pendingOrder, { category: "grain", side: "buy", quantity: 3, limitPrice: 1001 });
  assert.deepEqual(requests, []);
  await screen.confirmOrder();
  await screen.confirmOrder();
  assert.deepEqual(requests, [["token", { category: "grain", side: "buy", quantity: 3, limitPrice: 1001, sentAt: 1500, gameDay: 0 }]]);
  assert.equal(screen.lastOrder.status, "queued");
  assert.equal(screen.pendingOrder, null);
  assert.equal(screen.orders, active);
  assert.equal(screen.portfolio, reserved);
});

test("a portfolio sale uses the selected holding's commodity without changing the market form", async () => {
  const requests = [];
  const clothQuote = { ...quote, category: "cloth", bid: null };
  let clothHolding = { ...holding, category: "cloth", availableQuantity: 2 };
  const { screen } = setup({
    market: async () => ({ ...market, phase: "closed", quotes: [quote, clothQuote] }),
    portfolio: async () => ({ ...portfolio, holdings: [holding, clothHolding] }),
    placeOrder: async (token, order) => {
      requests.push([token, order]);
      clothHolding = { ...clothHolding, availableQuantity: 0 };
      return { ...openOrder, ...order, remaining: order.quantity, status: "queued" };
    },
  }, "token");
  await screen.start();
  assert.equal(screen.portfolioSellAvailable("cloth"), 2);
  screen.reviewPortfolioSale("cloth", "10.01", "2");
  const terms = { category: "cloth", side: "sell", limitPrice: 1001, quantity: 2 };
  assert.deepEqual(screen.pendingOrder, terms);
  assert.deepEqual(requests, []);
  const submit = screen.confirmOrder();
  await screen.confirmOrder();
  await submit;
  assert.deepEqual(requests, [["token", { ...terms, sentAt: 1500, gameDay: 0 }]]);
  assert.equal(screen.lastOrder.status, "queued");
  assert.equal(screen.portfolioSellAvailable("cloth"), 0);
  assert.deepEqual([screen.category, screen.orderSide], ["grain", "buy"]);
});

test("portfolio sale rejects frozen or unavailable inventory at review and at confirmation", async () => {
  let available = 1;
  let fail = false;
  const { screen } = setup({
    portfolio: async () => {
      if (fail) throw new Error("offline");
      return { ...portfolio, holdings: [{ ...holding, availableQuantity: available }] };
    },
    placeOrder: async () => assert.fail("invalid sale reached the server"),
  }, "token");
  await screen.start();
  assert.equal(screen.portfolioSellAvailable("iron"), 0);
  for (const [price, quantity, error] of [
    ["10", "2", "insufficient_inventory"], ["10", "0", "invalid_input"], ["12.01", "1", "price_out_of_band"],
  ]) {
    screen.reviewPortfolioSale("grain", price, quantity);
    assert.equal(screen.orderError, error);
    assert.equal(screen.pendingOrder, null);
    await screen.confirmOrder();
  }

  for (const unavailable of [false, true]) {
    fail = false;
    available = 1;
    await screen.refreshAccountData();
    screen.reviewPortfolioSale("grain", "10", "1");
    assert.equal(screen.pendingOrder.quantity, 1);
    fail = unavailable;
    available = 0;
    await screen.refreshAccountData();
    assert.equal(screen.portfolioSellAvailable("grain"), unavailable ? null : 0);
    await screen.confirmOrder();
    assert.equal(screen.orderError, unavailable ? "portfolio_unavailable" : "insufficient_inventory");
    assert.equal(screen.pendingOrder, null);
  }
});

test("invalid inputs cannot be confirmed; edits and band changes invalidate review", async () => {
  let current = market;
  const { screen } = setup({ market: async () => current, placeOrder: async () => assert.fail("unexpected submit") }, "token");
  await screen.start();
  for (const [price, qty, error] of [["10.001", "1", "invalid_input"], ["10", "1.5", "invalid_input"], ["12.01", "1", "price_out_of_band"]]) {
    screen.reviewOrder(price, qty);
    assert.equal(screen.orderError, error);
    assert.equal(screen.pendingOrder, null);
    await screen.confirmOrder();
  }
  screen.reviewOrder("10", "1");
  screen.editOrder();
  assert.equal(screen.pendingOrder, null);
  screen.reviewOrder("10", "1");
  screen.selectSide("sell");
  assert.equal(screen.pendingOrder, null);
  screen.reviewOrder("10", "1");
  assert.equal(screen.pendingOrder.side, "sell");
  screen.selectCategory("iron");
  assert.equal(screen.pendingOrder, null);
  screen.selectCategory("grain");
  screen.reviewOrder("10", "1");
  current = { ...market, serverTime: 1600, quotes: [{ ...quote, lowerLimit: 1001 }] };
  await screen.poll();
  await screen.confirmOrder();
  assert.equal(screen.orderError, "price_out_of_band");
  assert.equal(screen.pendingOrder, null);
});

test("cancel sends timing metadata, ignores duplicate actions, and supersedes pre-cancel reads", async () => {
  let active = [{ ...openOrder, remaining: 1, status: "partial" }];
  let holdRead = false;
  let finishRead;
  let finishCancel;
  const requests = [];
  const { screen } = setup({
    orders: () => holdRead ? new Promise((resolve) => { finishRead = resolve; }) : Promise.resolve(active),
    cancelOrder: (token, id, time) => {
      requests.push([token, id, time]);
      return new Promise((resolve) => { finishCancel = resolve; });
    },
  }, "token");
  await screen.start();
  await tick();
  holdRead = true;
  const oldRead = screen.refreshAccountData();
  await screen.cancelOrder(42);
  const cancel = screen.cancelOrder(7);
  await screen.cancelOrder(7);
  screen.reviewOrder("10", "1");
  assert.equal(screen.pendingOrder, null);
  assert.deepEqual(requests, [["token", 7, { gameDay: 0, sentAt: 1500 }]]);
  holdRead = false;
  const old = active;
  active = [];
  finishCancel({ ...old[0], status: "cancelled" });
  await cancel;
  assert.equal(screen.lastOrder.status, "cancelled");
  assert.deepEqual(screen.orders, []);
  finishRead(old);
  await oldRead;
  assert.deepEqual(screen.orders, []);
});

test("an ambiguous submission refreshes orders, balance and fills without resending", async () => {
  let submissions = 0;
  const refreshed = tradePage(11);
  const { screen } = setup({
    portfolio: async () => submissions ? { ...portfolio, cash: 8950 } : portfolio,
    portfolioTrades: async () => refreshed,
    orders: async () => submissions ? [openOrder] : [],
    placeOrder: async () => { submissions++; throw new Error("connection lost"); },
  }, "token");
  await screen.start();
  screen.reviewOrder("10.01", "3");
  await screen.confirmOrder();
  await screen.confirmOrder();
  assert.equal(submissions, 1);
  assert.equal(screen.orderError, "order_unknown");
  assert.equal(screen.pendingOrder, null);
  assert.deepEqual(screen.orders, [openOrder]);
  assert.equal(screen.portfolio.cash, 8950);
  assert.equal(screen.tradeHistory, refreshed);
});

test("trade history uses server offsets, retains the visible page on error, and retries", async () => {
  const offsets = [];
  const recent = tradePage(25, 20);
  const older = tradePage(5);
  const { screen } = setup({ portfolioTrades: async (token, offset) => {
    assert.equal(token, "token");
    offsets.push(offset);
    if (offsets.length === 2) throw new Error("offline");
    return offset === 0 ? recent : older;
  } }, "token");
  await screen.start();
  assert.deepEqual(offsets, []);
  await screen.refreshTradeHistory();
  await screen.previousTradePage();
  assert.equal(screen.tradeHistory, recent);
  await screen.nextTradePage();
  assert.equal(screen.tradeHistoryError, "request_failed");
  assert.equal(screen.tradeHistory, recent);
  assert.equal(screen.tradeHistoryOffset, 0);
  const pending = screen.nextTradePage();
  assert.equal(screen.tradeHistoryBusy, true);
  await screen.nextTradePage();
  await pending;
  assert.equal(screen.tradeHistoryBusy, false);
  assert.equal(screen.tradeHistoryError, "");
  assert.equal(screen.tradeHistory, older);
  assert.equal(screen.tradeHistoryOffset, 20);
  await screen.nextTradePage();
  await screen.previousTradePage();
  assert.equal(screen.tradeHistory, recent);
  assert.equal(screen.tradeHistoryOffset, 0);
  assert.deepEqual(offsets, [0, 20, 20, 0]);
});

test("an order fill reloads newest history and invalidates earlier page requests", async () => {
  const recent = tradePage(10, 20);
  const updated = tradePage(11, 20);
  let finishOlder;
  let traded = false;
  const { screen } = setup({
    portfolioTrades: (_, offset) => offset === 0 ? Promise.resolve(traded ? updated : recent)
      : new Promise((resolve) => { finishOlder = resolve; }),
    placeOrder: async () => {
      traded = true;
      return { ...openOrder, quantity: 1, limitPrice: 1000, remaining: 0, status: "filled" };
    },
  }, "token");
  await screen.start();
  await screen.refreshTradeHistory();
  const older = screen.nextTradePage();
  screen.reviewOrder("10", "1");
  await screen.confirmOrder();
  finishOlder(tradePage(5));
  await older;
  assert.equal(screen.tradeHistory, updated);
  assert.equal(screen.tradeHistoryOffset, 0);
});

test("trade history is cleared on sign-out and late pages cannot cross accounts", async () => {
  let finishOlder;
  const { screen } = setup({ portfolioTrades: (_, offset) => offset === 0 ? Promise.resolve(tradePage(10, 20))
    : new Promise((resolve) => { finishOlder = resolve; }) }, "token");
  await screen.start();
  await screen.refreshTradeHistory();
  const older = screen.nextTradePage();
  screen.signOut();
  await screen.authenticate("login", credentials);
  finishOlder(tradePage(5));
  await older;
  assert.equal(screen.tradeHistory, null);
  assert.equal(screen.tradeHistoryBusy, false);
  assert.equal(screen.tradeHistoryOffset, 0);
});

test("unauthorized trade history expires the session", async () => {
  const { screen, tokens } = setup({ portfolioTrades: async () => { throw new ApiError(401, "unauthorized"); } }, "token");
  await screen.start();
  await screen.refreshTradeHistory();
  assert.equal(screen.account, null);
  assert.equal(screen.authError, "session_expired");
  assert.equal(tokens.size, 0);
});

test("rapid commodity switches discard the old chart and fetch only the final selected commodity", async (t) => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const pending = [];
  const { screen } = setup({
    chart: (category) => new Promise((resolve) => pending.push({ category, resolve })),
  });
  t.after(() => screen.dispose());
  const startup = screen.start();
  await tick();
  assert.equal(pending[0].category, "grain");
  screen.selectCategory("cloth");
  screen.selectCategory("iron");
  assert.equal(screen.chart, null);
  assert.equal(pending.length, 1);
  pending.shift().resolve(chart("grain"));
  await startup;
  assert.equal(screen.chart, null);
  t.mock.timers.tick(500);
  assert.equal(pending[0].category, "iron");
  pending.shift().resolve(chart("iron"));
  await tick();
  assert.equal(screen.chart.category, "iron");
});

test("late portfolio and order responses cannot cross sign-out", async () => {
  let finishPortfolio;
  let finishOrders;
  const { screen } = setup({
    portfolio: () => new Promise((resolve) => { finishPortfolio = () => resolve(portfolio); }),
    orders: () => new Promise((resolve) => { finishOrders = () => resolve([openOrder]); }),
  }, "token");
  const startup = screen.start();
  await tick();
  screen.signOut();
  finishPortfolio();
  finishOrders();
  await startup;
  assert.equal(screen.portfolio, null);
  assert.equal(screen.orders, null);
});

function recordConnections() {
  const connections = [];
  const connect = (token, push, disconnect) => {
    const connection = { token, push, disconnect, closed: false };
    connections.push(connection);
    return () => { connection.closed = true; };
  };
  return { connect, connections };
}

test("stream starts after login, suspends polling after first snapshot and reconnects with a delay", async (t) => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const { connect, connections } = recordConnections();
  let reads = 0;
  const { screen } = setup({ market: async () => { reads++; return market; } }, undefined, connect);
  t.after(() => screen.dispose());
  await screen.start();
  await screen.poll();
  assert.equal(reads, 2);
  assert.equal(connections.length, 0);
  await screen.authenticate("login", credentials);
  const [first] = connections;
  assert.equal(first.token, "token");
  await screen.poll();
  first.push(market);
  await screen.poll();
  assert.equal(reads, 3);
  first.disconnect();
  assert.equal(first.closed, true);
  await screen.poll();
  assert.equal(reads, 4);
  t.mock.timers.tick(2_999);
  assert.equal(connections.length, 1);
  t.mock.timers.tick(1);
  assert.equal(connections.length, 2);
  const second = connections[1];
  second.push({ ...market, hour: 11 });
  screen.signOut();
  assert.equal(second.closed, true);
  second.push({ ...market, hour: 12 });
  assert.equal(screen.market.hour, 11);
  second.disconnect();
  t.mock.timers.tick(20_000);
  assert.equal(connections.length, 2);
});

test("handshake timeout closes the stream and disposal cancels reconnect without logging out", async (t) => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const { connect, connections } = recordConnections();
  const { screen, tokens } = setup({}, "token", connect);
  t.after(() => screen.dispose());
  await screen.start();
  t.mock.timers.tick(10_000);
  assert.equal(connections[0].closed, true);
  screen.dispose();
  t.mock.timers.tick(10_000);
  assert.equal(connections.length, 1);
  assert.equal(tokens.get(key), "token");
});

test("stream closure caused by an invalid session signs out instead of reconnecting", async (t) => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const { connect, connections } = recordConnections();
  let sessionValid = true;
  const { screen, tokens } = setup({ session: async () => {
    if (!sessionValid) throw new ApiError(401, "unauthorized");
    return account;
  } }, "token", connect);
  t.after(() => screen.dispose());
  await screen.start();
  sessionValid = false;
  connections[0].disconnect();
  await tick();
  assert.equal(screen.authError, "session_expired");
  assert.equal(tokens.size, 0);
  t.mock.timers.tick(10_000);
  assert.equal(connections.length, 1);
});

test("a pushed day rollover clears the old chart and rejects an earlier HTTP snapshot and chart response", async (t) => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const { connect, connections } = recordConnections();
  let completeMarket;
  const pendingCharts = [];
  let reads = 0;
  const { screen } = setup({
    market: () => {
      reads++;
      return reads <= 2 ? Promise.resolve({ ...market, revision: 1 })
        : new Promise((resolve) => { completeMarket = resolve; });
    },
    chart: (category) => new Promise((resolve) => pendingCharts.push((day) => resolve(chart(category, day)))),
  }, "token", connect);
  t.after(() => screen.dispose());
  const startup = screen.start();
  await tick();
  pendingCharts.shift()(0);
  await startup;
  assert.equal(screen.chart.day, 0);
  const manual = screen.refresh(true);
  await tick();
  assert.equal(pendingCharts.length, 1);
  const polling = screen.poll();
  const push = { ...market, hour: 24, serverTime: 2000, revision: 2, quotes: [{ ...quote, ask: 1300 }] };
  connections[0].push(push);
  assert.equal(screen.chart, null);
  completeMarket({ ...market, hour: 24, serverTime: 2000, revision: 1 });
  pendingCharts.shift()(0);
  await Promise.all([manual, polling]);
  assert.equal(screen.market, push);
  assert.equal(screen.chart, null);
  t.mock.timers.tick(500);
  pendingCharts.shift()(1);
  await tick();
  assert.equal(screen.chart.day, 1);
  connections[0].push({ ...market, hour: 23, serverTime: 2100 });
  assert.equal(screen.market, push);
});

test("same-hour revisions refresh OHLC and turnover even when the last price is unchanged, coalescing in-flight updates", async (t) => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  const { connect, connections } = recordConnections();
  const pending = [];
  let reads = 0;
  const { screen } = setup({
    market: async () => ({ ...market, revision: 1 }),
    chart: (category) => ++reads === 1 ? Promise.resolve(chart(category))
      : new Promise((resolve) => pending.push((high, buy) => {
        const result = chart(category, 0, high);
        const turnover = { buy, sell: 0, auction: 0 };
        resolve({ ...result, turnover, candles: [{ ...result.candles[0], turnover }] });
      })),
  }, "token", connect);
  t.after(() => screen.dispose());
  await screen.start();
  const push = (revision) => connections[0].push({ ...market, revision });
  push(2);
  push(3);
  push(4);
  assert.equal(reads, 1);
  t.mock.timers.tick(500);
  assert.equal(reads, 2);
  push(5);
  push(6);
  t.mock.timers.tick(500);
  assert.equal(reads, 2);
  pending.shift()(1040, 1020);
  await tick();
  assert.equal(screen.chart.candles[0].high, 1040);
  assert.equal(screen.chart.turnover.buy, 1020);
  t.mock.timers.tick(500);
  assert.equal(reads, 3);
  pending.shift()(1040, 2040);
  await tick();
  assert.equal(screen.chart.candles[0].high, 1040);
  assert.equal(screen.chart.turnover.buy, 2040);
  assert.equal(screen.chart.candles[0].turnover.buy, 2040);
  push(6);
  t.mock.timers.tick(500);
  assert.equal(reads, 3);
});

test("without revisions, the existing poll picks up chart changes even if the quote stays the same", async (t) => {
  const { connect, connections } = recordConnections();
  let high = 1000;
  let marketReads = 0;
  const { screen } = setup({
    market: async () => { marketReads++; return market; },
    chart: async (category) => chart(category, 0, high),
  }, "token", connect);
  t.after(() => screen.dispose());
  await screen.start();
  high = 1010;
  await screen.poll();
  assert.equal(screen.chart.candles[0].high, 1010);
  connections[0].push(market);
  high = 1020;
  await screen.poll();
  assert.equal(screen.chart.candles[0].high, 1020);
  assert.equal(marketReads, 2);
});

test("missing chart endpoints are distinct from empty data, and refresh failures preserve current-day data", async () => {
  let reply = new ApiError(404, "request_failed");
  const { screen } = setup({ chart: async () => {
    if (reply instanceof Error) throw reply;
    return reply;
  } });
  await screen.start();
  assert.equal(screen.chart, null);
  assert.equal(screen.chartError, "chart_unavailable");
  reply = { ...chart("grain"), intraday: [], candles: [] };
  await screen.poll();
  assert.equal(screen.chart, reply);
  assert.equal(screen.chartError, "");
  const empty = reply;
  reply = new ApiError(503, "request_failed");
  await screen.refresh(true);
  assert.equal(screen.chart, empty);
  assert.equal(screen.chartError, "request_failed");
});

test("order uses the reviewed price, latest game day and HTTP midpoint; stale requests require a fresh review", async (t) => {
  const { connect, connections } = recordConnections();
  let localTime = 1000;
  const orders = [];
  let current = { ...market, hour: 23, serverTime: 1500 };
  const { screen } = setup({
    market: async () => { localTime += 200; return current; },
    placeOrder: async (_, order) => { orders.push(order); throw new ApiError(409, "stale_request"); },
  }, "token", connect, () => localTime);
  t.after(() => screen.dispose());
  await screen.start();
  screen.reviewOrder("10", "3");
  localTime = 1300;
  connections[0].push({ ...current, hour: 24, serverTime: 1750, quotes: [{ ...quote, ask: 1100 }] });
  localTime = 1400;
  current = { ...current, hour: 25, serverTime: 1900 };
  await screen.confirmOrder();
  assert.deepEqual(orders, [{ category: "grain", side: "buy", quantity: 3, limitPrice: 1000, gameDay: 1, sentAt: 1800 }]);
  assert.equal(screen.orderError, "stale_request");
  assert.equal(screen.market.hour, 25);
  assert.equal(screen.pendingOrder, null);
  await screen.confirmOrder();
  assert.equal(orders.length, 1);
});

test("push provides a clock estimate if the initial GET is unavailable", async (t) => {
  const { connect, connections } = recordConnections();
  let localTime = 1000;
  let order;
  const { screen } = setup({
    market: async () => { throw new Error("offline"); },
    placeOrder: async (_, value) => { order = value; throw new ApiError(409, "insufficient_cash"); },
  }, "token", connect, () => localTime);
  t.after(() => screen.dispose());
  await screen.start();
  connections[0].push({ ...market, hour: 48, serverTime: 5000 });
  screen.reviewOrder("10", "1");
  localTime = 1125;
  await screen.confirmOrder();
  assert.equal(order.sentAt, 5125);
  assert.equal(order.gameDay, 2);
});


test("same-hour pushes refresh private data, coalescing overlapping reads; HTTP fallback picks up more changes", async (t) => {
  const { connect, connections } = recordConnections();
  let current = market;
  let active = [openOrder];
  let cash = portfolio.availableCash;
  let finishOrders;
  let holdRead = false;
  let portfolioReads = 0;
  let orderReads = 0;
  const { screen } = setup({
    market: async () => current,
    portfolio: async () => { portfolioReads++; return { ...portfolio, availableCash: cash }; },
    orders: () => {
      orderReads++;
      const result = active;
      return holdRead ? new Promise((resolve) => { finishOrders = () => resolve(result); }) : Promise.resolve(result);
    },
  }, "token", connect);
  t.after(() => screen.dispose());
  await screen.start();
  await tick();
  const [stream] = connections;
  const initialReads = orderReads;
  holdRead = true;
  stream.push({ ...market, phase: "auction", serverTime: 1600 });
  active = [{ ...openOrder, status: "partial", remaining: 1 }];
  cash = 8000;
  stream.push({ ...market, phase: "auction", serverTime: 1700 });
  stream.push({ ...market, phase: "auction", serverTime: 1800 });
  assert.equal(orderReads, initialReads + 1);
  holdRead = false;
  finishOrders();
  await tick();
  assert.equal(orderReads, initialReads + 2);
  assert.equal(portfolioReads, orderReads);
  assert.equal(screen.orders[0].remaining, 1);
  assert.equal(screen.portfolio.availableCash, 8000);
  stream.push({ ...market, serverTime: 1799 });
  assert.equal(orderReads, initialReads + 2);
  assert.equal(screen.market.phase, "auction");
  stream.disconnect();
  current = { ...market, quotes: [{ ...quote, bid: null }], serverTime: 1900 };
  active = [];
  cash = 9000;
  await screen.poll();
  assert.equal(screen.market, current);
  assert.deepEqual(screen.orders, []);
  assert.equal(screen.portfolio.availableCash, 9000);
});
