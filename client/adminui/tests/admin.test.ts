import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory, createRouter } from 'vue-router'
import TDesign, { Form, Popconfirm } from 'tdesign-vue-next'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import LoginPage from '../src/pages/LoginPage.vue'
import RuleEditorPage from '../src/pages/RuleEditorPage.vue'
import RuleListPage from '../src/pages/RuleListPage.vue'
import HistoryPage from '../src/pages/HistoryPage.vue'
import CityPage from '../src/pages/CityPage.vue'
import BotsPage from '../src/pages/BotsPage.vue'
import BotHistoryPage from '../src/pages/BotHistoryPage.vue'
import { api, AdminApiError } from '../src/api'
import { session } from '../src/session'
import { createApp, defineComponent } from 'vue'
import { installTDesign } from '../src/tdesign'

function testRouter(path: string, component: object) {
  const router = createRouter({ history: createMemoryHistory('/admin/'), routes: [
    { path: path.split('?')[0], component },
    { path: '/login', component: LoginPage },
    { path: '/rules/:section', component: RuleListPage },
    { path: '/rules/:section/edit', component: RuleEditorPage },
  ] })
  router.push(path)
  return router
}

beforeEach(() => { vi.restoreAllMocks(); session.username = ''; session.checked = true })
afterEach(() => vi.restoreAllMocks())

