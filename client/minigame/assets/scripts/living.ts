import type { LivingAction } from "./api.ts";
import { categoryName, errorMessage, formatGameHour, formatHourOfDay, formatMoney, parseLimitPrice, parseQuantity } from "./view.ts";

export type LivingRow = Record<string, unknown>;
export type LivingView = {
  items: LivingRow[];
  recipes: LivingRow[];
  status: LivingRow;
  jobs: LivingRow[];
  activeWork?: LivingRow;
  workQueue: LivingRow[];
  workFailures: LivingRow[];
  omittedWorkFailures: number;
  assets: LivingRow[];
  listings: LivingRow[];
  lastLuxuryUse?: LivingRow;
  houses: LivingRow[];
  houseRules: LivingRow[];
  skills: LivingRow[];
  inventory: LivingRow[];
  hour?: number;
  workDeadline?: number;
  equippedClothingId?: string;
  cash?: number;
  availableCash?: number;
  housingAvailable: boolean;
  playerId?: string;
};

export const record = (value: unknown): LivingRow | undefined =>
  value !== null && typeof value === "object" && !Array.isArray(value) ? value as LivingRow : undefined;
const rows = (value: unknown): LivingRow[] => Array.isArray(value) ? value.map(record).filter((row): row is LivingRow => row !== undefined) : [];
export const text = (value: unknown) => typeof value === "string" && value.trim() ? value : undefined;
export const amount = (value: unknown) => typeof value === "number" && Number.isSafeInteger(value) && value >= 0 ? value : undefined;
const reference = (value: unknown) => typeof value === "string" && /^[1-9]\d*$/.test(value)
  ? value : (amount(value) ?? 0) > 0 ? String(value) : undefined;

export function readLiving(value: unknown, localSampleTime?: number): LivingView | undefined {
  const view = record(value);
  if (!view) return;
  const rules = record(view.rules);
  if (!rules && !record(view.status) && !record(view.job)
    && ![view.catalog, view.items, view.recipes, view.jobs, view.assets, view.houses].some(Array.isArray)) return;
  const houses = rows(view.houses);
  const houseRules = rows(view.houseRules ?? rules?.houses);
  const serverTime = amount(view.serverTime);
  const workCompletesAt = amount(view.workCompletesAt);
  const workDeadline = localSampleTime !== undefined && Number.isSafeInteger(localSampleTime) &&
    serverTime !== undefined && workCompletesAt !== undefined
    ? amount(localSampleTime + workCompletesAt - serverTime) : undefined;
  return {
    items: rows(view.catalog ?? rules?.items ?? rules?.catalog ?? view.items),
    recipes: rows(view.recipes ?? rules?.recipes),
    status: record(view.status) ?? {},
    jobs: rows(view.jobs ?? [view.job]),
    activeWork: record(view.activeWork),
    workQueue: rows(view.workQueue),
    workFailures: rows(view.workFailures),
    omittedWorkFailures: amount(view.omittedWorkFailures) ?? 0,
    assets: rows(view.assets),
    listings: rows(view.listings),
    lastLuxuryUse: record(view.lastLuxuryUse),
    houses,
    houseRules,
    housingAvailable: houses.length > 0 || houseRules.length > 0,
    playerId: text(view.playerId),
    skills: rows(view.skills),
    inventory: rows(view.inventory),
    hour: amount(view.hour),
    workDeadline,
    equippedClothingId: reference(view.equippedClothingId),
    cash: amount(view.cash),
    availableCash: amount(view.availableCash),
  };
}

export function livingName(view: LivingView | null, item: string) {
  return text(view?.items.find((entry) => (entry.id ?? entry.item) === item)?.name) ?? categoryName(item);
}

export function itemKind(item: LivingRow | undefined, kind: "raw" | "food" | "clothing" | "luxury") {
  return item?.kind === { raw: 0, food: 1, clothing: 3, luxury: 5 }[kind] || text(item?.kind)?.toLowerCase() === kind;
}

