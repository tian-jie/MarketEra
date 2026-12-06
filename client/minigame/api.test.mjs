import assert from "node:assert/strict";
import test from "node:test";
import { ApiError, createApi, isMarket, isMarketChart, resolveApiBaseUrl } from "./assets/scripts/api.ts";

test("only the Docker page marker overrides the saved Creator API URL", (t) => {
  for (const key of ["document", "location"]) {
    const descriptor = Object.getOwnPropertyDescriptor(globalThis, key);
    t.after(() => descriptor ? Object.defineProperty(globalThis, key, descriptor) : delete globalThis[key]);
  }
  const local = "http://127.0.0.1:5000";
  const origin = "https://market.example:8443";
  globalThis.location = { origin };
  globalThis.document = { querySelector: () => null };
  assert.equal(resolveApiBaseUrl(` ${local} `), local);
  assert.equal(resolveApiBaseUrl(""), origin);
  globalThis.document.querySelector = (selector) => {
    assert.equal(selector, 'meta[name="marketera-api"][content="same-origin"]');
    return {};
  };
  assert.equal(resolveApiBaseUrl(local), origin);
  delete globalThis.document;
  delete globalThis.location;
  assert.equal(resolveApiBaseUrl("https://wechat-api.example"), "https://wechat-api.example");
});

test("account and market requests follow the backend contract", async (t) => {
  const credentials = { username: "merchant", password: "a password" };
  const account = { username: credentials.username };
  const session = { ...account, token: "account-token" };
  const portfolio = { cash: 10_000, availableCash: 8_000, holdings: [
    { category: "cloth", quantity: 3, availableQuantity: 2, totalCost: 3001, averageCost: 3001 / 3, bid: 998, marketValue: 2994, unrealizedPnl: -7, unrealizedPnlPercent: -700 / 3001 },
    { category: "iron", quantity: 1, availableQuantity: 1, totalCost: null, averageCost: null, bid: null, marketValue: 2000, unrealizedPnl: null, unrealizedPnlPercent: null },
  ] };
  const market = { hour: 25, serverTime: 1_767_225_600_000, phase: "auction", quotes: [{ category: "grain", price: 999, bid: null, ask: 1000, bids: [], asks: [{ price: 1000, quantity: 12 }], previousClose: 999, lowerLimit: 900, upperLimit: 1100, open: null, close: null }] };
  const chart = {
    category: "grain", day: 1, previousClose: 999, turnover: { buy: 1000, sell: 0, auction: 2000 },
    intraday: [{ hour: 7, price: 1000, turnover: { buy: 1000, sell: 0, auction: 2000 } }],
    candles: [{ day: 0, open: 1001, high: 1100, low: 950, close: 999, turnover: { buy: 3300, sell: 2850, auction: 0 } }],
  };
  const order = { category: "grain", side: "buy", quantity: 2, limitPrice: 1000, sentAt: market.serverTime, gameDay: 1 };
  const active = { id: "order/1", category: "grain", side: "buy", quantity: 2, limitPrice: 1000, remaining: 1, status: "partial", hour: 25 };
  const cancelled = { ...active, status: "cancelled" };
  const receipt = { category: "grain", side: "buy", quantity: 2, price: 1000, cash: 8000 };
  const tradePage = { trades: [{ ...receipt, hour: 25, total: 2000, fee: 50, realizedPnl: null }], nextOffset: 20 };
  const olderTrades = { trades: [{ ...receipt, side: "sell", hour: 13, total: 2000, fee: null, realizedPnl: 150 }], nextOffset: null };
  const replies = [session, session, account, portfolio, tradePage, olderTrades, market, chart, active, [active], cancelled];
  const calls = [];
  t.mock.method(globalThis, "fetch", async (url, opts) => {
    calls.push([url.replace("https://market.example", ""), opts]);
    return Response.json(replies.shift());
  });
  const api = createApi("https://market.example///");
  assert.deepEqual(await api.register(credentials), session);
  assert.deepEqual(await api.login(credentials), session);
  assert.deepEqual(await api.session(session.token), account);
  assert.deepEqual(await api.portfolio(session.token), portfolio);
  assert.deepEqual(await api.portfolioTrades(session.token), tradePage);
  assert.deepEqual(await api.portfolioTrades(session.token, tradePage.nextOffset), olderTrades);
  assert.deepEqual(await api.market(), market);
  assert.deepEqual(await api.chart("grain"), chart);
  assert.deepEqual(await api.placeOrder(session.token, order), active);
  assert.deepEqual(await api.orders(session.token), [active]);
  const time = { sentAt: order.sentAt, gameDay: order.gameDay };
  assert.deepEqual(await api.cancelOrder(session.token, active.id, time), cancelled);

  const auth = { Authorization: "Bearer account-token" };
  const json = { "Content-Type": "application/json" };
  const get = (headers = {}) => ({ method: "GET", headers });
  const post = (body, headers = {}) => ({ method: "POST", headers: { ...json, ...headers }, body: JSON.stringify(body) });
  assert.deepEqual(calls, [
    ["/accounts", post(credentials)], ["/sessions", post(credentials)], ["/session", get(auth)],
    ["/portfolio", get(auth)], ["/portfolio/trades?offset=0&limit=20", get(auth)], ["/portfolio/trades?offset=20&limit=20", get(auth)],
    ["/market", get()], ["/market/chart?category=grain", get()],
    ["/market/orders", post(order, auth)], ["/market/orders", get(auth)],
    ["/market/orders/order%2F1/cancel", post(time, auth)],
  ]);
});

