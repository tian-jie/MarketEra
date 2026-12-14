import type { LivingAction } from "./api.ts";
import { categoryName, errorMessage, formatGameHour, formatMoney, parseLimitPrice, parseQuantity } from "./view.ts";

export type LivingRow = Record<string, unknown>;
export type LivingView = {
  items: LivingRow[];
  recipes: LivingRow[];
  status: LivingRow;
  foodPolicy: LivingRow;
  jobs: LivingRow[];
  activeWork?: LivingRow;
  workQueue: LivingRow[];
  workFailures: LivingRow[];
  omittedWorkFailures: number;
  assets: LivingRow[];
  listings: LivingRow[];
  lastMealBatches: LivingRow[];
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
  mealBudget?: number;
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
    foodPolicy: record(view.foodPolicy) ?? {},
    jobs: rows(view.jobs ?? [view.job]),
    activeWork: record(view.activeWork),
    workQueue: rows(view.workQueue),
    workFailures: rows(view.workFailures),
    omittedWorkFailures: amount(view.omittedWorkFailures) ?? 0,
    assets: rows(view.assets),
    listings: rows(view.listings),
    lastMealBatches: rows(view.lastMealBatches),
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
    mealBudget: amount(record(view.foodPolicy)?.mealBudget ?? rules?.mealBudget ?? view.mealBudget),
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

export function livingLayout(height: number, showPrice: boolean, showReview: boolean) {
  let bottom = height - 12;
  const priceY = showPrice ? bottom - 44 : undefined;
  if (priceY !== undefined) bottom = priceY - 6;
  const reviewY = showReview ? bottom - 48 : undefined;
  if (reviewY !== undefined) bottom = reviewY - 6;
  return { listTop: 182, listHeight: bottom - 182, priceY, reviewY };
}

const value = (field: unknown) => amount(field) ?? "—";
const time = (field: unknown) => typeof field === "number" && amount(field) !== undefined ? formatGameHour(field) : "—";
const gold = (field: unknown) => typeof field === "number" && amount(field) !== undefined ? `${formatMoney(field)} 金币` : "—";
const stock = (view: LivingView, item: string) => view.inventory.find((entry) => entry.item === item)?.availableQuantity;

export function workButtonLabel(view: LivingView, now: number): string {
  if (view.workDeadline === undefined || !Number.isFinite(now)) return "正在工作中\n剩余时间：—\n追加排队";
  const seconds = Math.max(0, Math.ceil((view.workDeadline - now) / 1000));
  if (seconds === 0) return "正在工作中\n等待服务器结算\n追加排队";
  const hours = Math.floor(seconds / 3600);
  const minutes = Math.floor(seconds % 3600 / 60);
  const remaining = `${hours ? `${hours}时` : ""}${minutes || hours ? `${minutes}分` : ""}${seconds % 60}秒`;
  return `正在工作中\n预计剩余 ${remaining}\n追加排队`;
}

export function workCards(view: LivingView, raw: boolean, now = Date.now()): LivingCard[] {
  const active: LivingCard = { title: "生产任务", lines: view.jobs.length ? view.jobs.flatMap((job) => {
    const item = text(job.item);
    return item ? [`${livingName(view, item)} ×${value(job.quantity)} · 预计完成 ${time(job.completesHour)}`] : [];
  }) : ["没有进行中的生产任务"] };
  const queue: LivingCard[] = view.workQueue.map((work, i) => {
    const id = reference(work.id);
    const item = text(work.item) ?? "—";
    return { title: `排队 ${i + 1} · ${livingName(view, item)}`, lines: [`剩余 ${value(work.remainingBatches)} 批`],
      buttons: id ? [{ label: "取消排队", action: { action: "cancel-work", reference: id } }] : [] };
  });
  const failures: LivingCard[] = view.workFailures.length || view.omittedWorkFailures ? [{
    title: "已跳过的任务",
    lines: [
      ...view.workFailures.map((failure) => `${livingName(view, text(failure.item) ?? "—")} · 剩余 ${value(failure.remainingBatches)} 批 · ${errorMessage(text(failure.reason) ?? "request_failed")}`),
      ...(view.omittedWorkFailures ? [`另有 ${view.omittedWorkFailures} 条较早记录未显示`] : []),
    ],
    buttons: [{ label: "清除记录", action: { action: "clear-work-failures" } }],
  }] : [];
  const recipes = productionChoices(view, raw).map(({ recipe, item, action }): LivingCard => {
    const job = view.jobs.find((entry) => text(entry.item) === item);
    const inputs = rows(recipe.inputs).flatMap((input) => {
      const id = text(input.item);
      return id ? [`${livingName(view, id)} ×${value(input.quantity)}`] : [];
    });
    const tool = text(recipe.tool);
    const skill = amount(recipe.minimumSkill);
    return {
      title: livingName(view, item),
      lines: [
        `产出 ${value(recipe.quantity)} · ${value(recipe.hours)} 游戏小时 · 工费 ${gold(recipe.fee)}`,
        ...(inputs.length ? [`投料：${inputs.join("、")}`] : []),
        ...(tool ? [`工具：${livingName(view, tool)}`] : []),
        ...(skill ? [`最低技能：${skill}`] : []),
        `当前可用库存：${value(stock(view, item))}`,
        ...(job ? ["当前工作可继续追加排队"] : []),
      ],
      buttons: [{
        label: job ? workButtonLabel(view, now) : view.jobs.length ? "加入队列" : raw ? "开始采集" : "开始制造",
        action, working: !!job,
      }],
    };
  });
  if (view.activeWork) active.lines.push(`当前任务后续：${value(view.activeWork.remainingBatches)} 批`);
  const pending = [...(view.activeWork ? [view.activeWork] : []), ...view.workQueue];
  const waiting = pending.reduce<number | undefined>((total, work) => {
    const count = amount(work.remainingBatches);
    if (total === undefined || count === undefined || !Number.isSafeInteger(total + count)) return undefined;
    return total + count;
  }, 0);
  if (pending.length) active.lines.push(`等待中：${waiting ?? "—"} / 100 批`);
  const hours = pending.reduce<number | undefined>((total, work) => {
    const count = amount(work.remainingBatches);
    const duration = amount(view.recipes.find((recipe) => recipe.item === work.item)?.hours);
    if (total === undefined || count === undefined || duration === undefined) return undefined;
    const sum = total + count * duration;
    return Number.isSafeInteger(sum) ? sum : undefined;
  }, 0);
  if (pending.length) {
    const completes = amount(view.jobs[0]?.completesHour);
    const currentHours = completes !== undefined && view.hour !== undefined ? Math.max(0, completes - view.hour) : undefined;
    const total = hours !== undefined && currentHours !== undefined ? hours + currentHours : undefined;
    active.lines.push(`全部预计剩余 ${total !== undefined && Number.isSafeInteger(total) ? total : "—"} 游戏小时 · 资源不足时跳过`);
  }
  return [active, ...(recipes.length ? recipes : [{ title: "当前没有可显示的配方", lines: [] }]), ...queue, ...failures];
}

export function dailyCards(view: LivingView): LivingCard[] {
  const { status, foodPolicy, lastLuxuryUse } = view;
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
  const staple = text(foodPolicy.staple) ?? "ration";
  const mealSources = view.lastMealBatches.flatMap(({ item, batchId, quantity }) => {
    const id = reference(batchId);
    return id ? [`${livingName(view, text(item) ?? staple)} #${id} ×${value(quantity)}`] : [];
  });
  cards.push({ title: "餐食与自动补货", lines: [
    `下次餐食：${time(status.nextMealHour)}`,
    `上次餐食：${time(status.lastMealHour)} · ${status.lastMealSatisfied === true ? "已满足" : status.lastMealSatisfied === false ? "未满足" : "—"}`,
    `${livingName(view, staple)}可用：${value(stock(view, staple))} · 优先消耗可用库存`,
    `自动购买：${view.mealBudget === 0 ? "全服预算为零，不补货" : view.mealBudget !== undefined ? "缺货时按市场规则补货" : "由服务器管理"}`,
    `每餐预算 ${gold(view.mealBudget)}（全服，含手续费）· 间隔 ${value(foodPolicy.mealEveryHours)} 游戏小时`,
    ...(mealSources.length ? [`上次口粮批次：${mealSources.join("、")}`] : []),
  ] });
  for (const item of view.items) {
    const id = text(item.id ?? item.item);
    if (!id) continue;
    if (itemKind(item, "food") && (amount(item.tier) ?? 0) >= 2) cards.push({ title: livingName(view, id),
      lines: [`可用：${value(stock(view, id))} · 食用可提升心情和餐食等级`, "加餐不替代定时基础口粮"],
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
    const bot = amount(listing.sellerBotIndex);
    if (sellerId && sellerId === view.playerId) return [];
    const remote = bot !== undefined || (sellerId !== undefined && view.playerId !== undefined);
    return [{ title: `${livingName(view, item)} #${id}`,
      lines: [durability(asset), `挂牌价 ${gold(ask)}${bot !== undefined ? ` · 机器人 #${bot}` : sellerId ? " · 玩家" : ""}`],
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