const rawItems = new Set(["grain", "wood", "cloth", "iron"]);
export function productionChoices(view: LivingView, raw: boolean) {
  return view.recipes.flatMap((recipe) => {
    const item = text(recipe.item);
    if (!item) return [];
    const catalogItem = view.items.find((entry) => (entry.id ?? entry.item) === item);
    const isRaw = itemKind(catalogItem, "raw") || (catalogItem?.kind == null && rawItems.has(item));
    if (isRaw !== raw) return [];
    const action: LivingAction = { action: raw ? "produce" : "craft", item, quantity: 1 };
    return [{ recipe, item, action }];
  });
}

export function pricedLivingAction(action: string, priceText: string, fields: Omit<LivingAction, "action" | "limitPrice"> = {}): LivingAction | undefined {
  const limitPrice = parseLimitPrice(priceText);
  if (limitPrice !== undefined) return { action, ...fields, limitPrice };
}

export function sizedWorkAction(action: LivingAction, quantityText: string): LivingAction | undefined {
  const quantity = parseQuantity(quantityText);
  if ((action.action === "produce" || action.action === "craft") && quantity !== undefined && quantity <= 2_147_483_647)
    return { ...action, quantity };
}

export type LivingCard = {
  title: string;
  lines: string[];
  buttons?: { label: string; action: LivingAction; unavailable?: boolean; working?: boolean; priceInput?: boolean; confirmation?: string }[];
};

// Content below the fixed production chrome (summary, tabs, queue strip, heading) and
// above the inventory strip and status line; price and review controls reserve space at the bottom.
export function livingLayout(height: number, showPrice: boolean, showReview: boolean) {
  const bottom = height - 106;
  const priceY = showPrice ? bottom - 44 : undefined;
  const reviewY = showReview ? (priceY ?? bottom + 6) - 54 : undefined;
  const listTop = 291;
  const controls = reviewY ?? priceY;
  return { listTop, listHeight: (controls ?? bottom) - (controls === undefined ? 0 : 6) - listTop, priceY, reviewY };
}

const value = (field: unknown) => amount(field) ?? "—";
const time = (field: unknown) => typeof field === "number" && amount(field) !== undefined ? formatGameHour(field) : "—";
const gold = (field: unknown) => typeof field === "number" && amount(field) !== undefined ? `${formatMoney(field)} 金币` : "—";
const stock = (view: LivingView, item: string) => view.inventory.find((entry) => entry.item === item)?.availableQuantity;

export function catalogKind(item: LivingRow | undefined): "raw" | "food" | "tool" | "clothing" | "luxury" | "housing" | "other" {
  const kind = item?.kind;
  const name = text(kind)?.toLowerCase();
  if (kind === 0 || name === "raw") return "raw";
  if (kind === 1 || name === "food") return "food";
  if (kind === 2 || name === "tool") return "tool";
  if (kind === 3 || name === "clothing") return "clothing";
  if (kind === 5 || name === "luxury") return "luxury";
  if (kind === 4 || name === "housing") return "housing";
  return "other";
}

const itemGlyphs: Record<string, string> = {
  grain: "🌾", wood: "🪵", cloth: "🧵", iron: "⛏️", ration: "🥣", "fine-ration": "🍲",
  "farm-tool": "🔨", clothes: "👕", "fine-clothes": "👘", jewelry: "💍", decor: "🎨",
  furniture: "🪑", plain: "🏠", luxury: "🏡",
};

export function itemGlyph(item: LivingRow | undefined, id?: string): string {
  const key = id ?? text(item?.id ?? item?.item);
  if (key && itemGlyphs[key]) return itemGlyphs[key];
  switch (catalogKind(item)) {
    case "raw": return "🌱";
    case "food": return "🥣";
    case "tool": return "🔨";
    case "clothing": return "👕";
    case "luxury": return "✦";
    case "housing": return "⌂";
    default: return "•";
  }
}