test("non-success replies preserve HTTP status and machine code, including non-JSON failures", async (t) => {
  const responses = [Response.json({ error: "stale_request" }, { status: 409 }), new Response("Bad gateway", { status: 502 })];
  t.mock.method(globalThis, "fetch", async () => responses.shift());
  const api = createApi("");
  await assert.rejects(api.placeOrder("token", { category: "iron", side: "sell", quantity: 1, limitPrice: 200, sentAt: 123, gameDay: 0 }),
    (error) => error instanceof ApiError && error.status === 409 && error.code === "stale_request");
  await assert.rejects(api.market(), { status: 502, code: "request_failed" });
});

test("authentication distinguishes connectivity, wrong endpoint, server errors, and invalid replies", async (t) => {
  const replies = [new TypeError("Failed to fetch"), new Response(null, { status: 404 }),
    new Response(null, { status: 500 }), Response.json({ username: "merchant" }),
    Response.json({ error: "invalid_credentials" }, { status: 401 })];
  t.mock.method(globalThis, "fetch", async () => {
    const reply = replies.shift();
    if (reply instanceof Error) throw reply;
    return reply;
  });
  const api = createApi("http://127.0.0.1:5000");
  const credentials = { username: "merchant", password: "password" };
  await assert.rejects(api.login(credentials), { code: "network_error", status: 0 });
  await assert.rejects(api.register(credentials), { code: "auth_endpoint_missing", status: 404 });
  await assert.rejects(api.register(credentials), { code: "auth_server_error", status: 500 });
  await assert.rejects(api.login(credentials), { code: "auth_bad_response", status: 200 });
  await assert.rejects(api.login(credentials), { code: "invalid_credentials", status: 401 });
});

