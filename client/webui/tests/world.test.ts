import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { assetValue, authenticate, batchLimit, performWork, placeOrder, recipes, refreshAccount, refreshMarket, restoreSession, signOut, world } from '@/store/world'
import { installApi, market, snapshot } from './api-fixture'

beforeEach(() => {
  signOut()
  world.market = null
  world.chart = null
})
afterEach(() => {
  signOut()
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

it('registers with the API, restores the bearer session and reads private state', async () => {
  const { fetch } = installApi()
  expect(await authenticate({ username: 'farmer', password: 'test-password' }, true)).toBe(true)
  expect(fetch).toHaveBeenCalledWith('/api/accounts', expect.objectContaining({ method: 'POST' }))
  const token = sessionStorage.getItem('marketera-webui-session')!
  signOut()
  sessionStorage.setItem('marketera-webui-session', token)
  await restoreSession()
  expect(fetch).toHaveBeenCalledWith('/api/session', expect.objectContaining({ headers: { Authorization: 'Bearer test-token' } }))
  expect(world.username).toBe('farmer')
  expect(recipes.value.find((recipe) => recipe.id === 'ration')).toMatchObject({ output: 3, duration: 7, cost: 675 })
  expect(assetValue.value).toBe(128450)
})

it('uses a pushed market snapshot after login and falls back to HTTP after disconnection', async () => {
  const { socket, fetch } = installApi()
  await authenticate({ username: 'farmer', password: 'test-password' }, false)
  socket.onopen?.()
  expect(socket.send).toHaveBeenCalledWith('{"token":"test-token"}')
  socket.onmessage?.({ data: JSON.stringify({ ...market, hour: 50 }) })
  await refreshMarket()
  expect(world.market?.hour).toBe(50)
  expect(fetch.mock.calls.some(([path]) => path === '/api/market')).toBe(false)
  socket.onclose?.()
  await refreshMarket()
  expect(world.market?.hour).toBe(49)
})

it('counts waiting batches separately from the running batch and leaves checkout to the server', async () => {
  const { fetch } = installApi()
  await authenticate({ username: 'farmer', password: 'test-password' }, false)
  expect(batchLimit.value).toBe(997)
  world.living = { ...snapshot, job: null, activeWork: null, workQueue: [] }
  expect(batchLimit.value).toBe(1001)
  expect(await performWork({ action: 'craft', item: 'ration', quantity: 7 })).toBe(false)
  expect(fetch).toHaveBeenCalledWith('/api/living/actions', expect.objectContaining({
    method: 'POST', body: '{"action":"craft","item":"ration","quantity":7}',
  }))
  expect(world.accountError).toContain('可用库存不足')
  expect(world.living.availableCash).toBe(snapshot.availableCash)
})

it('uses the server clock for orders and reconciles ambiguous responses without submitting again', async () => {
  const { fetch } = installApi()
  const now = vi.spyOn(Date, 'now').mockReturnValue(100_000)
  await refreshMarket()
  await authenticate({ username: 'farmer', password: 'test-password' }, false)
  now.mockReturnValue(100_400)
  fetch.mockRejectedValueOnce(new Error('connection lost'))
  await placeOrder({ category: 'grain', side: 'buy', quantity: 1, limitPrice: 246 })
  expect(world.lastOrder).toBeNull()
  expect(world.orderError).toContain('未能确认操作结果')
  const writes = fetch.mock.calls.filter(([path, options]) => path === '/api/market/orders' && options?.method === 'POST')
  expect(writes).toHaveLength(1)
  expect(JSON.parse(String(writes[0][1]?.body))).toMatchObject({ gameDay: 2, sentAt: 2400 })
  expect(fetch.mock.calls.slice(fetch.mock.calls.indexOf(writes[0]) + 1).map(([path]) => path))
    .toEqual(expect.arrayContaining(['/api/market/orders', '/api/market', '/api/portfolio', '/api/portfolio/trades?offset=0&limit=20']))
})

it('preserves invalid-credentials feedback instead of reporting an expired session', async () => {
  const { fetch } = installApi()
  fetch.mockResolvedValueOnce(Response.json({ error: 'invalid_credentials' }, { status: 401 }))
  expect(await authenticate({ username: 'farmer', password: 'wrong-password' }, false)).toBe(false)
  expect(world.accountError).toContain('用户名或密码不正确')
})

it('shows service failures without generating data and clears private state on expiration', async () => {
  const { fetch } = installApi()
  fetch.mockRejectedValueOnce(new Error('offline'))
  await refreshMarket()
  expect(world.market).toBeNull()
  expect(world.marketError).toContain('无法连接 API')
  await authenticate({ username: 'farmer', password: 'test-password' }, false)
  fetch.mockResolvedValueOnce(new Response('{"error":"unauthorized"}', { status: 401 }))
  expect(await refreshAccount()).toBe(false)
  expect(world.living).toBeNull()
  expect(world.portfolio).toBeNull()
  expect(world.accountError).toContain('登录已失效')
  expect(sessionStorage.getItem('marketera-webui-session')).toBeNull()
})
