import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import TDesign from 'tdesign-vue-next'
import { RouterView } from 'vue-router'
import App from '@/App.vue'
import HomePage from '@/pages/HomePage.vue'
import ProductionPage from '@/pages/ProductionPage.vue'
import MarketPage from '@/pages/MarketPage.vue'
import LifePage from '@/pages/LifePage.vue'
import AssetsPage from '@/pages/AssetsPage.vue'
import { router } from '@/router'
import { authenticate, refreshAccount, refreshMarket, signOut } from '@/store/world'
import { installApi } from './api-fixture'

const globalOptions = {
  plugins: [TDesign, router],
}

/** TDesign 弹层动画需要一个宏任务后才完成渲染。 */
async function flushRender(): Promise<void> {
  await new Promise((resolve) => setTimeout(resolve, 30))
}

enableAutoUnmount(afterEach)
let api: ReturnType<typeof installApi>
beforeEach(async () => {
  localStorage.clear()
  signOut()
  api = installApi()
  await refreshMarket()
  await router.push('/')
})
afterEach(() => {
  signOut()
  document.documentElement.removeAttribute('theme-mode')
  delete document.documentElement.dataset.appTheme
  vi.unstubAllGlobals()
})

async function login(): Promise<void> {
  await authenticate({ username: 'farmer', password: 'test-password' }, false)
}

describe('shell', () => {
  it('renders the brand, world clock and all five nav entries', async () => {
    const wrapper = mount(App, { global: globalOptions })
    await router.isReady()
    expect(wrapper.text()).toContain('MarketEra')
    expect(wrapper.text()).toContain('LIVE YOUR ERA')
    expect(wrapper.text()).toContain('第 3 天 01:00')
    for (const label of ['世界首页', '生产经营', '交易市场', '我的生活', '资产与仓库']) {
      expect(wrapper.text()).toContain(label)
    }
  })

  it('logs in through the form and clears private state on logout', async () => {
    const wrapper = mount(App, { global: globalOptions })
    await wrapper.get('input[aria-label="用户名"]').setValue('farmer')
    await wrapper.get('input[type="password"]').setValue('test-password')
    await wrapper.get('form').trigger('submit')
    await flushPromises()
    expect(wrapper.text()).toContain('已登录：farmer')
    expect(wrapper.text()).toContain('1,234.50')
    await wrapper.get('.account-controls button').trigger('click')
    expect(wrapper.text()).not.toContain('1,234.50')
  })

  it('cycles three themes and restores the neon theme on remount', async () => {
    const wrapper = mount(App, { global: globalOptions })
    await router.isReady()
    const root = document.documentElement
    const themeButton = wrapper.get('button[aria-label="主题：橘红经典，切换到深蓝科技"]')
    expect(root.getAttribute('theme-mode')).toBe('light')
    await themeButton.trigger('click')
    expect(root.getAttribute('theme-mode')).toBe('dark')
    expect(root.dataset.appTheme).toBe('tech')
    expect(localStorage.getItem('marketera-webui-theme')).toBe('tech')
    await wrapper.get('button[aria-label="主题：深蓝科技，切换到霓虹科技"]').trigger('click')
    expect(root.getAttribute('theme-mode')).toBe('dark')
    expect(root.dataset.appTheme).toBe('neon')
    expect(localStorage.getItem('marketera-webui-theme')).toBe('neon')
    wrapper.unmount()
    const restored = mount(App, { global: globalOptions })
    expect(root.dataset.appTheme).toBe('neon')
    await restored.get('button[aria-label="主题：霓虹科技，切换到橘红经典"]').trigger('click')
    expect(root.getAttribute('theme-mode')).toBe('light')
    expect(root.dataset.appTheme).toBe('warm')
    expect(localStorage.getItem('marketera-webui-theme')).toBe('warm')
  })

  it('preserves the saved blue theme without enabling the neon scan', () => {
    localStorage.setItem('marketera-webui-theme', 'tech')
    const wrapper = mount(App, { global: globalOptions })
    expect(document.documentElement.getAttribute('theme-mode')).toBe('dark')
    expect(wrapper.get('button[title="主题"]').text()).toBe('深蓝科技')
    expect(wrapper.find('.route-scan').exists()).toBe(false)
  })

  it('restarts the decorative neon scan on navigation without remounting a reused page', async () => {
    localStorage.setItem('marketera-webui-theme', 'neon')
    await router.push('/production')
    const wrapper = mount(App, { global: globalOptions })
    const productionPage = wrapper.get('main > .page').element
    const scan = wrapper.get('.route-scan[aria-hidden="true"]').element
    await router.push('/production?mode=life')
    expect(wrapper.get('main > .page').element).toBe(productionPage)
    expect(wrapper.text()).toContain('城市居民采购口粮和衣服')
    expect(wrapper.get('.route-scan').element).not.toBe(scan)
    await wrapper.get('button[title="主题"]').trigger('click')
    expect(wrapper.find('.route-scan').exists()).toBe(false)
    expect(wrapper.get('main > .page').element).toBe(productionPage)
  })

  it('marks the correct navigation entry on nested routes and separates mobile production from life', async () => {
    await router.push('/assets/sell/grain')
    const wrapper = mount(App, { global: globalOptions })
    expect(wrapper.get('.side-nav [aria-current="location"]').text()).toBe('资产与仓库')
    await wrapper.get('.mobile-nav a[href="#/production?mode=life"]').trigger('click')
    await flushPromises()
    expect(wrapper.get('.mobile-nav [aria-current="page"]').text()).toContain('生活')
    expect(wrapper.text()).toContain('城市居民采购口粮和衣服')
    await router.push('/production?mode=gather')
    expect(wrapper.get('.mobile-nav [aria-current="page"]').text()).toContain('经营')
  })
})

