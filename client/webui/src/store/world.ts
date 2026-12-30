import { computed, reactive } from 'vue'
import { ApiError, createApi, type Credentials, type LivingAction, type Market, type MarketChart, type Order, type OrderId, type OrderTerms, type Portfolio, type RequestTime, type TradePage } from '../../../minigame/assets/scripts/api'
import { categoryName, errorMessage, formatGameHour, maxWaitingBatches, phaseName, quoteFor } from '../../../minigame/assets/scripts/view'
import { createMarketStream } from '../../../minigame/assets/scripts/market-stream'
export { categoryName, errorMessage, maxWaitingBatches } from '../../../minigame/assets/scripts/view'

const apiBase = import.meta.env.VITE_MARKETERA_API_URL || '/api'
const api = createApi(apiBase)
const connectMarket = createMarketStream(apiBase)
const TOKEN_KEY = 'marketera-webui-session'

interface Item { id: string; name: string; kind: number }
interface ProductionBatch {
  id: number
  item: string
  quantity: number
  status: number
  workId?: number
  queuePosition?: number | null
}
interface Living {
  availableCash: number
  catalog: Item[]
  recipes: { item: string; quantity: number; hours: number; fee: number; inputs: { item: string; quantity: number }[]; tool: string | null; toolHours: number | null }[]
  inventory: { item: string; quantity: number; availableQuantity: number }[]
  assets: { id: number; item: string; remainingHours: number; designHours: number }[]
  batches: ProductionBatch[]
  job: { item: string; quantity?: number } | null
  workFailures: { id: number; item: string; remainingBatches: number; reason: string }[]
  omittedWorkFailures: number
  serverTime: number
  workCompletesAt: number | null
}

export interface RecipeItem {
  id: string
  name: string
  emoji: string
  category: 'raw' | 'food' | 'tool' | 'clothing' | 'other'
  output: number
  duration: number
  cost: number
  ingredients: { key: string; name: string; qty: number; wear?: boolean }[]
}

