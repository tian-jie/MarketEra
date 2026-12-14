import assert from "node:assert/strict";
import test from "node:test";
import { ApiError, createApi, isMarket, isMarketChart } from "./assets/scripts/api.ts";
import snapshotJson from "./living-response.fixture.json" with { type: "json" };
import { dailyCards, homeProduction, homeQuality, housingCards, inventoryStrip, livingLayout, maxNewBatches, pricedLivingAction, queuePanel, readLiving, recipeCatalog, sizedWorkAction, taskFinishHour, usedAssetCards, workButtonLabel, workCountdown } from "./assets/scripts/living.ts";
import { MarketScreen } from "./assets/scripts/market-screen.ts";
import { GameNavigation, marketCategories, quoteFor } from "./assets/scripts/view.ts";

const catalog = [
  ...["grain", "wood", "cloth", "iron"].map((id) => ({ id, kind: 0 })),
  { id: "ration", name: "基础口粮", kind: 1, tier: 1 },
  { id: "fine-ration", name: "高级口粮", kind: "Food", tier: 2 },
  { id: "farm-tool", name: "农具", kind: 2 },
  { id: "clothes", name: "普通衣服", kind: 3 },
];
const recipes = [
  ...catalog.slice(0, 4).map(({ id }) => ({ item: id, quantity: 4, hours: 1, fee: 0, inputs: [] })),
  { item: "ration", quantity: 1, hours: 1, fee: 500, inputs: [{ item: "grain", quantity: 2 }], tool: "farm-tool" },
  { item: "fine-ration", quantity: 1, hours: 2, fee: 5000, inputs: [{ item: "ration", quantity: 5 }], minimumSkill: 1 },
];
const status = { mood: 55, foodTier: 0, clothingTier: 0 };
const job = { item: "wood", quantity: 4, startedHour: 24, completesHour: 25 };
const snapshot = { catalog, recipes, status, cash: 1200, availableCash: 800, job: null };
const actions = (cards) => cards.flatMap(({ buttons }) => buttons?.map(({ action }) => action) ?? []);

function deferred() {
  let resolve;
  const promise = new Promise((done) => { resolve = done; });
  return { promise, resolve };
}

function screenWith(overrides, now = Date.now) {
  const api = { session: async () => ({ username: "merchant" }), portfolio: async () => ({ cash: 1200, availableCash: 800, holdings: [] }),
    orders: async () => [], ...overrides };
  const store = { getItem: () => "token", setItem() {}, removeItem() {} };
  return new MarketScreen(api, store, "", () => {}, undefined, now);
}

test("living cards use the available height and leave room only for visible controls", () => {
  const plain = livingLayout(780, false, false);
  assert.deepEqual(plain, { listTop: 291, listHeight: 383, priceY: undefined, reviewY: undefined });
  const price = livingLayout(780, true, false);
  const review = livingLayout(780, false, true);
  const both = livingLayout(780, true, true);
  assert.equal(price.listTop + price.listHeight + 6, price.priceY);
  assert.equal(price.priceY + 44, 674);
  assert.equal(review.listTop + review.listHeight + 6, review.reviewY);
  assert.equal(review.reviewY + 48, 674);
  assert.equal(both.listTop + both.listHeight + 6, both.reviewY);
  assert.equal(both.reviewY + 48 + 6, both.priceY);
  assert.equal(both.priceY + 44, 674);
  assert.ok(plain.listHeight > price.listHeight && price.listHeight > both.listHeight);
});

test("经营 is private, returns to its entry page, and closes on session expiry", () => {
  const nav = new GameNavigation();
  assert.equal(nav.openLiving(false), false);
  assert.equal(nav.openLiving(true), true);
  assert.equal(nav.page, "living");
  nav.back();
  assert.equal(nav.page, "home");
  nav.openMarket();
  assert.equal(nav.openLiving(true), true);
  assert.equal(nav.backPage, "market");
  nav.syncAccount(false);
  assert.equal(nav.page, "market");
});

