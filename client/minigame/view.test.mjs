import assert from "node:assert/strict";
import test from "node:test";
import { GameNavigation, dailyCandleChange, dailyCandleSelection, dailyChart, depthRows, errorMessage, estimateHolding, formatAverageCost, formatGameHour, formatMoney, formatSignedMoney, formatSignedPercent, formatTurnoverScale, formatWorldClock, intradayChart, isThemeName, nextTheme, parseLimitPrice, parseQuantity, percentScale, themes, turnoverLabels } from "./assets/scripts/view.ts";

test("home remains the default when an account is restored or created", () => {
  const nav = new GameNavigation();
  assert.equal(nav.page, "home");
  nav.syncAccount(true);
  assert.equal(nav.page, "home");
});

test("guests can browse the market and return home, but cannot open a portfolio", () => {
  const nav = new GameNavigation();
  assert.equal(nav.openPortfolio(false), false);
  nav.openMarket();
  assert.equal(nav.page, "market");
  assert.equal(nav.openPortfolio(false), false);
  nav.syncAccount(true);
  assert.equal(nav.page, "market");
  nav.syncAccount(false);
  assert.equal(nav.page, "market");
  assert.equal(nav.backPage, "home");
  nav.back();
  assert.equal(nav.page, "home");
});

test("portfolio returns to its entry page and redirects home if the session expires", () => {
  const nav = new GameNavigation();
  for (const origin of ["home", "market"]) {
    if (origin === "market") nav.openMarket();
    assert.equal(nav.openPortfolio(true), true);
    assert.equal(nav.page, "portfolio");
    assert.equal(nav.backPage, origin);
    nav.back();
    assert.equal(nav.page, origin);
  }
  assert.equal(nav.openPortfolio(true), true);
  nav.syncAccount(false);
  assert.equal(nav.page, "home");
});

test("portfolio sale is signed-in only and returns to holdings without changing their origin", () => {
  const nav = new GameNavigation();
  assert.equal(nav.openPortfolioSale(true), false);
  nav.openMarket();
  assert.equal(nav.openPortfolioSale(true), false);
  nav.openPortfolio(true);
  assert.equal(nav.openPortfolioSale(false), false);
  assert.equal(nav.openPortfolioSale(true), true);
  assert.equal(nav.page, "portfolioSale");
  assert.equal(nav.backPage, "portfolio");
  nav.back();
  assert.equal(nav.page, "portfolio");
  assert.equal(nav.backPage, "market");
  nav.openPortfolioSale(true);
  nav.syncAccount(false);
  assert.equal(nav.page, "home");
});

test("commodity details and depth are public, with a step-by-step return to the market", () => {
  const nav = new GameNavigation();
  assert.equal(nav.openCommodity(), false);
  assert.equal(nav.openDepth(), false);
  nav.openMarket();
  assert.equal(nav.openDepth(), false);
  assert.equal(nav.openCommodity(), true);
  assert.equal(nav.page, "commodity");
  nav.syncAccount(false);
  assert.equal(nav.page, "commodity");
  assert.equal(nav.openDepth(), true);
  nav.syncAccount(true);
  nav.syncAccount(false);
  assert.equal(nav.page, "depth");
  nav.back();
  assert.equal(nav.page, "commodity");
  nav.back();
  assert.equal(nav.page, "market");
});