const icons: Record<string, string> = { grain: '🌾', wood: '🪵', iron: '⛏️', cloth: '🧵' }
const kinds: RecipeItem['category'][] = ['raw', 'food', 'tool', 'clothing', 'other', 'other']
const kindIcons = { raw: '🌿', food: '🥣', tool: '🔨', clothing: '👕', other: '📦' }
export const itemEmoji = (id: string, category: RecipeItem['category'] = 'other') => icons[id] ?? kindIcons[category]
export const money = (fen: number) =>
  (fen / 100).toLocaleString('zh-CN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

export const world = reactive({
  username: '',
  living: null as Living | null,
  portfolio: null as Portfolio | null,
  market: null as Market | null,
  chart: null as MarketChart | null,
  marketError: '',
  chartError: '',
  accountError: '',
  portfolioError: '',
  orders: null as Order[] | null,
  ordersError: '',
  trades: null as TradePage | null,
  tradesOffset: 0,
  tradesBusy: false,
  tradesError: '',
  orderError: '',
  lastOrder: null as Order | null,
  busy: false,
  restoring: false,
  now: Date.now(),
  workDeadline: null as number | null,
})

let token = ''
let marketRequest: Promise<void> | undefined
let accountRequest: Promise<boolean> | undefined
let accountVersion = 0
let tradesVersion = 0
let stopStream: (() => void) | undefined
let streaming = false
let pushVersion = 0
let serverOffset: number | undefined

export const readMarketChart = api.chart

function startStream(): void {
  if (!token || stopStream) return
  try {
    stopStream = connectMarket(token, (market) => {
      streaming = true
      pushVersion++
      serverOffset ??= market.serverTime - Date.now()
      world.market = market
      world.marketError = ''
    }, () => {
      stopStream = undefined
      streaming = false
    })
  } catch (error) {
    console.warn('Market stream unavailable; using HTTP polling.', error)
  }
}

function livingSnapshot(value: unknown): Living {
  const data = value as Partial<Living>
  if (!data || !Number.isFinite(data.availableCash) || !Number.isFinite(data.serverTime)
    || !Array.isArray(data.catalog) || !Array.isArray(data.recipes) || !Array.isArray(data.inventory)
    || !Array.isArray(data.assets) || !Array.isArray(data.batches) || !Array.isArray(data.workFailures)
    || (data.workCompletesAt !== null && !Number.isFinite(data.workCompletesAt))) {
    throw new ApiError(200, 'request_failed')
  }
  return data as Living
}

function portfolioSnapshot(data: Portfolio): Portfolio {
  if (!Number.isFinite(data.cash) || !Number.isFinite(data.availableCash) || !Array.isArray(data.holdings)
    || data.holdings.some((holding) => !holding || typeof holding.category !== 'string'
      || !Number.isSafeInteger(holding.quantity) || !Number.isSafeInteger(holding.availableQuantity)
      || holding.availableQuantity < 0 || holding.availableQuantity > holding.quantity
      || !Number.isFinite(holding.marketValue))) {
    throw new ApiError(200, 'request_failed')
  }
  return data
}

function applyLiving(living: Living): void {
  world.living = living
  world.now = Date.now()
  world.workDeadline = living.workCompletesAt == null ? null : world.now + living.workCompletesAt - living.serverTime
}

export function describeError(error: unknown): string {
  return error instanceof ApiError ? errorMessage(error.code) : '无法处理服务器响应，请重试。'
}

export const itemName = (id: string) => world.living?.catalog.find((item) => item.id === id)?.name ?? categoryName(id)
export const marketPhase = computed(() => world.market ? phaseName[world.market.phase] : '—')
export const clock = computed(() => world.market ? formatGameHour(world.market.hour) : '—')
export const grain = computed(() => world.market?.quotes.find((quote) => quote.category === 'grain'))
export const assetValue = computed(() => world.portfolio
  ? world.portfolio.cash + world.portfolio.holdings.reduce((total, item) => total + item.marketValue, 0)
  : null)
export const recipes = computed<RecipeItem[]>(() => world.living?.recipes.flatMap((recipe) => {
  const item = world.living?.catalog.find(({ id }) => id === recipe.item)
  const category = item && kinds[item.kind]
  if (!item || !category) return []
  return [{
    id: item.id, name: item.name, category, emoji: itemEmoji(item.id, category),
    output: recipe.quantity, duration: recipe.hours, cost: recipe.fee,
    ingredients: [
      ...recipe.inputs.map(({ item, quantity }) => ({ key: item, name: itemName(item), qty: quantity })),
      ...(recipe.tool ? [{ key: recipe.tool, name: itemName(recipe.tool), qty: recipe.toolHours ?? recipe.hours, wear: true }] : []),
    ],
  }]
}) ?? [])
const queuedRows = () => world.living?.batches.filter((batch) => batch.status === 1) ?? []
export const productionQueue = computed(() =>
  [...queuedRows()].sort((left, right) => (left.queuePosition ?? 0) - (right.queuePosition ?? 0)))
export const queuedBatches = computed(() => queuedRows().length)
export const batchLimit = computed(() => Math.max(0, maxWaitingBatches - queuedBatches.value + (world.living?.job ? 0 : 1)))
export const remainingSeconds = computed(() => world.workDeadline == null ? null
  : Math.max(0, Math.ceil((world.workDeadline - world.now) / 1000)))

export function refreshMarket(force = false): Promise<void> {
  if (marketRequest) return force ? marketRequest.then(() => refreshMarket(true)) : marketRequest
  startStream()
  const started = Date.now()
  const version = pushVersion
  marketRequest = Promise.all([
    streaming && !force ? undefined : api.market().then((market) => {
      serverOffset = market.serverTime - (started + Date.now()) / 2
      if (version === pushVersion) { world.market = market; world.marketError = '' }
    }, (error) => { if (!streaming || (force && version === pushVersion)) world.marketError = describeError(error) }),
    api.chart('grain').then((chart) => { world.chart = chart; world.chartError = '' },
      (error) => { world.chartError = describeError(error) }),
  ]).then(() => {}).finally(() => { marketRequest = undefined })
  return marketRequest
}

export function signOut(): void {
  token = ''
  closeMarketStream()
  sessionStorage.removeItem(TOKEN_KEY)
  accountVersion++
  accountRequest = undefined
  world.username = ''
  world.living = null
  world.portfolio = null
  world.portfolioError = ''
  world.orders = null
  world.ordersError = ''
  tradesVersion++
  world.trades = null
  world.tradesOffset = 0
  world.tradesBusy = false
  world.tradesError = ''
  world.lastOrder = null
  world.orderError = ''
  world.workDeadline = null
  world.accountError = ''
}

export function closeMarketStream(): void {
  stopStream?.()
  stopStream = undefined
  streaming = false
}

function expired(error: unknown): boolean {
  if (error instanceof ApiError && error.status === 401) {
    signOut()
    world.accountError = errorMessage('session_expired')
    return true
  }
  return false
}

function accountFailure(error: unknown): void {
  if (!expired(error)) world.accountError = describeError(error)
}

function readAccount(): Promise<boolean> {
  if (accountRequest) return accountRequest
  const version = accountVersion
  const load = <T>(request: Promise<T>, apply: (data: T) => void, fail: (message: string) => void) =>
    request.then((data) => {
      if (version !== accountVersion) return false
      apply(data)
      fail('')
      return true
    }).catch((error) => {
      if (version === accountVersion && !expired(error)) fail(describeError(error))
      return false
    })
  accountRequest = Promise.all([
    load(api.living(token).then(livingSnapshot), applyLiving, (message) => { world.accountError = message }),
    load(api.portfolio(token).then(portfolioSnapshot), (data) => { world.portfolio = data }, (message) => { world.portfolioError = message }),
    load(api.orders(token), (data) => { world.orders = data }, (message) => { world.ordersError = message }),
  ]).then((results) => results.every(Boolean)).finally(() => {
    if (version === accountVersion) accountRequest = undefined
  })
  return accountRequest
}

export function refreshAccount(): Promise<boolean> {
  return token && !world.busy ? readAccount() : Promise.resolve(false)
}

export async function refreshTrades(offset = 0): Promise<void> {
  if (!token) return
  const version = ++tradesVersion
  world.tradesBusy = true
  try {
    const data = await api.portfolioTrades(token, offset)
    if (version !== tradesVersion) return
    if (!Array.isArray(data.trades) || data.trades.some((trade) => !trade || typeof trade.category !== 'string'
      || !['buy', 'sell'].includes(trade.side)
      || ![trade.hour, trade.quantity, trade.price, trade.total].every(Number.isSafeInteger)
      || (trade.fee !== null && !Number.isSafeInteger(trade.fee))
      || (trade.realizedPnl !== null && !Number.isSafeInteger(trade.realizedPnl)))
      || (data.nextOffset !== null && (!Number.isSafeInteger(data.nextOffset) || data.nextOffset <= offset))) {
      throw new ApiError(200, 'request_failed')
    }
    world.trades = data
    world.tradesOffset = offset
    world.tradesError = ''
  } catch (error) {
    if (version === tradesVersion && !expired(error)) world.tradesError = describeError(error)
  } finally {
    if (version === tradesVersion) world.tradesBusy = false
  }
}

export function sellAvailable(category: string): number | null {
  return world.portfolio && !world.portfolioError
    ? world.portfolio.holdings.find((holding) => holding.category === category)?.availableQuantity ?? 0 : null
}

export function orderValidation({ category, side, quantity, limitPrice }: OrderTerms): string {
  const quote = quoteFor(world.market, category)
  if (!quote || world.marketError) return 'market_unavailable'
  if (limitPrice < quote.lowerLimit || limitPrice > quote.upperLimit) return 'price_out_of_band'
  if (side === 'sell') {
    const available = sellAvailable(category)
    if (available === null) return 'portfolio_unavailable'
    if (quantity > available) return 'insufficient_inventory'
  }
  return ''
}

export function placeOrder(terms: OrderTerms): Promise<void> {
  return sendOrder((session, time) => api.placeOrder(session, { ...terms, ...time }), orderValidation(terms))
}

export function cancelOrder(id: OrderId): Promise<void> {
  const valid = !world.ordersError && world.orders?.some((order) => order.id === id)
  return sendOrder((session, time) => api.cancelOrder(session, id, time), valid ? '' : 'order_not_found')
}

async function sendOrder(send: (session: string, time: RequestTime) => Promise<Order>, validation: string): Promise<void> {
  if (!token || world.busy) return
  world.lastOrder = null
  const market = world.market
  if (validation || !market || world.marketError || serverOffset === undefined) {
    world.orderError = errorMessage(validation || 'market_unavailable')
    return
  }
  const version = ++accountVersion
  accountRequest = undefined
  world.busy = true
  world.orderError = ''
  try {
    const order = await send(token, { gameDay: Math.floor(market.hour / 24), sentAt: Math.round(Date.now() + serverOffset) })
    if (version === accountVersion) world.lastOrder = order
  } catch (error) {
    if (version === accountVersion && !expired(error)) {
      world.orderError = error instanceof ApiError && error.status >= 400 && error.status < 500 && error.code !== 'request_failed'
        ? describeError(error) : errorMessage('order_unknown')
    }
  } finally {
    try {
      if (version === accountVersion) await Promise.all([readAccount(), refreshMarket(true), refreshTrades()])
    } finally {
      world.busy = false
    }
  }
}

export async function restoreSession(): Promise<void> {
  const saved = sessionStorage.getItem(TOKEN_KEY)
  if (!saved || token || world.restoring) return
  world.restoring = true
  try {
    const account = await api.session(saved)
    if (typeof account.username !== 'string' || !account.username) throw new ApiError(200, 'auth_bad_response')
    token = saved
    world.username = account.username
    startStream()
    await refreshAccount()
  } catch (error) {
    accountFailure(error)
  } finally {
    world.restoring = false
  }
}

export async function authenticate(credentials: Credentials, register: boolean): Promise<boolean> {
  if (world.busy || world.restoring || token) return false
  world.busy = true
  try {
    const account = await (register ? api.register(credentials) : api.login(credentials))
    token = account.token
    sessionStorage.setItem(TOKEN_KEY, token)
    world.username = account.username
    world.accountError = ''
    startStream()
  } catch (error) {
    world.accountError = describeError(error)
    return false
  } finally {
    world.busy = false
  }
  await refreshAccount()
  return Boolean(world.username)
}

export async function performWork(action: LivingAction): Promise<boolean> {
  if (!token || world.busy) return false
  world.busy = true
  const version = ++accountVersion
  accountRequest = undefined
  try {
    const living = livingSnapshot(await api.livingAction(token, action))
    if (version !== accountVersion) return false
    applyLiving(living)
    world.accountError = ''
    return true
  } catch (error) {
    if (version === accountVersion) accountFailure(error instanceof ApiError && (error.status === 0 || error.status >= 500 || error.status === 200)
      ? new ApiError(error.status, 'living_action_unknown') : error)
    return false
  } finally {
    world.busy = false
  }
}