const kindLabels = { raw: "资源采集", food: "食品", tool: "工具", clothing: "服饰", luxury: "奢侈品", housing: "住房", other: "生产配方" } as const;
const workUnit = (kind: ReturnType<typeof catalogKind>) => kind === "raw" || kind === "food" ? "份" : kind === "housing" ? "套" : "件";

export function workCountdown(view: LivingView, now: number): string {
  if (view.workDeadline === undefined || !Number.isFinite(now)) return "剩余 —";
  const seconds = Math.max(0, Math.ceil((view.workDeadline - now) / 1000));
  if (seconds === 0) return "等待结算";
  const hours = Math.floor(seconds / 3600);
  const minutes = Math.floor(seconds % 3600 / 60);
  return `剩余 ${hours ? `${hours}时` : ""}${minutes || hours ? `${minutes}分` : ""}${seconds % 60}秒`;
}

export function workButtonLabel(view: LivingView, now: number): string {
  return `追加排队\n${workCountdown(view, now)}`;
}

function taskBatches(view: LivingView) {
  const job = view.jobs[0];
  if (!job) return 0;
  const active = view.activeWork && text(view.activeWork.item) === text(job.item) ? amount(view.activeWork.remainingBatches) ?? 0 : 0;
  return 1 + active;
}

export function taskFinishHour(view: LivingView): number | undefined {
  const job = view.jobs[0];
  const completes = amount(job?.completesHour);
  const hours = amount(view.recipes.find((recipe) => recipe.item === text(job?.item))?.hours);
  if (completes === undefined || hours === undefined) return undefined;
  return completes + (taskBatches(view) - 1) * hours;
}

export function waitingBatches(view: LivingView): number | undefined {
  const count = (amount(view.activeWork?.remainingBatches) ?? 0)
    + view.workQueue.reduce((sum, work) => sum + (amount(work.remainingBatches) ?? 0), 0);
  return Number.isSafeInteger(count) ? count : undefined;
}

export function maxNewBatches(view: LivingView): number {
  return Math.max(0, 100 - (waitingBatches(view) ?? 100) + (view.jobs.length ? 0 : 1));
}

export type RecipeFilter = "all" | "food" | "tool" | "clothing";

export type RecipeCardModel = {
  item: string;
  glyph: string;
  name: string;
  sublabel: string;
  output: number;
  hours: number;
  fee: number;
  outputText: string;
  formulaText: string;
  costText: string;
  working: boolean;
  buttonLabel: string;
  action: LivingAction;
};

export function recipeCatalog(view: LivingView, raw: boolean, filter: RecipeFilter = "all", now = Date.now()): RecipeCardModel[] {
  const jobItem = text(view.jobs[0]?.item);
  return productionChoices(view, raw).flatMap(({ recipe, item, action }) => {
    const catalogItem = view.items.find((entry) => (entry.id ?? entry.item) === item);
    const kind = catalogKind(catalogItem);
    if (filter !== "all" && kind !== filter) return [];
    const inputs = rows(recipe.inputs).flatMap((input) => {
      const id = text(input.item);
      return id ? [`${itemGlyph(view.items.find((entry) => (entry.id ?? entry.item) === id), id)}×${value(input.quantity)}`] : [];
    });
    const tool = text(recipe.tool);
    if (tool) inputs.push(`${itemGlyph(view.items.find((entry) => (entry.id ?? entry.item) === tool), tool)}×1`);
    const skill = amount(recipe.minimumSkill);
    const output = amount(recipe.quantity) ?? 1;
    const hours = amount(recipe.hours) ?? 0;
    const fee = amount(recipe.fee) ?? 0;
    const working = jobItem === item;
    return [{
      item,
      glyph: itemGlyph(catalogItem, item),
      name: livingName(view, item),
      sublabel: `${kindLabels[kind]} · 库存 ${value(stock(view, item))}${skill ? ` · 技能 ≥${skill}` : ""}`,
      output,
      hours,
      fee,
      outputText: `${output} ${workUnit(kind)} ／ ${hours}h`,
      formulaText: inputs.length ? inputs.join(" ＋ ") : "自然资源 · 无原料投入",
      costText: fee ? `${formatMoney(fee)} G` : "免费",
      working,
      buttonLabel: working ? workButtonLabel(view, now) : raw ? "采集" : "安排",
      action,
    }];
  });
}