test("four raw jobs, manufacturing requirements, and current job are server-driven", () => {
  assert.equal(readLiving({ unrelated: true }), undefined);
  assert.equal(readLiving([]), undefined);
  assert.equal(readLiving({ rules: null, status: null, jobs: "bad" }), undefined);
  assert.deepEqual(readLiving({ rules: { items: [null, 7], recipes: "bad" }, jobs: [null] }).jobs, []);
  const normalized = readLiving({ ...snapshot, rules: { items: catalog, recipes }, jobs: [job] });
  const raw = recipeCatalog(normalized, true);
  assert.deepEqual(raw.map(({ action }) => action), ["grain", "wood", "cloth", "iron"].map((item) => ({ action: "produce", item, quantity: 1 })));
  assert.equal(raw.find(({ item }) => item === "wood").working, true);
  assert.match(raw.find(({ item }) => item === "wood").outputText, /4 份 ／ 1h/);
  assert.match(raw.find(({ item }) => item === "wood").formulaText, /自然资源/);
  assert.ok(raw.filter(({ item }) => item !== "wood").every(({ buttonLabel, working }) => !working && buttonLabel === "采集"));
  const manufacture = recipeCatalog(readLiving(snapshot), false);
  assert.deepEqual(manufacture.map(({ action }) => action), ["ration", "fine-ration"].map((item) => ({ action: "craft", item, quantity: 1 })));
  assert.match(manufacture[0].formulaText, /🌾×2 ＋ 🔨×1/);
  assert.match(manufacture[0].costText, /5\.00 G/);
  assert.match(manufacture[1].formulaText, /🥣×5/);
  assert.match(manufacture[1].sublabel, /技能 ≥1/);
  assert.ok(manufacture.every(({ buttonLabel }) => buttonLabel === "安排"));
});

test("work buttons count down estimated real time while awaiting server settlement", () => {
  const timing = { serverTime: 500000, workCompletesAt: 503001 };
  const view = readLiving({ ...snapshot, hour: 24, job: { ...job, completesHour: 27 }, ...timing }, 100000);
  const wood = recipeCatalog(view, true, "all", 100000).find(({ item }) => item === "wood");
  assert.equal(wood.working, true);
  assert.equal(wood.buttonLabel, "追加排队\n剩余 4秒");
  assert.ok(recipeCatalog(view, true, "all", 100000).filter(({ item }) => item !== "wood")
    .every(({ buttonLabel, working }) => !working && buttonLabel === "采集"));
  assert.ok(recipeCatalog(view, false).every(({ working }) => !working));

  assert.equal(workCountdown(view, 101001), "剩余 2秒");
  assert.equal(workCountdown(view, 103001), "等待结算");
  assert.equal(workCountdown(view, 200000), "等待结算");
  assert.equal(workButtonLabel(view, 101001), "追加排队\n剩余 2秒");
  const settled = readLiving({ ...snapshot, hour: 27, job: null });
  assert.ok(recipeCatalog(settled, true).every(({ working, buttonLabel }) => !working && buttonLabel === "采集"));

  const manufacturing = readLiving({ ...snapshot, hour: 32, job: { ...job, item: "ration", completesHour: 33 },
    serverTime: 500000, workCompletesAt: 4161000 }, 100000);
  assert.equal(workButtonLabel(manufacturing, 100000), "追加排队\n剩余 1时1分1秒");
  assert.equal(workCountdown(readLiving({ ...snapshot, job }), 0), "剩余 —");
  assert.equal(workCountdown(readLiving({ ...snapshot, job, serverTime: "bad", workCompletesAt: 503001 }, 100000), 100000), "剩余 —");
});