describe('admin authentication and rules', () => {
  it('registers the public TTable alias and renders real rows', async () => {
    const root = document.createElement('div')
    document.body.append(root)
    const app = createApp(defineComponent({
      template: `<t-table row-key="id" :data="[{ id: 1, name: 'grain' }]" :columns="[{ colKey: 'name', title: 'Name' }]" />`,
    }))
    installTDesign(app)
    app.mount(root)
    await flushPromises()
    expect(root.querySelector('table')).not.toBeNull()
    expect(root.textContent).toContain('grain')
    app.unmount()
  })
  it('logs in, persists the session, and navigates to the requested deep link', async () => {
    vi.spyOn(api, 'login').mockResolvedValue({ username: 'operator' })
    const router = testRouter('/login?next=%2Frules%2Fcatalog', LoginPage)
    await router.isReady()
    const wrapper = mount(LoginPage, { global: { plugins: [router, TDesign] } })
    const inputs = wrapper.findAll('input')
    await inputs[0].setValue('operator')
    await inputs[1].setValue('password')
    await wrapper.findComponent(Form).vm.$emit('submit', { validateResult: true })
    await flushPromises()
    expect(session.username).toBe('operator')
    expect(router.currentRoute.value.path).toBe('/rules/catalog')
  })

  it('routes a write error back to the editor without pretending success', async () => {
    vi.spyOn(api, 'editor').mockResolvedValue({ table: 'recipes', key: 'grain', parent: null, adding: false,
      fields: [{ name: 'output', label: '产出数量', value: '5', numeric: true, optional: false, options: [], locked: false }] })
    vi.spyOn(api, 'command').mockRejectedValue(new AdminApiError(400, 'invalid rule'))
    const router = testRouter('/rules/recipes/edit?key=grain', RuleEditorPage)
    await router.isReady()
    const wrapper = mount(RuleEditorPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    await wrapper.findComponent(Form).vm.$emit('submit', { validateResult: true })
    await flushPromises()
    expect(wrapper.text()).toContain('invalid rule')
    expect(router.currentRoute.value.path).toBe('/rules/recipes/edit')
  })

  it('submits a current-state single-record command and returns to the list on success', async () => {
    vi.spyOn(api, 'editor').mockResolvedValue({ table: 'recipes', key: 'grain', parent: null, adding: false,
      fields: [{ name: 'output', label: '产出数量', value: '5', numeric: true, optional: false, options: [], locked: false }] })
    const command = vi.spyOn(api, 'command').mockResolvedValue({})
    const router = testRouter('/rules/recipes/edit?key=grain', RuleEditorPage)
    await router.isReady()
    const wrapper = mount(RuleEditorPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    await wrapper.findComponent(Form).vm.$emit('submit', { validateResult: true })
    await flushPromises()
    expect(command).toHaveBeenCalledWith(expect.objectContaining({ table: 'recipes', key: 'grain', adding: false, deleting: false }))
    expect(router.currentRoute.value.path).toBe('/rules/recipes')
  })

  it('confirms and deletes an input through the command endpoint', async () => {
    vi.spyOn(api, 'table').mockResolvedValue({ id: 'inputs', title: '配方耗材', description: '', headers: ['配方', '耗材', '用量'],
      addLabel: null, rows: [{ key: 'wood', parent: 'clothes', cells: ['clothes', 'wood', '2'] }],
      groups: [{ key: 'clothes', label: '普通衣服 · clothes', hasRecipe: true, canAdd: true,
        rows: [{ key: 'wood', parent: 'clothes', cells: ['clothes', 'wood', '2'] }] }] })
    const command = vi.spyOn(api, 'command').mockResolvedValue({})
    const router = testRouter('/rules/inputs', RuleListPage)
    await router.isReady()
    const wrapper = mount(RuleListPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    await wrapper.findComponent(Popconfirm).vm.$emit('confirm', { e: new MouseEvent('click') })
    await flushPromises()
    expect(command).toHaveBeenCalledWith(expect.objectContaining({ table: 'inputs', key: 'wood', parent: 'clothes', deleting: true }))
  })

  it('keeps numeric editor input as exact text, including unsafe integer ranges', async () => {
    vi.spyOn(api, 'editor').mockResolvedValue({ table: 'catalog', key: 'grain', parent: null, adding: false,
      fields: [{ name: 'price', label: '初始参考价', value: '100', numeric: true, optional: false, options: [], locked: false }] })
    const command = vi.spyOn(api, 'command').mockResolvedValue({})
    const router = testRouter('/rules/catalog/edit?key=grain', RuleEditorPage)
    await router.isReady()
    const wrapper = mount(RuleEditorPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    const input = wrapper.find('input')
    expect(input.attributes('type')).toBe('text')
    expect(input.attributes('inputmode')).toBe('numeric')
    await input.setValue('900719925474099312345')
    await wrapper.findComponent(Form).vm.$emit('submit', { validateResult: true })
    await flushPromises()
    expect(command).toHaveBeenCalledWith(expect.objectContaining({
      fields: expect.objectContaining({ price: '900719925474099312345' }),
    }))
  })

  it('sends the real 100 to 101 numeric edit as a string', async () => {
    vi.spyOn(api, 'editor').mockResolvedValue({ table: 'catalog', key: 'grain', parent: null, adding: false,
      fields: [{ name: 'price', label: '初始参考价', value: '100', numeric: true, optional: false, options: [], locked: false }] })
    const command = vi.spyOn(api, 'command').mockResolvedValue({})
    const router = testRouter('/rules/catalog/edit?key=grain', RuleEditorPage)
    await router.isReady()
    const wrapper = mount(RuleEditorPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    await wrapper.find('input').setValue('101')
    await wrapper.findComponent(Form).vm.$emit('submit', { validateResult: true })
    await flushPromises()
    expect(command).toHaveBeenCalledWith(expect.objectContaining({ fields: expect.objectContaining({ price: '101' }) }))
  })

  it('shows per-recipe input groups, add entry, and missing-recipe guidance', async () => {
    vi.spyOn(api, 'table').mockResolvedValue({ id: 'inputs', title: '配方耗材', description: '', headers: ['配方', '耗材', '用量'],
      addLabel: '新增耗材', rows: [], groups: [
        { key: 'clothes', label: '普通衣服 · clothes', hasRecipe: true, canAdd: true, rows: [] },
        { key: 'grain', label: '粮食 · grain', hasRecipe: true, canAdd: false, rows: [] },
        { key: 'ornament', label: '装饰 · ornament', hasRecipe: false, canAdd: false, rows: [] },
      ] })
    const router = testRouter('/rules/inputs', RuleListPage)
    await router.isReady()
    const wrapper = mount(RuleListPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    expect(wrapper.text()).toContain('普通衣服 · clothes')
    expect(wrapper.text()).toContain('基础原料生产不允许耗材')
    expect(wrapper.text()).toContain('暂无生产配方')
    expect(wrapper.findAll('button').some(button => button.text().includes('新增耗材'))).toBe(true)
  })
})

describe('population mix', () => {
  const city = { hour: 1, population: 160, botTarget: 160, residentRatio: '1', activeBots: 160, dormantBots: 0, cityId: '00000000-0000-0000-0000-000000000001', warehouse: [] }
  it('submits robot count and resident ratio as strings', async () => {
    vi.spyOn(api, 'city').mockResolvedValue(city)
    const save = vi.spyOn(api, 'savePopulation').mockResolvedValue({ ...city, botTarget: 80, residentRatio: '1.5' })
    const saveStock = vi.spyOn(api, 'saveCityStock')
    const router = testRouter('/city', CityPage)
    await router.isReady()
    const wrapper = mount(CityPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    const inputs = wrapper.findAll('input')
    await inputs[0].setValue('80')
    await inputs[1].setValue('1.5')
    await wrapper.findComponent(Form).vm.$emit('submit', { validateResult: true })
    await flushPromises()
    expect(save).toHaveBeenCalledWith('80', '1.5')
    expect(saveStock).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('160 人')
  })

  it('lists seven demand goods and formats fractional daily demand', async () => {
    vi.spyOn(api, 'city').mockResolvedValue({
      hour: 25, population: 160, botTarget: 160, residentRatio: '1', activeBots: 160, dormantBots: 0,
      cityId: '00000000-0000-0000-0000-000000000001',
      warehouse: [
        { item: 'ration', quantity: 0, dailyDemand: 160, pendingDemand: 160, reserveTarget: 4800 },
        { item: 'fine-ration', quantity: 0, dailyDemand: 16, pendingDemand: 0, reserveTarget: 480 },
        { item: 'clothes', quantity: 0, dailyDemand: 16, pendingDemand: 0, reserveTarget: 480 },
        { item: 'fine-clothes', quantity: 0, dailyDemand: 1.6, pendingDemand: 0, reserveTarget: 48 },
        { item: 'jewelry', quantity: 0, dailyDemand: 1.6, pendingDemand: 0, reserveTarget: 48 },
        { item: 'decoration', quantity: 0, dailyDemand: 0.16, pendingDemand: 0, reserveTarget: 5 },
        { item: 'fine-furnishing', quantity: 0, dailyDemand: 0.16, pendingDemand: 0, reserveTarget: 5 },
      ],
    })
    const router = testRouter('/city', CityPage)
    await router.isReady()
    const wrapper = mount(CityPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    expect(wrapper.text()).toContain('装饰品')
    expect(wrapper.text()).toContain('0.16')
    expect(wrapper.findAll('tbody tr').length).toBe(7)
  })

  it('hides the population form when the city is absent', async () => {
    vi.spyOn(api, 'city').mockResolvedValue(null)
    const router = testRouter('/city', CityPage)
    await router.isReady()
    const wrapper = mount(CityPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    expect(wrapper.text()).toContain('当前世界未启用城市')
    expect(wrapper.find('input').exists()).toBe(false)
    expect(wrapper.text()).not.toContain('保存库存')
  })

  const stockCity = {
    hour: 25, population: 160, botTarget: 160, residentRatio: '1', activeBots: 160, dormantBots: 0,
    cityId: '00000000-0000-0000-0000-000000000001',
    warehouse: [
      { item: 'ration', quantity: 10, dailyDemand: 160, pendingDemand: 1, reserveTarget: 4800 },
      { item: 'clothes', quantity: 4, dailyDemand: 16, pendingDemand: 0, reserveTarget: 480 },
    ],
  }

  it('saves only the quantities that changed and refreshes coverage from the response', async () => {
    vi.spyOn(api, 'city').mockResolvedValue(stockCity)
    const save = vi.spyOn(api, 'saveCityStock').mockResolvedValue({
      ...stockCity,
      warehouse: [
        { ...stockCity.warehouse[0], quantity: 12 },
        { ...stockCity.warehouse[1], quantity: 0 },
      ],
    })
    const router = testRouter('/city', CityPage)
    await router.isReady()
    const wrapper = mount(CityPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    const inputs = wrapper.findAll('input')
    await inputs[2].setValue('12')
    await inputs[3].setValue('0')
    await wrapper.findAll('button').find(button => button.text().includes('保存库存'))!.trigger('click')
    await flushPromises()
    expect(save).toHaveBeenCalledWith(stockCity.cityId, [
      { item: 'ration', quantity: 12 },
      { item: 'clothes', quantity: 0 },
    ])
    expect(wrapper.text()).toContain('0.1 天')
    expect(wrapper.text()).toContain('0.0 天')
    expect(wrapper.findAll('tbody tr').length).toBe(2)
  })

  it('does not request when nothing changed', async () => {
    vi.spyOn(api, 'city').mockResolvedValue(stockCity)
    const save = vi.spyOn(api, 'saveCityStock')
    const router = testRouter('/city', CityPage)
    await router.isReady()
    const wrapper = mount(CityPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    await wrapper.findAll('button').find(button => button.text().includes('保存库存'))!.trigger('click')
    await flushPromises()
    expect(save).not.toHaveBeenCalled()
  })

  it('rejects a blank, negative, or decimal draft without a request and restores the last value', async () => {
    vi.spyOn(api, 'city').mockResolvedValue(stockCity)
    const save = vi.spyOn(api, 'saveCityStock')
    const router = testRouter('/city', CityPage)
    await router.isReady()
    const wrapper = mount(CityPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    for (const bad of ['', '-1', '1.5']) {
      await wrapper.findAll('input')[2].setValue(bad)
      await wrapper.findAll('button').find(button => button.text().includes('保存库存'))!.trigger('click')
      await flushPromises()
      expect(save).not.toHaveBeenCalled()
      expect(wrapper.text()).toContain('数量必须是 0 到 2147483647 的整数')
      expect((wrapper.findAll('input')[2].element as HTMLInputElement).value).toBe('10')
    }
  })

  it('shows the API error and restores the last saved quantity', async () => {
    vi.spyOn(api, 'city').mockResolvedValue(stockCity)
    vi.spyOn(api, 'saveCityStock').mockRejectedValue(new AdminApiError(400, 'invalid_input'))
    const router = testRouter('/city', CityPage)
    await router.isReady()
    const wrapper = mount(CityPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    await wrapper.findAll('input')[2].setValue('99')
    await wrapper.findAll('button').find(button => button.text().includes('保存库存'))!.trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('invalid_input')
    expect((wrapper.findAll('input')[2].element as HTMLInputElement).value).toBe('10')
  })

  it('refreshes stock drafts after a population save so the next stock save does not write the old quantity', async () => {
    const loaded = {
      ...stockCity,
      warehouse: [{ item: 'ration', quantity: 10, dailyDemand: 160, pendingDemand: 1, reserveTarget: 4800 }],
    }
    vi.spyOn(api, 'city').mockResolvedValue(loaded)
    vi.spyOn(api, 'savePopulation').mockResolvedValue({
      ...loaded,
      botTarget: 80,
      warehouse: [{ ...loaded.warehouse[0], quantity: 5 }],
    })
    const saveStock = vi.spyOn(api, 'saveCityStock')
    const router = testRouter('/city', CityPage)
    await router.isReady()
    const wrapper = mount(CityPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    await wrapper.findAll('input')[0].setValue('80')
    await wrapper.findComponent(Form).vm.$emit('submit', { validateResult: true })
    await flushPromises()
    expect((wrapper.findAll('input')[2].element as HTMLInputElement).value).toBe('5')
    await wrapper.findAll('button').find(button => button.text().includes('保存库存'))!.trigger('click')
    await flushPromises()
    expect(saveStock).not.toHaveBeenCalled()
  })

  it('shows active and dormant bots', async () => {
    vi.spyOn(api, 'bots').mockResolvedValue({ hour: 8, rules: { catalog: [] }, bots: [
      { index: 0, job: null, target: null, funding: false, dormant: false },
      { index: 1, job: null, target: null, funding: false, dormant: true },
    ] })
    const router = testRouter('/bots', BotsPage)
    await router.isReady()
    const wrapper = mount(BotsPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    expect(wrapper.text()).toContain('1 台在岗')
    expect(wrapper.text()).toContain('1 台休眠')
    expect(wrapper.text()).toContain('休眠')
  })
})

describe('history compatibility and expiration', () => {
  it('renders nullable city flows as em dashes and paginates newest/older', async () => {
    const history = vi.spyOn(api, 'cityHistory').mockResolvedValue({ rules: { catalog: [] }, days: [
      ...Array.from({ length: 31 }, (_, index) => ({ day: 30 - index, population: 160, rations: 1, clothes: 1,
        rationsReceived: index === 0 ? null : 1, rationsIssued: index === 0 ? null : 1,
        clothesReceived: null, clothesIssued: null })),
    ] })
    const router = createRouter({ history: createMemoryHistory('/admin/'), routes: [{ path: '/city/history', component: HistoryPage }] })
    await router.push('/city/history'); await router.isReady()
    const wrapper = mount(HistoryPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    expect(wrapper.text()).toContain('—')
    expect(wrapper.text()).toContain('第 1 页')
    await [...wrapper.findAll('button')].find(button => button.text().includes('较早记录'))!.trigger('click')
    await flushPromises()
    expect(history).toHaveBeenLastCalledWith(2)
  })

  it('classifies a 401 as an expired admin session', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify({ error: 'unauthorized' }), {
      status: 401, headers: { 'Content-Type': 'application/json' },
    }))
    await expect(api.session()).rejects.toMatchObject({ status: 401 })
    expect(fetchMock).toHaveBeenCalled()
  })

  it('renders keyboard-focusable bot bars with axis, raw hours, percent and capacity', async () => {
    vi.spyOn(api, 'botHistory').mockResolvedValue({
      rules: { catalog: [{ id: 'grain', name: '粮食' }] },
      days: [{ day: 0, hoursObserved: 6, idleHours: 480, workHours: { grain: 480 } }],
    })
    const router = createRouter({ history: createMemoryHistory('/admin/'), routes: [{ path: '/bots/history', component: BotHistoryPage }] })
    await router.push('/bots/history'); await router.isReady()
    const wrapper = mount(BotHistoryPage, { global: { plugins: [router, TDesign] } })
    await flushPromises()
    const bar = wrapper.find('button.chart-hit')
    expect(bar.attributes('aria-describedby')).toBe('bot-chart-day-0')
    expect(wrapper.text()).toContain('100%')
    expect(wrapper.text()).toContain('容量 3840 工时')
    expect(wrapper.text()).toContain('12.50% · 480 工时')
  })
})