export type QueueTaskModel = {
  id?: string;
  name: string;
  batchLabel: string;
  current: boolean;
  action?: LivingAction;
};

export type QueuePanelModel = {
  taskLabel: string;
  progress: number;
  percentText: string;
  waitingLabel: string;
  pendingCount: number;
  stateLabel: string;
  estimateLabel: string;
  tasks: QueueTaskModel[];
  failures: { text: string; action?: LivingAction }[];
};

export function queuePanel(view: LivingView, now: number): QueuePanelModel {
  const job = view.jobs[0];
  const batches = taskBatches(view);
  const name = job ? `${livingName(view, text(job.item) ?? "—")}${productionChoices(view, true).some((entry) => entry.item === text(job.item)) ? " · 采集" : " · 制造"}` : "";
  const finish = taskFinishHour(view);
  const totalMs = batches * (amount(view.recipes.find((recipe) => recipe.item === text(job?.item))?.hours) ?? 0) * 60_000;
  const remainingMs = view.workDeadline === undefined ? undefined : view.workDeadline - now;
  const started = amount(job?.startedHour);
  const completes = amount(job?.completesHour);
  const fallback = started !== undefined && completes !== undefined && completes > started && view.hour !== undefined
    ? Math.min(1, Math.max(0, (view.hour - started) / (completes - started))) : 0;
  const progress = totalMs > 0 && remainingMs !== undefined
    ? Math.min(1, Math.max(0, 1 - remainingMs / totalMs)) : fallback;
  const waiting = waitingBatches(view);
  const pending = [...(view.activeWork ? [view.activeWork] : []), ...view.workQueue];
  const queuedHours = view.workQueue.reduce<number | undefined>((total, work) => {
    const count = amount(work.remainingBatches);
    const duration = amount(view.recipes.find((recipe) => recipe.item === work.item)?.hours);
    if (total === undefined || count === undefined || duration === undefined) return undefined;
    const sum = total + count * duration;
    return Number.isSafeInteger(sum) ? sum : undefined;
  }, 0);
  const currentHours = finish !== undefined && view.hour !== undefined ? Math.max(0, finish - view.hour) : undefined;
  const totalHours = queuedHours !== undefined && currentHours !== undefined ? queuedHours + currentHours : undefined;
  return {
    taskLabel: job ? `${name} ×${batches} · ${workCountdown(view, now)}` : "暂无生产任务",
    progress,
    percentText: job ? `${Math.round(progress * 100)}%` : "空闲",
    waitingLabel: `${waiting ?? "—"} / 100`,
    pendingCount: pending.length,
    stateLabel: job || pending.length ? "队列运行中" : "队列空闲",
    estimateLabel: pending.length || job
      ? `全部预计剩余 ${totalHours !== undefined && Number.isSafeInteger(totalHours) ? totalHours : "—"} 游戏小时 · 资源不足时跳过` : "",
    tasks: [
      ...(job ? [{ name: `${name} ×${batches}`, batchLabel: `预计 ${finish !== undefined ? time(finish) : "—"}`, current: true }] : []),
      ...view.workQueue.map((work) => {
        const id = reference(work.id);
        const item = text(work.item) ?? "—";
        return {
          id,
          name: `${livingName(view, item)}`,
          batchLabel: `剩余 ${value(work.remainingBatches)} 批`,
          current: false,
          action: id ? { action: "cancel-work", reference: id } as LivingAction : undefined,
        };
      }),
    ],
    failures: [
      ...view.workFailures.map((failure) => ({
        text: `${livingName(view, text(failure.item) ?? "—")} · 剩余 ${value(failure.remainingBatches)} 批 · ${errorMessage(text(failure.reason) ?? "request_failed")}`,
        action: { action: "clear-work-failures" } as LivingAction,
      })),
      ...(view.omittedWorkFailures ? [{ text: `另有 ${view.omittedWorkFailures} 条较早记录未显示` }] : []),
    ],
  };
}