test("work queue displays waiting tasks, skipped reasons and supports valid batch counts", () => {
  const view = readLiving({ ...snapshot, hour: 24, job, activeWork: { id: 1, item: "wood", remainingBatches: 2 },
    workQueue: [{ id: 2, item: "grain", remainingBatches: 3 }, { id: 3, item: "ration", remainingBatches: 4 }],
    workFailures: [{ id: 4, item: "cloth", remainingBatches: 2, reason: "insufficient_inventory" }] });
  const panel = queuePanel(view, 0);
  assert.match(panel.estimateLabel, /全部预计剩余 10 游戏小时/);
  assert.match(panel.estimateLabel, /资源不足时跳过/);
  assert.equal(panel.waitingLabel, "9 / 100");
  assert.equal(panel.pendingCount, 3);
  assert.equal(panel.stateLabel, "队列运行中");
  assert.match(panel.taskLabel, /木料 · 采集 ×3/);
  assert.equal(panel.tasks[0].current, true);
  assert.match(panel.tasks[0].name, /木料 · 采集 ×3/);
  assert.match(panel.tasks[0].batchLabel, /预计 第 2 天 03:00/);
  const queued = panel.tasks.filter(({ current }) => !current);
  assert.equal(queued.length, 2);
  assert.deepEqual(queued[0].action, { action: "cancel-work", reference: "2" });
  assert.match(queued[1].name, /基础口粮/);
  assert.equal(panel.failures.length, 1);
  assert.match(panel.failures[0].text, /布匹.*库存不足/);
  assert.deepEqual(panel.failures[0].action, { action: "clear-work-failures" });
  assert.equal(taskFinishHour(view), 27);
  assert.equal(maxNewBatches(view), 91);
  assert.deepEqual(sizedWorkAction({ action: "produce", item: "wood", quantity: 1 }, "42"),
    { action: "produce", item: "wood", quantity: 42 });
  for (const invalid of ["", "0", "-1", "1.5", "2147483648"])
    assert.equal(sizedWorkAction({ action: "produce", item: "wood" }, invalid), undefined);
  assert.equal(sizedWorkAction({ action: "cancel-work", reference: "2" }, "1"), undefined);
});

test("home panels summarize the running task, quality tiers and common stock", () => {
  const view = readLiving({ ...snapshot, hour: 24, job: { ...job, completesHour: 25 },
    activeWork: { id: 1, item: "wood", remainingBatches: 2 }, serverTime: 500000, workCompletesAt: 503001,
    status: { mood: 55, foodTier: 0, clothingTier: 0, housingTier: 1, needLevel: 3 },
    skills: [{ item: "wood", level: 2 }],
    inventory: [{ item: "grain", availableQuantity: 4 }, { item: "wood", availableQuantity: 0 }] }, 100000);
  const home = homeProduction(view, 100000);
  assert.equal(home.jobName, "木料 · 采集");
  assert.equal(home.batchLabel, "×3 批");
  assert.equal(home.finishText, "预计 03:00 完成");
  assert.equal(home.remainingText, "剩余约 4 秒");
  assert.equal(home.waitingLabel, "2 / 100");
  assert.equal(home.stateLabel, "队列运行中");
  assert.equal(homeProduction(readLiving({ ...snapshot, job: null }), 0).jobName, "队列暂时空闲");
  assert.equal(homeProduction(readLiving({ ...snapshot, job: null }), 0).stateLabel, "队列空闲");
  const idle = homeProduction(readLiving({ ...snapshot, job: null, serverTime: 500000, workCompletesAt: 500000 }), 100000);
  assert.equal(idle.remainingText, "等待安排");
  const quality = homeQuality(view);
  assert.equal(quality.tag, "舒适生活");
  assert.deepEqual(quality.metrics.map(({ label, value }) => `${label}:${value}`),
    ["居住:普通木屋", "饮食:基础保障", "专业:木料 Lv.2"]);
  assert.equal(homeQuality(readLiving({ ...snapshot, status: { mood: 55, foodTier: 2, clothingTier: 0 }, skills: [] })).metrics[1].value, "高级餐食");
  assert.equal(homeQuality(null).metrics[0].value, "—");
  const stock = inventoryStrip(view);
  assert.deepEqual(stock.map(({ name, count }) => `${name} ${count}`), ["粮食 4", "木料 0"]);
  assert.equal(stock[0].glyph, "🌾");
});