describe('home page', () => {
  it('presents the town noticeboard with the world clock and links to the existing workshop and market', () => {
    const wrapper = mount(HomePage, { global: globalOptions })
    const banner = wrapper.get('header')
    expect(banner.get('h1').text()).toBe('欢迎来到 MarketEra 小镇')
    expect(banner.text()).toContain('小镇公告板')
    expect(banner.text()).toContain('第 3 天 01:00')
    expect(banner.get('a[href="#/production"]').text()).toBe('去工坊')
    expect(banner.get('a[href="#/market"]').text()).toBe('逛集市')
  })

  it('shows public prices to visitors and uses the authenticated balance and assets after login', async () => {
    localStorage.setItem('marketera-webui-v01', '{"balance":4519.49}')
    const wrapper = mount(HomePage, { global: globalOptions })
    expect(wrapper.text()).not.toContain('4,519.49')
    expect(wrapper.text()).toContain('登录后查看生产队列')
    expect(wrapper.text()).toContain('2.46')
    expect(wrapper.text()).toContain('23.00%')
    expect(wrapper.get('polyline').attributes('points')).toBe('0,82 20,10')
    await login()
    expect(wrapper.text()).toContain('1,234.50')
    expect(wrapper.text()).toContain('1,284.50')
    expect(wrapper.get('h1').text()).toBe('farmer，欢迎回到小镇')
    expect(wrapper.text()).toContain('粮食')
    expect(wrapper.text()).not.toContain('生活品质')
    expect(wrapper.text()).toContain('小镇远景')
    expect(wrapper.text()).toContain('暂未开放')
    expect(wrapper.text()).toContain('集市行情')
  })
})