export type HomeProductionModel = {
  item: string;
  jobName: string;
  batchLabel: string;
  progress: number;
  finishText: string;
  remainingText: string;
  waitingLabel: string;
  pendingCount: number;
  stateLabel: string;
};

function remainingLabel(view: LivingView, now: number): string {
  if (view.workDeadline === undefined || !Number.isFinite(now)) return "剩余 —";
  const seconds = Math.max(0, Math.ceil((view.workDeadline - now) / 1000));
  if (seconds === 0) return "等待服务器结算";
  return seconds < 60 ? `剩余约 ${seconds} 秒` : `剩余约 ${Math.ceil(seconds / 60)} 分钟`;
}

export function homeProduction(view: LivingView, now: number): HomeProductionModel {
  const panel = queuePanel(view, now);
  const job = view.jobs[0];
  const finish = taskFinishHour(view);
  const jobItem = text(job?.item);
  return {
    item: jobItem ?? "",
    jobName: jobItem ? `${livingName(view, jobItem)} · ${productionChoices(view, true).some((entry) => entry.item === jobItem) ? "采集" : "制造"}` : "队列暂时空闲",
    batchLabel: job ? `×${taskBatches(view)} 批` : "可安排新任务",
    progress: panel.progress,
    finishText: job ? `预计 ${finish !== undefined ? formatHourOfDay(finish % 24) : "—"} 完成` : "生产完成后自动入库",
    remainingText: job ? remainingLabel(view, now) : "等待安排",
    waitingLabel: panel.waitingLabel,
    pendingCount: panel.pendingCount,
    stateLabel: panel.stateLabel,
  };
}

export type HomeQualityModel = {
  tag: string;
  metrics: { glyph: string; label: string; value: string }[];
};

const housingTierNames = ["暂无住房", "普通木屋", "豪华大房子"];
const foodTierNames = ["基础保障", "口粮保障", "高级餐食"];

export function homeQuality(view: LivingView | null): HomeQualityModel {
  const status = view?.status ?? {};
  const need = amount(status.needLevel);
  const tag = need === undefined ? "—" : need >= 5 ? "优越生活" : need >= 4 ? "品质生活" : need >= 3 ? "舒适生活" : need >= 2 ? "稳步提升" : "基础满足";
  const best = view?.skills.reduce<{ item: string; level: number } | undefined>((top, skill) => {
    const level = amount(skill.level);
    const item = text(skill.item);
    if (level === undefined || !item) return top;
    return !top || level > top.level ? { item, level } : top;
  }, undefined);
  return {
    tag,
    metrics: [
      { glyph: "⌂", label: "居住", value: housingTierNames[amount(status.housingTier) ?? -1] ?? "—" },
      { glyph: "🥣", label: "饮食", value: foodTierNames[amount(status.foodTier) ?? -1] ?? "—" },
      { glyph: "✦", label: "专业", value: best ? `${livingName(view, best.item)} Lv.${best.level}` : "暂无技能" },
    ],
  };
}

export type InventoryStripItem = { item: string; glyph: string; name: string; count: number };

export function inventoryStrip(view: LivingView): InventoryStripItem[] {
  return view.inventory.map((entry) => {
    const item = text(entry.item) ?? "—";
    return { item, glyph: itemGlyph(view.items.find((row) => (row.id ?? row.item) === item), item), name: livingName(view, item), count: amount(entry.availableQuantity) ?? 0 };
  });
}