test("manufacturing and the active job remain actionable ahead of long queues", () => {
  const workQueue = Array.from({ length: 100 }, (_, i) => ({ id: i + 2, item: "wood", remainingBatches: 1 }));
  const view = readLiving({ ...snapshot, hour: 32, job: { ...job, item: "ration", completesHour: 33 }, workQueue });
  const cards = recipeCatalog(view, false);
  const ration = cards.find(({ item }) => item === "ration");
  const fine = cards.find(({ item }) => item === "fine-ration");
  assert.equal(ration.working, true);
  assert.match(ration.buttonLabel, /追加排队/);
  assert.equal(fine.working, false);
  assert.equal(fine.buttonLabel, "安排");
  assert.deepEqual(sizedWorkAction(ration.action, "3"), { action: "craft", item: "ration", quantity: 3 });
  assert.deepEqual(sizedWorkAction(fine.action, "4"), { action: "craft", item: "fine-ration", quantity: 4 });
  assert.equal(maxNewBatches(view), 0);
  assert.equal(maxNewBatches(readLiving({ ...snapshot, job: null })), 101);
  assert.equal(queuePanel(view, 0).stateLabel, "队列运行中");
  assert.equal(queuePanel(view, 0).taskLabel, "基础口粮 · 制造 ×1 · 剩余 —");
});

test("life cards show skills and equipment capabilities without meal upkeep", () => {
  const cards = dailyCards(readLiving({ ...snapshot, inventory: [{ item: "ration", availableQuantity: 0 },
    { item: "fine-ration", availableQuantity: 2 }, { item: "clothes", availableQuantity: 1 }],
    skills: [{ item: "wood", level: 2 }], equippedClothingId: 2, assets: [
      { id: 2, item: "clothes", remainingHours: 30, designHours: 100 },
      { id: 3, item: "clothes", remainingHours: 40, designHours: 100 },
      { id: 4, item: "clothes", remainingHours: 40, designHours: 100, askingPrice: 100 },
    ] }));
  assert.match(cards[0].lines.join(" "), /心情 55.*衣物等级 0.*木料 2/);
  assert.ok(!cards.some(({ title }) => title.includes("餐食")));
  assert.match(cards.find(({ title }) => title === "高级口粮").lines[0], /食用可提升心情和餐食等级/);
  assert.match(cards.find(({ title }) => title.includes("已装备")).lines[0], /30 \/ 100/);
  assert.deepEqual(actions(cards), [{ action: "eat", item: "fine-ration" }, { action: "equip", item: "clothes" },
    { action: "unequip" }, { action: "equip", item: "clothes", reference: "3" }]);
});

test("housing shows per-unit offers and only emits operations with sufficiently known ownership and terms", () => {
  const recipe = { materials: { wood: 100, iron: 10, cloth: 5 }, constructionDays: 30, designLifetimeDays: 3650 };
  const unit = { kind: 0, recipe, remainingDurabilityDays: 2920 };
  const view = readLiving({ ...snapshot, playerId: "me", houseRules: [{ kind: 0, plan: { recipe } }], houses: [
    { unit: { ...unit, id: 1, remainingDurabilityDays: 912, owner: { playerId: "me" } },
      repair: { materials: { wood: 76, iron: 8, cloth: 4 }, durationHours: 451 } },
    { unit: { ...unit, id: 2, owner: { playerId: "me" }, askingPriceFen: 13500 } },
    { unit: { ...unit, id: 3, owner: { playerId: "other" }, askingPriceFen: 14000 } },
    { unit: { ...unit, id: 4, owner: { playerId: null } }, rent: { rentFen: 200, durationDays: 30 } },
    { unit: { ...unit, id: 5, owner: { playerId: "me" }, work: { completesOnDay: 10 } } },
    { unit: { ...unit, id: 6, owner: { playerId: "other" }, lease: { tenantId: "me", endsOnDay: 20 } } },
    { unit: { ...unit, id: 7, askingPriceFen: 999 } },
  ] });
  const cards = housingCards(view);
  assert.match(cards[1].lines.join(" "), /21888 \/ 87600.*维修 451 小时.*木料 76/);
  assert.match(cards[5].lines[0], /施工中，预计第 11 天 00:00/);
  assert.match(cards[6].title, /我的租约/);
  assert.deepEqual(actions(cards), [{ action: "build-house", item: "plain" }, { action: "list-house", reference: "1" },
    { action: "repair-house", reference: "1" }, { action: "unlist-house", reference: "2" },
    { action: "buy-house", reference: "3", limitPrice: 14000 }, { action: "rent-house", reference: "4", limitPrice: 200 }]);
  assert.deepEqual(pricedLivingAction("list-house", "12.30", { reference: "1" }), { action: "list-house", reference: "1", limitPrice: 1230 });
  for (const invalid of ["", "0", "-2", "12.345"]) assert.equal(pricedLivingAction("list-house", invalid, { reference: "1" }), undefined);
  assert.match(housingCards(readLiving(snapshot))[0].title, /未提供住房/);
});