test("chart validation distinguishes empty series from missing or invalid data", async (t) => {
  const empty = { category: "grain", day: 1, previousClose: 1000, intraday: [], candles: [] };
  const point = { hour: 7, price: 1010 };
  const candle = { day: 0, open: 1000, high: 1050, low: 940, close: 1010 };
  assert.equal(isMarketChart(empty), true);
  assert.equal(isMarketChart({ ...empty, intraday: [point], candles: [candle] }), true);
  for (const changes of [
    { intraday: undefined }, { candles: null }, { day: -1 }, { previousClose: "1000" },
    { intraday: [{ ...point, hour: 24 }] }, { intraday: [{ ...point, price: 1.2 }] },
    { intraday: [point, point] }, { intraday: [point, { ...point, hour: 6 }] },
    { candles: [{ ...candle, day: 2 }] }, { candles: [{ ...candle, high: 1000 }] },
    { candles: [{ ...candle, low: 1001 }] }, { candles: [candle, candle] },
    { candles: [{ ...candle, previousClose: -1 }] }, { candles: [{ ...candle, previousClose: 1000.5 }] },
    { candles: [{ ...candle, previousClose: "1000" }] },
  ]) assert.equal(isMarketChart({ ...empty, ...changes }), false);
  for (const previousClose of [undefined, null, 1000]) {
    assert.equal(isMarketChart({ ...empty, candles: [{ ...candle, previousClose }] }), true);
  }
  for (const turnover of [null, undefined, { buy: 0, sell: 0, auction: 0 }, { buy: 2 ** 54, sell: 42, auction: 1 }]) {
    assert.equal(isMarketChart({ ...empty, turnover, intraday: [{ ...point, turnover }], candles: [{ ...candle, turnover }] }), true);
  }
  for (const turnover of [{}, [], { buy: -1, sell: 0, auction: 0 }, { buy: 0, sell: 0, auction: 1.5 }, { buy: 0, sell: "0", auction: 1 }]) {
    assert.equal(isMarketChart({ ...empty, turnover }), false);
    assert.equal(isMarketChart({ ...empty, intraday: [{ ...point, turnover }] }), false);
    assert.equal(isMarketChart({ ...empty, candles: [{ ...candle, turnover }] }), false);
  }
  t.mock.method(globalThis, "fetch", async () => Response.json({ ...empty, category: "cloth" }));
  await assert.rejects(createApi("").chart("grain"), { status: 200, code: "request_failed" });
});

test("a malformed market snapshot cannot update the server clock", async (t) => {
  t.mock.method(globalThis, "fetch", async () => Response.json({ hour: 24, quotes: [] }));
  await assert.rejects(createApi("").market(), { code: "request_failed" });
});

test("WeChat builds send the same authenticated requests through wx.request", async (t) => {
  globalThis.wx = { request: ({ url, method, header, success }) => {
    assert.equal(url, "https://market.example/session");
    assert.equal(method, "GET");
    assert.deepEqual(header, { Authorization: "Bearer token" });
    success({ statusCode: 200, data: { username: "merchant" } });
  } };
  t.after(() => { delete globalThis.wx; });
  assert.deepEqual(await createApi("https://market.example").session("token"), { username: "merchant" });
});


test("market validation rejects missing and malformed order-book fields", () => {
  const quote = { category: "iron", price: 100, bid: null, ask: null, previousClose: 100, lowerLimit: 90, upperLimit: 110, open: null, close: 100 };
  const market = { hour: 23, serverTime: 123, phase: "closed", quotes: [quote] };
  assert.equal(isMarket(market), true);
  assert.equal(isMarket({ ...market, revision: 3 }), true);
  assert.equal(isMarket({ ...market, revision: "3" }), false);
  assert.equal(isMarket({ ...market, phase: "closing" }), false);
  for (const changes of [{ bid: undefined }, { ask: "110" }, { previousClose: -1 }, { lowerLimit: 111 }, { close: 10.5 }]) {
    assert.equal(isMarket({ ...market, quotes: [{ ...quote, ...changes }] }), false);
  }
});


test("market depth is optional per side and validates present levels", () => {
  const quote = { category: "grain", price: 100, bid: 99, ask: 101, previousClose: 100, lowerLimit: 90, upperLimit: 110, open: null, close: null };
  const accepts = (depth) => isMarket({ hour: 24, serverTime: 123, phase: "auction", quotes: [{ ...quote, ...depth }] });
  const bids = Array.from({ length: 5 }, (_, i) => ({ price: 99 - i, quantity: i + 1 }));
  assert.equal(accepts({}), true);
  assert.equal(accepts({ bids }), true);
  assert.equal(accepts({ asks: [] }), true);
  for (const side of ["bids", "asks"]) {
    for (const invalid of [null, {}, [null], [...bids, bids[0]], [{ price: "99", quantity: 1 }], [{ price: 99, quantity: 0 }], [{ price: 99, quantity: 1.5 }]]) {
      assert.equal(accepts({ [side]: invalid }), false);
    }
  }
});


test("a malformed order response is not treated as confirmation", async (t) => {
  t.mock.method(globalThis, "fetch", async () => Response.json({ orders: [] }));
  const api = createApi("");
  await assert.rejects(api.orders("token"), { code: "request_failed" });
  await assert.rejects(api.cancelOrder("token", 7, { sentAt: 123, gameDay: 0 }), { code: "request_failed" });
});