export function dailyCards(view: LivingView): LivingCard[] {
  const { status, lastLuxuryUse } = view;
  const esteem = amount(status.esteem);
  const luxuryActive = (esteem ?? 0) > 0;
  const lastLuxuryItem = text(record(lastLuxuryUse?.source)?.item);
  const cards: LivingCard[] = [{ title: "人物状态", lines: [
    `心情 ${value(status.mood)} · 需求层次 ${value(status.needLevel)} · 精神面貌 ${value(status.appearance)}`,
    `社会地位 ${value(status.socialStatus)} · 晋升进度 ${value(status.promotionDays)} 天 · 宽限 ${value(status.graceDaysRemaining)} 天`,
    `餐食等级 ${value(status.foodTier)} · 衣物等级 ${value(status.clothingTier)} · 住房等级 ${value(status.housingTier)}`,
    ...(esteem !== undefined ? [`尊重加成 ${esteem}${luxuryActive ? " · 生效中" : ""}`] : []),
    ...(lastLuxuryUse ? [`最近使用：${lastLuxuryItem ? livingName(view, lastLuxuryItem) : "—"} · ${luxuryActive ? "生效至" : "到期时间"} ${time(lastLuxuryUse.expiresHour)}`] : []),
    `可用资金 ${gold(view.availableCash)} / 余额 ${gold(view.cash)}`,
    `技能：${view.skills.map((skill) => `${livingName(view, text(skill.item) ?? "—")} ${value(skill.level)}`).join("、") || "—"}`,
  ] }];
  for (const item of view.items) {
    const id = text(item.id ?? item.item);
    if (!id) continue;
    if (itemKind(item, "food") && (amount(item.tier) ?? 0) >= 2) cards.push({ title: livingName(view, id),
      lines: [`可用：${value(stock(view, id))} · 食用可提升心情和餐食等级`],
      buttons: [{ label: "食用", action: { action: "eat", item: id }, unavailable: (amount(stock(view, id)) ?? 0) === 0 }] });
    if (itemKind(item, "clothing") && (amount(stock(view, id)) ?? 0) > 0) cards.push({ title: livingName(view, id),
      lines: [`新品可用：${value(stock(view, id))}`], buttons: [{ label: "装备", action: { action: "equip", item: id } }] });
    if (itemKind(item, "luxury")) cards.push({ title: livingName(view, id),
      lines: [`可用：${value(stock(view, id))} · ${luxuryActive ? "已有尊重加成" : "使用后获得尊重加成，耐久从生产完成时起计算"}`],
      buttons: [{ label: "使用", action: { action: "use-luxury", item: id },
        unavailable: luxuryActive || (amount(stock(view, id)) ?? 0) === 0 },
      ...(luxuryActive && lastLuxuryItem === id && reference(lastLuxuryUse?.assetId)
        ? [{ label: "停止使用", action: { action: "stop-luxury" } }] : [])] });
  }
  for (const asset of view.assets) {
    const id = reference(asset.id);
    const item = text(asset.item);
    if (!item || id === undefined) continue;
    if (id === reference(lastLuxuryUse?.assetId)) continue;
    const equipped = view.equippedClothingId === id;
    const clothing = itemKind(view.items.find((entry) => (entry.id ?? entry.item) === item), "clothing");
    cards.push({ title: `${livingName(view, item)} #${id}${equipped ? " · 已装备" : ""}`,
      lines: [`剩余耐久 ${value(asset.remainingHours)} / ${value(asset.designHours)} 游戏小时`],
      buttons: equipped ? [{ label: "卸下", action: { action: "unequip" } }] : clothing && asset.askingPrice == null
        ? [{ label: "装备", action: { action: "equip", item, reference: id } }] : [] });
  }
  return cards;
}