test("camelCase LivingView JSON uses numeric enum kinds and per-instance IDs", () => {
  const view = readLiving(snapshotJson);
  const panel = queuePanel(view, 0);
  assert.match(panel.taskLabel, /基础口粮 · 制造 ×1/);
  assert.match(panel.tasks[0].batchLabel, /预计 第 2 天 09:00/);
  const wood = recipeCatalog(view, true).find(({ item }) => item === "wood");
  assert.equal(wood.name, "木料");
  assert.match(wood.outputText, /6 份 ／ 1h/);
  assert.equal(view.playerId, snapshotJson.playerId);
  assert.deepEqual(actions(housingCards(view)), [{ action: "build-house", item: "plain" },
    { action: "build-house", item: "luxury" }, { action: "rent-house", reference: "2", limitPrice: 6000 }]);
  const life = dailyCards(view);
  assert.match(life[0].lines.join(" "), /心情 57.*需求层次 2.*精神面貌 2.*餐食等级 1.*衣物等级 1/);
  assert.ok(!life.some(({ title }) => title.includes("餐食")));
  assert.deepEqual(actions(life), [{ action: "eat", item: "fine-ration" }, { action: "unequip" }]);

  const used = usedAssetCards(view);
  assert.match(used.find(({ title }) => title.endsWith("#41")).lines.join(" "), /72 \/ 100.*任务使用中/);
  assert.match(used.find(({ title }) => title.endsWith("#42")).lines.join(" "), /已装备/);
  assert.match(used.find(({ title }) => title.endsWith("#47")).lines.join(" "), /95 \/ 100.*16\.90 金币.*玩家/);
  assert.equal(used.filter(({ title }) => title.endsWith("#44")).length, 1);
  assert.deepEqual(actions(used), [{ action: "list-used", reference: "43" }, { action: "unlist-used", reference: "44" },
    { action: "buy-used", reference: "47", limitPrice: 1690 }, { action: "buy-used", reference: "48", limitPrice: 12900 }]);
  assert.deepEqual(actions(usedAssetCards(readLiving({ ...snapshotJson, playerId: null }))).filter(({ action }) => action === "buy-used"),
    []);
  assert.deepEqual(actions(usedAssetCards(readLiving({ ...snapshotJson, assets: [], listings: [null, { asset: {} },
    { ...snapshotJson.listings[1], asset: { ...snapshotJson.listings[1].asset, askingPrice: 0 } }] }))), []);
});