test("depth keeps best-first levels and pads missing prices and quantities, even on older API quotes", () => {
  const quote = {
    bid: 109, ask: 111,
    bids: [{ price: 109, quantity: 40 }, { price: 105, quantity: 7 }],
    asks: Array.from({ length: 5 }, (_, i) => ({ price: 111 + i, quantity: i + 1 })),
  };
  assert.deepEqual(depthRows(quote, "buy"), [
    { label: "买一", price: "1.09", quantity: "40" }, { label: "买二", price: "1.05", quantity: "7" },
    { label: "买三", price: "--", quantity: "--" }, { label: "买四", price: "--", quantity: "--" },
    { label: "买五", price: "--", quantity: "--" },
  ]);
  assert.deepEqual(depthRows(quote, "sell"), [
    { label: "卖一", price: "1.11", quantity: "1" }, { label: "卖二", price: "1.12", quantity: "2" },
    { label: "卖三", price: "1.13", quantity: "3" }, { label: "卖四", price: "1.14", quantity: "4" },
    { label: "卖五", price: "1.15", quantity: "5" },
  ]);
  for (const missing of [undefined, { bid: 109, ask: 111 }, { bids: [], asks: [] }]) {
    for (const side of ["buy", "sell"]) {
      assert.ok(depthRows(missing, side).every(({ price, quantity }) => price === "--" && quantity === "--"));
    }
  }
});

test("fen displays exact whole and fractional gold", () => {
  assert.equal(formatMoney(300_000), "3000.00");
  assert.equal(formatMoney(109), "1.09");
  assert.equal(formatMoney(-1), "-0.01");
});

test("portfolio values distinguish unknown, zero, signed amounts, and fractional fen", () => {
  assert.equal(formatAverageCost(1000), "10.00");
  assert.equal(formatAverageCost(1000.5), "10.005");
  assert.equal(formatAverageCost(1000 + 1 / 3), "10.0033");
  assert.equal(formatAverageCost(null), "—");
  assert.equal(formatSignedMoney(1), "+0.01");
  assert.equal(formatSignedMoney(-1), "-0.01");
  assert.equal(formatSignedMoney(0), "0.00");
  assert.equal(formatSignedMoney(null), "—");
  assert.equal(formatSignedPercent(2.5), "+2.50%");
  assert.equal(formatSignedPercent(-2.5), "-2.50%");
  assert.equal(formatSignedPercent(0), "0.00%");
  assert.equal(formatSignedPercent(null), "—");
  assert.equal(formatGameHour(24), "第 2 天 00:00");
});

test("current bid revalues holdings without inventing legacy costs or profit", () => {
  const market = { hour: 1, serverTime: 1500, quotes: [{ category: "grain", bid: 105, ask: 111, price: 109 }] };
  const holding = { category: "grain", quantity: 2, availableQuantity: 1, totalCost: 200, averageCost: 100, bid: 99, marketValue: 198, unrealizedPnl: -2, unrealizedPnlPercent: -1 };
  assert.equal(estimateHolding(holding, null), holding);
  assert.equal(estimateHolding(holding, { ...market, quotes: [] }), holding);
  assert.deepEqual(estimateHolding(holding, market), { ...holding, bid: 105, marketValue: 210, unrealizedPnl: 10, unrealizedPnlPercent: 5 });
  assert.deepEqual(estimateHolding(holding, { ...market, quotes: [{ ...market.quotes[0], bid: null }] }),
    { ...holding, bid: null, marketValue: 218, unrealizedPnl: 18, unrealizedPnlPercent: 9 });
  const fractional = estimateHolding({ ...holding, totalCost: 201, averageCost: 100.25 }, market);
  assert.equal(fractional.unrealizedPnl, 9);
  assert.equal(fractional.unrealizedPnlPercent, 950 / 200.5);
  const unknown = { ...holding, totalCost: null, averageCost: null, unrealizedPnl: null, unrealizedPnlPercent: null };
  assert.deepEqual(estimateHolding(unknown, market), { ...unknown, bid: 105, marketValue: 210 });
});

test("quantity must be a positive safe integer in decimal notation", () => {
  assert.equal(parseQuantity(" 23 "), 23);
  for (const invalid of ["", "0", "-1", "+1", "1.0", "2.5", "1e3", "0xff", "9007199254740992"]) {
    assert.equal(parseQuantity(invalid), undefined, invalid);
  }
});