export function usedAssetCards(view: LivingView): LivingCard[] {
  const activeTools = new Set(view.jobs.map(({ toolId }) => reference(toolId)));
  const ownedIds = new Set(view.assets.map(({ id }) => reference(id)));
  const durability = (asset: LivingRow) => `剩余耐久 ${value(asset.remainingHours)} / ${value(asset.designHours)} 游戏小时`;
  const own = view.assets.flatMap((asset): LivingCard[] => {
    const id = reference(asset.id);
    const item = text(asset.item);
    if (!id || !item) return [];
    if (id === reference(view.lastLuxuryUse?.assetId)) return [];
    const equipped = view.equippedClothingId === id;
    const inUse = activeTools.has(id);
    const listed = asset.askingPrice != null;
    return [{ title: `${livingName(view, item)} #${id}`,
      lines: [durability(asset), equipped ? "已装备 · 卸下后可挂牌" : inUse ? "任务使用中 · 完成后可挂牌"
        : listed ? `已挂牌 · ${gold(asset.askingPrice)}` : "未挂牌"],
      buttons: equipped || inUse ? [] : listed
        ? [{ label: "撤下挂牌", action: { action: "unlist-used", reference: id } }]
        : [{ label: "挂牌出售", action: { action: "list-used", reference: id }, priceInput: true }],
    }];
  });
  const available = view.listings.flatMap((listing): LivingCard[] => {
    const asset = record(listing.asset);
    if (!asset) return [];
    const id = reference(asset.id);
    const item = text(asset.item);
    const ask = amount(asset.askingPrice);
    if (!id || !item || !ask || ownedIds.has(id)) return [];
    const sellerId = text(listing.sellerId);
    if (sellerId && sellerId === view.playerId) return [];
    const remote = sellerId !== undefined && view.playerId !== undefined;
    return [{ title: `${livingName(view, item)} #${id}`,
      lines: [durability(asset), `挂牌价 ${gold(ask)}${sellerId ? " · 玩家" : ""}`],
      buttons: remote ? [{ label: "购买", action: { action: "buy-used", reference: id, limitPrice: ask } }] : [],
    }];
  });
  return [
    { title: "我的二手实例", lines: [own.length ? "不出售新品库存；请按实例挂牌。" : "没有已开启的工具或衣物实例。"] },
    ...own,
    { title: "二手市场", lines: [available.length ? "按编号和剩余耐久挑选；售价以服务器成交为准。" : "没有其他卖家在售的实例。"] },
    ...available,
  ];
}

const houseName = (kind: unknown) => kind === 0 || text(kind)?.toLowerCase() === "plain" ? "普通木屋"
  : kind === 1 || text(kind)?.toLowerCase() === "luxury" ? "豪华大房子" : text(kind) ?? "房屋";