test("real-shaped GET and POST JSON drive listing, unlisting, buying, and premium food updates", async (t) => {
  const requests = [];
  let world = structuredClone(snapshotJson);
  const expected = [
    { action: "list-used", reference: "43", limitPrice: 1999 },
    { action: "unlist-used", reference: "43" },
    { action: "buy-used", reference: "47", limitPrice: 1690 },
    { action: "buy-used", reference: "47", limitPrice: 1750 },
    { action: "eat", item: "fine-ration" },
  ];
  t.mock.method(globalThis, "fetch", async (path, options) => {
    assert.equal(options.headers.Authorization, "Bearer token");
    if (path === "/session") return Response.json({ username: "merchant" });
    if (path === "/portfolio") return Response.json({ cash: world.cash, availableCash: world.availableCash, holdings: [] });
    if (path === "/market/orders") return Response.json([]);
    if (path === "/living") {
      assert.equal(options.method, "GET");
      return Response.json(world);
    }
    assert.equal(path, "/living/actions");
    assert.equal(options.method, "POST");
    assert.equal(options.headers["Content-Type"], "application/json");
    const action = JSON.parse(options.body);
    assert.deepEqual(action, expected[requests.length]);
    requests.push(action);
    if (action.action === "list-used" || action.action === "unlist-used") {
      const asset = world.assets.find(({ id }) => id === Number(action.reference));
      asset.askingPrice = action.limitPrice ?? null;
      if (asset.askingPrice) world.listings.push({ asset, sellerId: world.playerId });
      else world.listings = world.listings.filter((listing) => listing.asset.id !== asset.id);
    } else if (action.action === "buy-used") {
      const listing = world.listings.find(({ asset }) => asset.id === 47);
      listing.asset.askingPrice = 1750;
      if (action.limitPrice < listing.asset.askingPrice) return Response.json({ error: "price_out_of_band" }, { status: 400 });
      world.cash -= listing.asset.askingPrice;
      world.availableCash -= listing.asset.askingPrice;
      world.assets.push({ ...listing.asset, askingPrice: null });
      world.listings = world.listings.filter(({ asset }) => asset.id !== 47);
    } else {
      Object.assign(world.inventory.find(({ item }) => item === "fine-ration"), { quantity: 0, availableQuantity: 0 });
      world.status = { ...world.status, mood: 65, foodTier: 2, needLevel: 3, appearance: 3 };
    }
    return Response.json(world);
  });
  const screen = screenWith(createApi(""));
  t.after(() => screen.dispose());
  await screen.restoreSession();
  await screen.refreshLiving();
  const used = (action, id) => actions(usedAssetCards(screen.living)).find((entry) => entry.action === action && entry.reference === id);
  const draft = used("list-used", "43");
  assert.deepEqual(draft, { action: "list-used", reference: "43" });
  const { action, ...fields } = draft;
  assert.equal(pricedLivingAction(action, "19.999", fields), undefined);
  await screen.performLiving(pricedLivingAction(action, "19.99", fields));
  assert.match(usedAssetCards(screen.living).find(({ title }) => title.endsWith("#43")).lines[1], /已挂牌.*19\.99/);
  await screen.performLiving(used("unlist-used", "43"));
  assert.ok(used("list-used", "43"));
  await screen.performLiving(used("buy-used", "47"));
  assert.equal(screen.livingActionError, "used_price_changed");
  assert.equal(requests.length, 3);
  await screen.refreshLiving();
  assert.equal(used("buy-used", "47").limitPrice, 1750);
  await screen.performLiving(used("buy-used", "47"));
  assert.equal(used("buy-used", "47"), undefined);
  assert.ok(used("list-used", "47"));
  assert.equal(screen.living.availableCash, 36750);
  const food = () => dailyCards(screen.living).find(({ title }) => title === "高级口粮").buttons[0];
  assert.equal(food().unavailable, false);
  await screen.performLiving(food().action);
  assert.equal(food().unavailable, true);
  assert.match(dailyCards(screen.living)[0].lines.join(" "), /心情 65.*餐食等级 2/);
  assert.deepEqual(requests, expected);
});

