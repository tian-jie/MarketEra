import { vi } from 'vitest'
import type { Order, OrderTerms } from '../../minigame/assets/scripts/api'

const grain = { category: 'grain', price: 246, previousClose: 200, lowerLimit: 100, upperLimit: 300, bid: 230, ask: null, open: null, close: null,
  bids: [{ price: 230, quantity: 12 }], asks: [] }
export const market = { hour: 49, phase: 'auction', serverTime: 2000, quotes: [grain, { ...grain, category: 'ration', price: 280 }] }
export const snapshot = {
  availableCash: 123450, serverTime: 2000, workCompletesAt: 62000,
  catalog: [
    { id: 'grain', name: '粮食', kind: 0 }, { id: 'ration', name: '服务器口粮', kind: 1 },
    { id: 'farm-tool', name: '农具', kind: 2 }, { id: 'house-plain', name: '木屋', kind: 6 },
  ],
  recipes: [
    { item: 'grain', quantity: 9, hours: 1, fee: 0, inputs: [], tool: null, toolHours: null },
    { item: 'ration', quantity: 3, hours: 7, fee: 675, inputs: [{ item: 'grain', quantity: 4 }], tool: 'farm-tool', toolHours: 2 },
    { item: 'house-plain', quantity: 1, hours: 120, fee: 0, inputs: [], tool: null, toolHours: null },
  ],
  inventory: [{ item: 'grain', quantity: 88, availableQuantity: 67 }],
  assets: [{ id: 17, item: 'farm-tool', remainingHours: 24, designHours: 100 }],
  job: { item: 'grain', quantity: 9, startedHour: 49, completesHour: 50 },
  batches: [
    { id: 101, item: 'grain', quantity: 9, status: 2, workId: 1, queuePosition: null, createdHour: 49 },
    { id: 102, item: 'grain', quantity: 18, status: 1, workId: 2, queuePosition: 0, createdHour: 49 },
  ],
  workFailures: [],
  omittedWorkFailures: 0,
}

export function installApi() {
  const socket = {
    send: vi.fn(), close: vi.fn(),
    onopen: null as (() => void) | null,
    onmessage: null as ((message: { data: string }) => void) | null,
    onclose: null as (() => void) | null,
  }
  vi.stubGlobal('WebSocket', class { constructor() { return socket } })
  let living = snapshot
  let availableQuantity = 67
  let orders: Order[] = []
  const turnover = { buy: 200, sell: 150, auction: 50 }
  const fetch = vi.fn(async (path: string, options?: RequestInit): Promise<Response> => {
    switch (path) {
      case '/api/accounts':
      case '/api/sessions': return Response.json({ username: 'farmer', token: 'test-token' })
      case '/api/session': return Response.json({ username: 'farmer' })
      case '/api/market': return Response.json(market)
      case '/api/market/chart?category=grain':
      case '/api/market/chart?category=ration': return Response.json({
        category: path.endsWith('grain') ? 'grain' : 'ration', day: 2, previousClose: 200,
        candles: [
          { day: 0, open: 210, high: 220, low: 190, close: 200, previousClose: null },
          { day: 2, open: 200, high: 260, low: 200, close: 246, turnover, volume: 12 },
        ],
        intraday: [{ hour: 0, price: 200, turnover }, { hour: 1, price: 246 }],
        turnover,
      })
      case '/api/market/orders': {
        if (options?.method !== 'POST') return Response.json(orders)
        const { category, side, quantity, limitPrice }: OrderTerms = JSON.parse(String(options.body))
        const order: Order = { id: 21, category, side, quantity, limitPrice, remaining: quantity, status: 'queued', hour: 49 }
        orders = [...orders, order]
        return Response.json(order)
      }
      case '/api/market/orders/21/cancel': {
        const [order] = orders
        orders = []
        return Response.json({ ...order, status: 'cancelled' })
      }
      case '/api/living': return Response.json(living)
      case '/api/portfolio': return Response.json({ cash: 127450, availableCash: 123450, holdings: [
        { category: 'grain', quantity: 88, availableQuantity, marketValue: 1000, totalCost: null, averageCost: null,
          bid: 230, unrealizedPnl: null, unrealizedPnlPercent: null },
      ] })
      case '/api/portfolio/trades?offset=0&limit=20':
      case '/api/portfolio/trades?offset=20&limit=20': {
        const first = path.includes('offset=0')
        return Response.json({ nextOffset: first ? 20 : null, trades: Array.from({ length: first ? 20 : 1 }, () => ({
          category: first ? 'grain' : 'ration', side: 'sell', hour: first ? 49 : 45, quantity: 1, price: 246,
          total: 246, cash: 127450, fee: 50, realizedPnl: 23,
        })) })
      }
      case '/api/living/actions': {
        const body = JSON.parse(String(options?.body))
        if (body.quantity === 7) return Response.json({ error: 'insufficient_inventory' }, { status: 400 })
        living = body.action === 'cancel-work'
          ? { ...living, batches: living.batches.filter((batch) => String(batch.workId) !== body.reference) }
          : {
              ...living,
              batches: [...living.batches, {
                id: 103,
                item: body.item,
                quantity: body.quantity,
                status: 1,
                workId: 3,
                queuePosition: living.batches.filter((batch) => batch.status === 1).length,
                createdHour: 49,
              }],
            }
        return Response.json(living)
      }
      default: throw new Error(`Unexpected API request: ${path}`)
    }
  })
  vi.stubGlobal('fetch', fetch)
  return { fetch, socket, setAvailableQuantity: (quantity: number) => { availableQuantity = quantity } }
}