export function housingCards(view: LivingView): LivingCard[] {
  if (!view.housingAvailable && !view.houseRules.length) return [{ title: "当前服务器未提供住房数据", lines: [] }];
  const plans = view.houseRules.flatMap((entry): LivingCard[] => {
    const kind = entry.item ?? entry.kind;
    const item = kind === 0 ? "plain" : kind === 1 ? "luxury" : text(kind)?.toLowerCase();
    if (!item) return [];
    const recipe = record(record(entry.plan)?.recipe ?? entry.recipe) ?? entry;
    const materials = record(recipe.materials);
    const inputs = rows(recipe.inputs);
    return [{ title: text(entry.name) ?? houseName(item),
      lines: [`工期 ${value(recipe.constructionHours ?? recipe.constructionDays)} ${recipe.constructionHours == null ? "游戏日" : "游戏小时"} · 设计耐久 ${value(recipe.designLifetimeHours ?? recipe.designLifetimeDays)} ${recipe.designLifetimeHours == null ? "日" : "小时"}`,
        ...(inputs.length ? [inputs.map((input) => `${livingName(view, text(input.item) ?? "—")} ${value(input.quantity)}`).join(" · ")]
          : materials ? [`木料 ${value(materials.wood)} · 铁料 ${value(materials.iron)} · 布匹 ${value(materials.cloth)}`] : [])],
      buttons: [{ label: "建房", action: { action: "build-house", item } }] }];
  });
  const houses = view.houses.flatMap((entry): LivingCard[] => {
    const house = record(entry.unit ?? entry.house) ?? entry;
    const id = reference(house.id);
    if (id === undefined) return [];
    const fields = { reference: id };
    const remaining = amount(house.remainingDurabilityDays);
    const design = amount(record(house.recipe)?.designLifetimeDays ?? house.designLifetimeDays);
    const remainingHours = amount(house.remainingDurabilityHours) ?? (remaining == null ? undefined : remaining * 24);
    const designHours = amount(record(house.recipe)?.designLifetimeHours) ?? (design == null ? undefined : design * 24);
    const ask = amount(house.askingPriceFen ?? house.askingPrice);
    const rentQuote = record(entry.rent ?? entry.rentQuote);
    const rent = amount(rentQuote?.rentFen ?? entry.rentFen);
    const repairQuote = record(entry.repair ?? entry.repairQuote);
    const repairMaterials = record(repairQuote?.materials);
    const work = record(house.work);
    const completesDay = amount(work?.completesOnDay);
    const completesHour = amount(work?.completesAtHour) ?? (completesDay === undefined ? undefined : amount(completesDay * 24));
    const lease = record(house.lease);
    const owner = record(house.owner);
    const owned = entry.isOwner ?? entry.ownedByYou ?? (view.playerId && owner ? owner.playerId === view.playerId
      : repairQuote ? true : rentQuote || owner?.playerId === null ? false : undefined);
    const rented = entry.isTenant === true || entry.rentedByYou === true || (view.playerId != null && lease?.tenantId === view.playerId);
    const buttons: NonNullable<LivingCard["buttons"]> = [];
    if (owned === true && !work && !lease) {
      if (ask != null) buttons.push({ label: "撤下挂牌", action: { action: "unlist-house", ...fields } });
      else {
        buttons.push({ label: "挂牌出售", action: { action: "list-house", ...fields }, priceInput: true });
        if (remainingHours != null && designHours != null && remainingHours * 2 < designHours)
          buttons.push({ label: "维修", action: { action: "repair-house", ...fields } });
      }
    }
    if (owned === false && !rented && !work && !lease) {
      if (ask) buttons.push({ label: "购买", action: { action: "buy-house", ...fields, limitPrice: ask } });
      if (ask == null && rent && (remaining ?? 0) > 0)
        buttons.push({ label: "租赁", action: { action: "rent-house", ...fields, limitPrice: rent } });
    }
    const product = text(house.item);
    const repairInputs = rows(repairQuote?.inputs);
    return [{ title: `${product ? livingName(view, product) : houseName(house.kind)} #${id}${owned === true ? " · 自有" : rented ? " · 我的租约" : ""}`,
      lines: [
        `耐久 ${remainingHours ?? "—"} / ${designHours ?? "—"} 小时 · ${work ? `施工中，预计${time(completesHour)}` : lease ? `已出租，至第 ${value(lease.endsOnDay)} 日（从 0 起）` : "空置"}`,
        `挂牌价 ${gold(ask)} · 租金 ${gold(rent)}${amount(rentQuote?.durationDays) ? ` / ${rentQuote?.durationDays} 日` : ""}`,
        ...(repairInputs.length ? [`维修 ${value(repairQuote?.durationHours)} 小时 · ${repairInputs.map((input) => `${livingName(view, text(input.item) ?? "—")} ${value(input.quantity)}`).join(" / ")}`]
          : repairMaterials ? [`维修 ${value(repairQuote?.durationHours ?? repairQuote?.durationDays)} ${repairQuote?.durationHours == null ? "日" : "小时"} · 木料 ${value(repairMaterials.wood)} / 铁料 ${value(repairMaterials.iron)} / 布匹 ${value(repairMaterials.cloth)}`] : []),
      ], buttons }];
  });
  return [...plans, ...(houses.length ? houses : [{ title: "暂无房源", lines: [] }])];
}