test("luxury use locks the item until stopped and gates other luxuries", async (t) => {
  const luxuryItems = [
    { id: "jewelry", name: "首饰", kind: 5, initialPrice: 8000, durabilityHours: 0, tier: 0 },
    { id: "decoration", name: "装饰品", kind: 5, initialPrice: 6000, durabilityHours: 0, tier: 0 },
    { id: "fine-furnishing", name: "精致家具", kind: 5, initialPrice: 10000, durabilityHours: 0, tier: 0 },
  ];
  const inventory = [...snapshotJson.inventory, { item: "jewelry", quantity: 2, availableQuantity: 2 },
    { item: "decoration", quantity: 1, availableQuantity: 1 }, { item: "fine-furnishing", quantity: 1, availableQuantity: 0 }];
  const before = { ...snapshotJson, catalog: [...snapshotJson.catalog, ...luxuryItems], inventory,
    status: { ...snapshotJson.status, esteem: 0 }, lastLuxuryUse: null };
  const after = { ...before, status: { ...before.status, esteem: 1 }, lastLuxuryUse: { usedHour: 32, expiresHour: 104, assetId: 99,
    source: { batchId: 584, item: "jewelry", quantity: 1, producerId: null, producedHour: 30, origin: "production" } },
    assets: [...(before.assets ?? []), { id: 99, item: "jewelry", remainingHours: 72, designHours: 78000 }],
    inventory: inventory.map((entry) => entry.item === "jewelry" ? { ...entry, quantity: 1, availableQuantity: 1 } : entry) };
  const posts = [];
  t.mock.method(globalThis, "fetch", async (path, options) => {
    if (path === "/session") return Response.json({ username: "merchant" });
    if (path === "/portfolio") return Response.json({ cash: before.cash, availableCash: before.availableCash, holdings: [] });
    if (path === "/market/orders") return Response.json([]);
    if (path === "/living") return Response.json(before);
    assert.equal(path, "/living/actions");
    assert.equal(options.method, "POST");
    assert.equal(options.headers.Authorization, "Bearer token");
    posts.push(JSON.parse(options.body));
    return Response.json(posts.at(-1).action === "stop-luxury" ? before : after);
  });
  const screen = screenWith(createApi(""));
  t.after(() => screen.dispose());
  await screen.restoreSession();
  await screen.refreshLiving();
  const luxuryCards = (view) => dailyCards(view).filter(({ buttons }) => buttons?.[0]?.action.action === "use-luxury");
  const cards = luxuryCards(screen.living);
  assert.deepEqual(cards.map(({ title }) => title), ["首饰", "装饰品", "精致家具"]);
  assert.deepEqual(cards.map(({ buttons }) => buttons[0].unavailable), [false, false, true]);
  const [{ action, confirmation }] = cards[0].buttons;
  assert.equal(confirmation, undefined);
  assert.equal(posts.length, 0);
  await screen.performLiving(action);
  assert.deepEqual(posts, [{ action: "use-luxury", item: "jewelry" }]);
  assert.match(dailyCards(screen.living)[0].lines.join(" "), /尊重加成 1 · 生效中.*首饰 · 生效至 第 5 天 08:00/);
  assert.ok(luxuryCards(screen.living).every(({ buttons }) => buttons[0].unavailable));
  assert.match(luxuryCards(screen.living)[0].lines[0], /可用：1/);
  assert.deepEqual(luxuryCards(screen.living)[0].buttons[1].action, { action: "stop-luxury" });
  assert.ok(!usedAssetCards(screen.living).some(({ title }) => title.includes("首饰 #99")));
  const expired = readLiving({ ...after, hour: 104, status: { ...after.status, esteem: 0 } });
  assert.match(dailyCards(expired)[0].lines.join(" "), /尊重加成 0.*首饰 · 到期时间 第 5 天 08:00/);
  assert.deepEqual(luxuryCards(expired).map(({ buttons }) => buttons[0].unavailable), [false, false, true]);
  await screen.performLiving(luxuryCards(screen.living)[0].buttons[1].action);
  assert.deepEqual(posts.at(-1), { action: "stop-luxury" });
});

test("living GET and POST use bearer authentication and return a view", async (t) => {
  const requests = [];
  t.mock.method(globalThis, "fetch", async (path, options) => {
    requests.push({ path, ...options });
    return Response.json(options.method === "GET" ? snapshot : { ...snapshot, job });
  });
  const api = createApi("");
  assert.deepEqual(await api.living("token"), snapshot);
  const action = { action: "produce", item: "wood", quantity: 1 };
  assert.deepEqual((await api.livingAction("token", action)).job, job);
  assert.deepEqual(requests, [
    { path: "/living", method: "GET", headers: { Authorization: "Bearer token" } },
    { path: "/living/actions", method: "POST", headers: { Authorization: "Bearer token", "Content-Type": "application/json" }, body: JSON.stringify(action) },
  ]);
});

test("controller ignores guests and duplicate writes; a successful POST updates the job without another GET", async (t) => {
  const result = deferred();
  const writes = [];
  let reads = 0;
  const screen = screenWith({ living: async () => { reads++; return snapshot; },
    livingAction: (token, terms) => { writes.push([token, terms]); return result.promise; } });
  t.after(() => screen.dispose());
  const terms = { action: "produce", item: "wood" };
  await screen.refreshLiving();
  await screen.performLiving(terms);
  assert.equal(reads, 0);
  await screen.restoreSession();
  await screen.refreshLiving();
  const pending = screen.performLiving(terms);
  await screen.performLiving(terms);
  await screen.refreshLiving();
  assert.deepEqual(writes, [["token", terms]]);
  result.resolve({ ...snapshot, job });
  await pending;
  assert.equal(reads, 1);
  assert.deepEqual(screen.living.jobs, [job]);
  assert.equal(screen.livingActionDone, true);
  await screen.refreshLiving();
  assert.deepEqual(screen.living.jobs, []);
});