describe('production page', () => {
  it('lists server recipes, queue and inventory without enabling housing', async () => {
    await login()
    const wrapper = mount(ProductionPage, { global: globalOptions })
    const text = wrapper.text()
    expect(text).toContain('生产中心')
    for (const name of ['服务器口粮', '农具']) expect(text).toContain(name)
    expect(text).toContain('生产队列')
    expect(text).toContain('常用库存')
    expect(text).toContain('88')
    expect(text).toContain('2 批排队中')
    expect(text).not.toContain('木屋')
  })

  it('opens the gather catalog and falls back to manufacturing for the deferred housing mode', async () => {
    await login()
    const wrapper = mount(ProductionPage, { global: globalOptions })
    const modes = wrapper.get('[role="radiogroup"][aria-label="生产类别"]')
    await modes.get('label:has(input[value="gather"])').trigger('click')
    expect(wrapper.text()).toContain('采集资源')
    expect(wrapper.text()).toContain('自然资源产出')
    expect(modes.text()).not.toContain('住房')
    await router.push({ name: 'production', query: { mode: 'housing' } })
    expect(wrapper.text()).toContain('制造配方')
  })

  it('shows an explicit empty state when a manufacturing filter has no matches', async () => {
    await login()
    const wrapper = mount(ProductionPage, { global: globalOptions })
    const clothing = wrapper.findAll('button').find((button) => button.text() === '服饰')!
    await clothing.trigger('click')
    expect(clothing.attributes('aria-pressed')).toBe('true')
    expect(wrapper.text()).toContain('没有符合条件的配方')
    expect(wrapper.find('button.recipe-start').exists()).toBe(false)
  })

  it('opens the production life tab from the mobile 生活 entry (user-rq 界面需求 7)', async () => {
    await router.push({ name: 'production', query: { mode: 'life' } })
    const wrapper = mount(ProductionPage, { global: globalOptions })
    expect(wrapper.text()).toContain('城市居民采购口粮和衣服')
    expect(wrapper.text()).not.toContain('营养餐')
  })

  it('submits batches and cancels a queued work item using the API responses', async () => {
    await login()
    const wrapper = mount(ProductionPage, { global: globalOptions })
    const startButtons = wrapper.findAll('button.recipe-start')
    expect(startButtons.length).toBeGreaterThan(0)
    await startButtons[0].trigger('click')
    await flushRender()
    expect(wrapper.text()).toContain('生产配方')
    expect(wrapper.text()).toContain('预计总金币成本')
    await wrapper.get('button[aria-label="增加批数"]').trigger('click')
    const confirm = wrapper.get<HTMLButtonElement>('.modal-start')
    expect(confirm.text()).toContain('加入生产队列')
    await confirm.trigger('click')
    await flushRender()
    expect(api.fetch).toHaveBeenCalledWith('/api/living/actions', expect.objectContaining({
      body: '{"action":"craft","item":"ration","quantity":2}',
      headers: { Authorization: 'Bearer test-token', 'Content-Type': 'application/json' },
    }))
    expect(wrapper.text()).toContain('服务器口粮 · 2 批排队中')
    await wrapper.findAll('.queue-job button')[1].trigger('click')
    await flushPromises()
    expect(api.fetch).toHaveBeenCalledWith('/api/living/actions', expect.objectContaining({
      body: '{"action":"cancel-work","reference":"3"}',
    }))
    expect(wrapper.text()).not.toContain('服务器口粮 · 2 批排队中')
  })

  it('adjusts production batches by one or ten without going below one or above the queue limit', async () => {
    await login()
    const wrapper = mount(ProductionPage, { global: globalOptions })
    await wrapper.get('button.recipe-start').trigger('click')
    await flushRender()
    const count = wrapper.get<HTMLInputElement>('input[aria-label="生产批数"]')
    const click = (label: string) => wrapper.get(`button[aria-label="${label}"]`).trigger('click')

    await click('增加 10 批')
    expect(count.element.value).toBe('11')
    await click('增加批数')
    expect(count.element.value).toBe('12')
    await click('减少 10 批')
    expect(count.element.value).toBe('2')
    await click('减少批数')
    expect(count.element.value).toBe('1')
    await click('减少 10 批')
    expect(count.element.value).toBe('1')
    await count.setValue('995')
    await click('增加 10 批')
    expect(count.element.value).toBe('997')
  })

  it('submits resource gathering as produce, not craft', async () => {
    await login()
    await router.push({ name: 'production', query: { mode: 'gather' } })
    const wrapper = mount(ProductionPage, { global: globalOptions })
    await wrapper.get('button.recipe-start').trigger('click')
    await flushRender()
    const count = wrapper.get('input[aria-label="生产批数"]')
    await count.setValue('998')
    expect(wrapper.get('.modal-start').attributes('disabled')).toBeDefined()
    await count.setValue('997')
    await wrapper.get('.modal-start').trigger('click')
    expect(api.fetch).toHaveBeenCalledWith('/api/living/actions', expect.objectContaining({
      body: '{"action":"produce","item":"grain","quantity":997}',
    }))
  })
})