test("coin input converts to exact fen and rejects overprecision and unsafe prices", () => {
  for (const [text, fen] of [[" 10 ", 1000], ["10.2", 1020], ["0.29", 29], ["000.01", 1], ["90071992547409.91", Number.MAX_SAFE_INTEGER]]) {
    assert.equal(parseLimitPrice(text), fen, text);
  }
  for (const invalid of ["", "0", "-1", "+1", ".01", "1.", "0.001", "1e3", "1,25", "90071992547409.92"]) {
    assert.equal(parseLimitPrice(invalid), undefined, invalid);
  }
});

test("orders open from home or market and return to their entry page on back or sign-out", () => {
  const nav = new GameNavigation();
  assert.equal(nav.openOrders(false), false);
  assert.equal(nav.openOrders(true), true);
  assert.equal(nav.page, "orders");
  assert.equal(nav.backPage, "home");
  nav.back();
  assert.equal(nav.page, "home");
  nav.openMarket();
  assert.equal(nav.openOrders(true), true);
  assert.equal(nav.backPage, "market");
  nav.back();
  assert.equal(nav.page, "market");
  nav.openOrders(true);
  nav.syncAccount(false);
  assert.equal(nav.page, "market");
  nav.goHome();
  assert.equal(nav.page, "home");
});

test("world clock ticks one game minute per real second between snapshots", () => {
  assert.equal(formatWorldClock(31, 100000, 100000), "第 2 天 07:00");
  assert.equal(formatWorldClock(31, 100000, 159000), "第 2 天 07:59");
  assert.equal(formatWorldClock(31, 100000, 160000), "第 2 天 08:00");
  assert.equal(formatWorldClock(47, 0, 61000), "第 3 天 00:01");
  assert.equal(formatWorldClock(31, undefined, 5000), "第 2 天 07:00");
  assert.equal(formatWorldClock(0, 5000, 1000), "第 1 天 00:00");
});