test("living GET and POST calibrate the countdown using each request midpoint", async (t) => {
  let now = 100000;
  const screen = screenWith({
    living: async () => { now += 200; return { ...snapshot, job, serverTime: 500000, workCompletesAt: 503000 }; },
    livingAction: async () => { now += 400; return { ...snapshot, job, serverTime: 505000, workCompletesAt: 510000 }; },
  }, () => now);
  t.after(() => screen.dispose());
  await screen.restoreSession();
  await screen.refreshLiving();
  assert.equal(screen.living.workDeadline, 103100);
  await screen.performLiving({ action: "produce", item: "wood" });
  assert.equal(screen.living.workDeadline, 105400);
});

test("living handles missing endpoint, rejected actions, uncertain results, and late responses after sign-out", async (t) => {
  let reads = 0;
  let writes = 0;
  const late = deferred();
  const screen = screenWith({ living: async () => {
    if (++reads === 1) throw new ApiError(404, "request_failed");
    return reads === 4 ? late.promise : reads === 3 ? { ...snapshot, job } : snapshot;
  }, livingAction: async () => {
    if (++writes === 1) throw new ApiError(409, "tool_required");
    throw new ApiError(0, "network_error");
  } });
  t.after(() => screen.dispose());
  await screen.restoreSession();
  await screen.refreshLiving();
  assert.equal(screen.livingError, "living_unavailable");
  await screen.refreshLiving();
  const action = { action: "craft", item: "ration" };
  await screen.performLiving(action);
  assert.equal(screen.livingActionError, "tool_required");
  assert.equal(reads, 2);
  await screen.performLiving(action);
  assert.equal(screen.livingActionError, "living_action_unknown");
  assert.equal(writes, 2);
  assert.deepEqual(screen.living.jobs, [job]);
  const pending = screen.refreshLiving();
  screen.signOut();
  late.resolve(snapshot);
  await pending;
  assert.equal(screen.living, null);
  assert.equal(screen.livingLoading, false);
});

test("dynamic commodities flow through market, chart, and order using quoted prices only", async (t) => {
  const quote = (category, price) => ({ category, price, bid: null, ask: null, previousClose: price,
    lowerLimit: price - 30, upperLimit: price + 30, open: null, close: null });
  const market = { hour: 25, serverTime: 1000, phase: "continuous", quotes: [quote("wood", 437), quote("new-product", 971)] };
  const chart = { category: "new-product", day: 1, previousClose: 971, intraday: [], candles: [] };
  const order = { id: 8, category: "new-product", side: "buy", limitPrice: 971, quantity: 2, remaining: 2, status: "open", hour: 25 };
  t.mock.method(globalThis, "fetch", async (url) => Response.json(url.includes("/chart") ? chart : url.includes("/orders") ? order : market));
  const api = createApi("");
  assert.equal(isMarket(market), true);
  assert.equal(isMarketChart(chart), true);
  assert.deepEqual(marketCategories(null), ["grain", "cloth", "iron"]);
  const actual = await api.market();
  assert.deepEqual(marketCategories(actual), ["grain", "cloth", "iron", "wood", "new-product"]);
  // Creator's bundler compiles array spread of a Set to concat, which yields [Set]; keep plain strings.
  assert.ok(marketCategories(actual).every((id) => typeof id === "string"));
  assert.equal(quoteFor(actual, "wood").price, 437);
  assert.equal(quoteFor(actual, "grain"), undefined);
  assert.deepEqual(await api.chart("new-product"), chart);
  assert.deepEqual(await api.placeOrder("token", { category: "new-product", side: "buy", quantity: 2, limitPrice: 971, sentAt: 1000, gameDay: 1 }), order);
  assert.equal(isMarket({ ...market, quotes: [quote({}, 437)] }), false);
});