describe('market, life and assets pages', () => {
  it('keeps the public list quote-only and opens the selected commodity chart and five-level depth', async () => {
    await router.push('/market')
    const wrapper = mount(RouterView, { global: globalOptions })
    expect(wrapper.find('form, svg[role="img"]').exists()).toBe(false)
    await wrapper.get('a[href="#/market/item/ration"]').trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('基础口粮 · 商品详情')
    expect(wrapper.text()).toContain('登录后可提交限价单')
    expect(wrapper.find('form').exists()).toBe(false)
    expect(api.fetch).toHaveBeenCalledWith('/api/market/chart?category=ration', expect.anything())
    expect(wrapper.findAll('.trade-table tbody tr')).toHaveLength(10)
    expect(wrapper.get('.trade-table tbody tr').findAll('td').map((cell) => cell.text())).toEqual(['2.30', '12'])
    expect(wrapper.text()).toContain('+23.00%')
    const [olderCandle, latestCandle] = wrapper.findAll('.candle-up, .candle-down, .candle-flat')
    const tooltip = () => wrapper.get('[role="tooltip"]').text()
    expect(wrapper.text()).not.toContain('成交额数据不可用。')
    await latestCandle.trigger('mouseenter')
    const latestDetails = tooltip()
    for (const detail of ['第 3 天', '开 2.00 G', '高 2.60 G', '低 2.00 G', '收 2.46 G', '涨跌幅 +23.00%', '成交量 12 件',
      '主动买入 2.00', '主动卖出 1.50', '集合竞价 0.50']) expect(latestDetails).toContain(detail)
    expect(wrapper.findAll('[role="tooltip"]')).toHaveLength(1)
    await latestCandle.trigger('mouseleave')
    expect(wrapper.find('[role="tooltip"]').exists()).toBe(false)
    const latestTurnover = wrapper.findAll('[aria-label="分项成交额柱图"] > g')[1]
    await latestTurnover.trigger('mouseenter')
    expect(wrapper.findAll('[role="tooltip"]')).toHaveLength(1)
    expect(tooltip()).toBe(latestDetails)
    await latestTurnover.trigger('mouseleave')
    await olderCandle.trigger('mouseenter')
    expect(tooltip()).toContain('第 1 天')
    expect(tooltip()).toContain('涨跌幅 —')
    expect(tooltip()).toContain('成交量 —')
    expect(tooltip()).toContain('主动买入 —')
    expect(wrapper.text()).toContain('第 3 天 · +23.00%')
    await wrapper.get('button[aria-pressed="false"]').trigger('click')
    expect(wrapper.find('[role="tooltip"]').exists()).toBe(false)
    expect(wrapper.find('[aria-label="当日分时价格图"] .previous-close').exists()).toBe(true)
    expect(wrapper.findAll('[aria-label="分项成交额柱图"] rect')).toHaveLength(3)
    await wrapper.get('button[aria-pressed="false"]').trigger('click')
    expect(wrapper.find('[role="tooltip"]').exists()).toBe(false)
    await wrapper.findAll('button').find((button) => button.text() === '前一根')!.trigger('click')
    expect(wrapper.text()).toContain('第 1 天 · —')
    expect(wrapper.findAll('.trade-axis')[1].text()).toBe('')
    await wrapper.get('a[href="#/market"]').trigger('click')
    await flushPromises()
    expect(wrapper.find('svg[role="img"]').exists()).toBe(false)
  })

  it('reviews a limit order before posting integer fen, then shows and cancels its active remainder', async () => {
    await login()
    await router.push('/market/item/grain')
    const wrapper = mount(RouterView, { global: globalOptions })
    await wrapper.findAll('input')[0].setValue('3.01')
    await wrapper.findAll('input')[1].setValue('2')
    await wrapper.get('form').trigger('submit')
    expect(wrapper.text()).toContain('限价超出当前涨跌停区间')
    await wrapper.findAll('input')[0].setValue('2.46')
    await wrapper.get('form').trigger('submit')
    expect(wrapper.text()).toContain('确认买入 粮食 2 件，限价 2.46 G')
    expect(api.fetch.mock.calls.some(([, options]) => options?.method === 'POST' && options.body?.toString().includes('limitPrice'))).toBe(false)
    await wrapper.get('.trade-review button').trigger('click')
    await flushPromises()
    const sent = api.fetch.mock.calls.find(([path, options]) => path === '/api/market/orders' && options?.method === 'POST')?.[1]
    expect(sent?.headers).toMatchObject({ Authorization: 'Bearer test-token' })
    expect(JSON.parse(String(sent?.body))).toEqual({ category: 'grain', side: 'buy', quantity: 2, limitPrice: 246, gameDay: 2, sentAt: expect.any(Number) })
    expect(wrapper.text()).toContain('订单 #21')
    await wrapper.get('a[href="#/market/orders"]').trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('未成交 2 / 2 件')
    await wrapper.get('button[aria-label="撤销订单 #21"]').trigger('click')
    await flushPromises()
    expect(api.fetch).toHaveBeenCalledWith('/api/market/orders/21/cancel', expect.objectContaining({ method: 'POST' }))
    expect(wrapper.text()).toContain('已取消未成交余量')
    expect(wrapper.text()).toContain('暂无活动订单')
  })

  it('submits the filled quantity directly at the upper or lower limit', async () => {
    await login()
    await router.push('/market/item/grain')
    const wrapper = mount(RouterView, { global: globalOptions })
    await wrapper.findAll('input')[1].setValue('3')
    await wrapper.findAll('button').find((button) => button.text() === '以涨停价买入')!.trigger('click')
    await flushPromises()
    const buyCall = api.fetch.mock.calls.find(([path, options]) =>
      path === '/api/market/orders' && options?.method === 'POST')
    expect(JSON.parse(String(buyCall?.[1]?.body))).toMatchObject({ side: 'buy', quantity: 3, limitPrice: 300 })
    await wrapper.get('select').setValue('sell')
    await wrapper.findAll('input')[1].setValue('2')
    await wrapper.findAll('button').find((button) => button.text() === '以跌停价卖出')!.trigger('click')
    await flushPromises()
    const sellCalls = api.fetch.mock.calls.filter(([path, options]) =>
      path === '/api/market/orders' && options?.method === 'POST')
    expect(JSON.parse(String(sellCalls.at(-1)?.[1]?.body))).toMatchObject({ side: 'sell', quantity: 2, limitPrice: 100 })
  })

  it('opens a fixed holding sell ticket, rechecks available stock at confirmation and paginates fills', async () => {
    await login()
    await router.push('/assets')
    const wrapper = mount(RouterView, { global: globalOptions })
    await flushPromises()
    expect(wrapper.text()).toContain('第 1–20 笔')
    await wrapper.findAll('button').find((button) => button.text() === '下一页')!.trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('第 21–21 笔')
    expect(wrapper.text()).toContain('已实现盈亏 +0.23 G')
    await wrapper.get('a[href="#/assets/sell/grain"]').trigger('click')
    await flushPromises()
    expect(wrapper.find('select').exists()).toBe(false)
    expect(wrapper.text()).toContain('可卖数量：67 件')
    await wrapper.findAll('input')[0].setValue('2.46')
    await wrapper.findAll('input')[1].setValue('2')
    await wrapper.get('form').trigger('submit')
    api.setAvailableQuantity(1)
    await refreshAccount()
    await wrapper.get('.trade-review button').trigger('click')
    expect(wrapper.text()).toContain('可用库存不足')
    expect(api.fetch.mock.calls.some(([path, options]) => path === '/api/market/orders' && options?.method === 'POST')).toBe(false)
    await wrapper.findAll('input')[1].setValue('1')
    await wrapper.get('form').trigger('submit')
    await wrapper.get('.trade-review button').trigger('click')
    await flushPromises()
    expect(api.fetch).toHaveBeenCalledWith('/api/market/orders', expect.objectContaining({ method: 'POST', body: expect.stringContaining('"side":"sell"') }))
    api.setAvailableQuantity(0)
    await refreshAccount()
    await wrapper.get('a[href="#/assets"]').trigger('click')
    await flushPromises()
    expect(wrapper.find('a[href="#/assets/sell/grain"]').exists()).toBe(false)
    expect(wrapper.get('.trade-row button').attributes('disabled')).toBeDefined()
  })

  it('renders market quotes and server inventory; life remains informational', async () => {
    expect(mount(MarketPage, { global: globalOptions }).text()).toContain('2.46 G')
    const life = mount(LifePage, { global: globalOptions })
    expect(life.text()).toContain('本期不开放住房')
    expect(life.find('a').exists()).toBe(false)
    const assets = mount(AssetsPage, { global: globalOptions })
    expect(assets.text()).toContain('资产与仓库')
    expect(assets.text()).toContain('登录后查看仓库')
    await login()
    expect(assets.text()).toContain('1,234.50 G')
    expect(assets.text()).toContain('可用 67 件')
    expect(assets.text()).toContain('24 / 100 小时耐久')
  })
})