test("orange and tech themes define the same palette roles and cycle in the UI", () => {
  assert.deepEqual(Object.keys(themes.orange).sort(), Object.keys(themes.tech).sort());
  for (const [theme, palette] of Object.entries(themes)) {
    for (const [role, value] of Object.entries(palette)) {
      if (role === "name") {
        assert.equal(typeof value, "string");
        continue;
      }
      assert.match(value, /^#[0-9a-f]{6}$/, `${theme}.${role}`);
    }
  }
  assert.notEqual(themes.orange.pageBg, themes.tech.pageBg);
  assert.equal(nextTheme("orange"), "tech");
  assert.equal(nextTheme("tech"), "orange");
  assert.equal(isThemeName("orange"), true);
  assert.equal(isThemeName("tech"), true);
  assert.equal(isThemeName("blue"), false);
  assert.equal(isThemeName(null), false);
});

test("daily candles preserve gaps, use wick extremes, and compare close with open", () => {
  const candles = [
    { day: 0, open: 95, high: 110, low: 90, close: 105 },
    { day: 2, open: 105, high: 110, low: 90, close: 100 },
    { day: 3, open: 100, high: 100, low: 100, close: 100 },
  ];
  const result = dailyChart(candles);
  assert.equal(result.first, candles[0]);
  assert.equal(result.latest, candles[2]);
  assert.deepEqual([result.min, result.max, result.slots], [90, 110, 4]);
  assert.deepEqual(result.bars, [
    { x: 0.125, open: 0.25, high: 1, low: 0, close: 0.75, direction: "up" },
    { x: 0.625, open: 0.75, high: 1, low: 0, close: 0.5, direction: "down" },
    { x: 0.875, open: 0.5, high: 0.5, low: 0.5, close: 0.5, direction: "flat" },
  ]);
  assert.equal(dailyChart([]), null);
  assert.equal(dailyChart([candles[2]]).bars[0].close, 0.5);
});

test("daily selection defaults to latest, navigates across missing days, and shows the selected day's turnover", () => {
  const first = { day: 0, turnover: { buy: 5001, sell: 0, auction: 3000 } };
  const latest = { day: 2, turnover: { buy: 0, sell: 2100, auction: 0 } };
  const candles = [first, latest];
  assert.equal(dailyCandleSelection([]), null);
  assert.deepEqual(dailyCandleSelection(candles), { candle: latest, index: 1, previousDay: 0, nextDay: undefined });
  assert.deepEqual(dailyCandleSelection(candles, 0), { candle: first, index: 0, previousDay: undefined, nextDay: 2 });
  assert.equal(dailyCandleSelection([latest], 0).candle, latest);
  assert.deepEqual(turnoverLabels(dailyCandleSelection(candles, 0).candle.turnover), {
    buy: "主动买入 50.01", sell: "主动卖出 0.00", auction: "集合竞价 30.00",
  });
});

test("each selected candle reports close versus its own previous close rather than open or today's reference", () => {
  const candles = [
    { day: 0, open: 109, high: 109, low: 105, close: 105, previousClose: 100 },
    { day: 2, open: 96, high: 100, low: 96, close: 100, previousClose: 105 },
    { day: 3, open: 102, high: 102, low: 100, close: 100, previousClose: 100 },
  ];
  const series = dailyChart(candles);
  assert.deepEqual(series.bars.map(({ direction }) => direction), ["down", "up", "down"]);
  assert.deepEqual(candles.map(({ day }) => {
    const { candle } = dailyCandleSelection(candles, day);
    return formatSignedPercent(dailyCandleChange(candle, 3, 100).percent);
  }), ["+5.00%", "-4.76%", "0.00%"]);
  assert.equal(percentScale(series.min, series.max, dailyCandleChange(candles[0], 3, 100).previousClose).at(-1).label, "+9.00%");
  assert.equal(percentScale(series.min, series.max, dailyCandleChange(candles[1], 3, 100).previousClose).at(-1).label, "+3.81%");
  const old = { ...candles[1], previousClose: undefined };
  assert.deepEqual(dailyCandleChange(old, 3, 100), { previousClose: null, percent: null });
  assert.deepEqual(dailyCandleChange(old, 2, 100), { previousClose: 100, percent: 0 });
  assert.equal(dailyCandleChange({ ...old, previousClose: null }, 2, 100).percent, null);
});

test("percent ticks align to the price grid and handle flat or unavailable references", () => {
  assert.deepEqual(percentScale(90, 110, 100), [
    { y: 0, label: "-10.00%" }, { y: 0.5, label: "0.00%" }, { y: 1, label: "+10.00%" },
  ]);
  assert.deepEqual(percentScale(100, 100, 100), [{ y: 0.5, label: "0.00%" }]);
  assert.deepEqual(percentScale(115, 115, 100), [{ y: 0.5, label: "+15.00%" }]);
  for (const previousClose of [null, 0]) {
    assert.deepEqual(percentScale(100, 110, previousClose).map(({ label }) => label), ["—", "—", "—"]);
  }
});

test("turnover keeps zero, unavailable history, and unsafe amounts distinct", () => {
  for (const turnover of [undefined, null]) {
    assert.deepEqual(turnoverLabels(turnover), { buy: "主动买入 —", sell: "主动卖出 —", auction: "集合竞价 —" });
  }
  assert.deepEqual(turnoverLabels({ buy: 0, sell: 137, auction: 2 ** 54 }), {
    buy: "主动买入 0.00", sell: "主动卖出 1.37", auction: "集合竞价 —",
  });
});

test("intraday uses hourly positions, breaks missing hours, and scales the previous close", () => {
  const points = [{ hour: 7, price: 110 }, { hour: 8, price: 115 }, { hour: 22, price: 120 }];
  const series = intradayChart(points, 100);
  assert.equal(series.latest, points[2]);
  assert.deepEqual([series.min, series.max, series.previousCloseY, series.latestChangePercent], [100, 120, 0, 20]);
  assert.deepEqual(series.ticks.map(({ hour }) => hour), [7, 12, 17, 22]);
  assert.deepEqual(series.points, [
    { x: 0.5 / 16, y: 0.5, joinsPrevious: false }, { x: 1.5 / 16, y: 0.75, joinsPrevious: true },
    { x: 15.5 / 16, y: 1, joinsPrevious: false },
  ]);
  const auction = intradayChart([{ hour: 6, price: 100 }], 100);
  assert.equal(auction.ticks[0].hour, 6);
  assert.deepEqual(auction.points, [{ x: 0.5 / 17, y: 0.5, joinsPrevious: false }]);
  assert.equal(intradayChart([{ hour: 7, price: 95 }], 100).latestChangePercent, -5);
  const unknown = intradayChart(points, 0);
  assert.deepEqual([unknown.min, unknown.max, unknown.previousCloseY, unknown.latestChangePercent], [110, 120, null, null]);
  assert.equal(intradayChart([], 100), null);
});

test("intraday stacks independent hourly amounts on the price axis and keeps zero and missing distinct", () => {
  const chart = intradayChart([
    { hour: 7, price: 100, turnover: { buy: 200, sell: 100, auction: 100 } },
    { hour: 8, price: 102, turnover: { buy: 0, sell: 0, auction: 0 } },
    { hour: 10, price: 101, turnover: null },
    { hour: 22, price: 101, turnover: { buy: 0, sell: 200, auction: 0 } },
  ], 100);
  const { turnover, points } = chart;
  assert.equal(turnover.max, 400);
  assert.equal(turnover.hasKnown, true);
  assert.deepEqual(turnover.bars.map(({ x }) => x), points.map(({ x }) => x));
  assert.deepEqual(turnover.bars.map(({ segments }) => segments), [
    [{ kind: "buy", start: 0, end: 0.5 }, { kind: "sell", start: 0.5, end: 0.75 }, { kind: "auction", start: 0.75, end: 1 }],
    [], null, [{ kind: "sell", start: 0, end: 0.5 }],
  ]);
  assert.ok(turnover.bars[0].x - turnover.width / 2 >= 0);
  assert.ok(turnover.bars.at(-1).x + turnover.width / 2 <= 1);
});

test("daily turnover stays aligned to candle slots, skips days without candles, and supports old snapshots", () => {
  const candle = { day: 3, open: 100, high: 115, low: 100, close: 110 };
  const candles = [candle, { ...candle, day: 6, turnover: { buy: 0, sell: 1000, auction: 0 } }];
  const { bars, turnover } = dailyChart(candles);
  assert.deepEqual(turnover.bars.map(({ x }) => x), bars.map(({ x }) => x));
  assert.deepEqual(turnover.bars, [{ x: 0.125, segments: null }, { x: 0.875, segments: [{ kind: "sell", start: 0, end: 1 }] }]);
  assert.equal(turnover.max, 1000);
  assert.equal(dailyChart([candle]).turnover.hasKnown, false);
  const zero = dailyChart([{ ...candle, turnover: { buy: 0, sell: 0, auction: 0 } }]).turnover;
  assert.deepEqual([zero.hasKnown, zero.max, zero.bars[0].segments], [true, 0, []]);
  assert.equal(formatTurnoverScale(250), "2.50");
  assert.equal(formatTurnoverScale(12_000_000), "12.0万");
  assert.equal(formatTurnoverScale(14_000_000_000), "1.4亿");
});

test("known errors are actionable without surfacing raw codes", () => {
  for (const code of ["invalid_credentials", "username_taken", "invalid_input", "price_out_of_band", "stale_request", "insufficient_cash", "insufficient_inventory"]) {
    assert.notEqual(errorMessage(code), errorMessage("request_failed"));
  }
  assert.equal(errorMessage("toString"), errorMessage("request_failed"));
});
