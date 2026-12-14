import { beforeEach, describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import TDesign from 'tdesign-vue-next'
import App from '@/App.vue'
import HomePage from '@/pages/HomePage.vue'
import ProductionPage from '@/pages/ProductionPage.vue'
import MarketPage from '@/pages/MarketPage.vue'
import LifePage from '@/pages/LifePage.vue'
import AssetsPage from '@/pages/AssetsPage.vue'
import { router } from '@/router'
import { resetWorld } from '@/store/world'

const globalOptions = {
  plugins: [TDesign, router],
  stubs: { RouterLink: { template: '<a><slot /></a>' } },
}

/** TDesign 弹层动画需要一个宏任务后才完成渲染。 */
async function flushRender(): Promise<void> {
  await new Promise((resolve) => setTimeout(resolve, 30))
}

beforeEach(async () => {
  localStorage.clear()
  resetWorld(1_700_000_000_000)
  await router.push('/')
})

describe('shell', () => {
  it('renders the brand, world clock and all five nav entries', async () => {
    const wrapper = mount(App, { global: globalOptions })
    await router.isReady()
    expect(wrapper.text()).toContain('MarketEra')
    expect(wrapper.text()).toContain('LIVE YOUR ERA')
    expect(wrapper.text()).toMatch(/第 49 天 · \d{2}:\d{2}/)
    for (const label of ['世界首页', '生产经营', '交易市场', '我的生活', '资产与仓库']) {
      expect(wrapper.text()).toContain(label)
    }
  })

  it('switches the theme class and remembers the choice', async () => {
    const wrapper = mount(App, { global: globalOptions })
    await router.isReady()
    const themeButton = wrapper.get('button[title="主题"]')
    await themeButton.trigger('click')
    expect(document.documentElement.classList.contains('theme-tech')).toBe(true)
    expect(localStorage.getItem('marketera-webui-theme')).toBe('tech')
    await themeButton.trigger('click')
    expect(document.documentElement.classList.contains('theme-tech')).toBe(false)
    expect(localStorage.getItem('marketera-webui-theme')).toBe('warm')
  })
})

describe('home page', () => {
  it('shows the prototype seed balance and the running job', () => {
    const wrapper = mount(HomePage, { global: globalOptions })
    expect(wrapper.text()).toContain('4,519.49')
    expect(wrapper.text()).toContain('让财富增长')
    expect(wrapper.text()).toContain('铁料 · 采集批次')
    expect(wrapper.text()).toContain('生活品质')
    expect(wrapper.text()).toContain('近期目标')
    expect(wrapper.text()).toContain('市场行情')
  })
})

describe('production page', () => {
  it('lists craft recipes, the queue and inventory from the prototype seed', () => {
    const wrapper = mount(ProductionPage, { global: globalOptions })
    const text = wrapper.text()
    expect(text).toContain('生产中心')
    for (const name of ['口粮', '农具', '衣服']) expect(text).toContain(name)
    expect(text).toContain('生产队列')
    expect(text).toContain('常用库存')
    expect(text).toContain('1540')
    expect(text).toContain('520')
  })

  it('switches modes to the gather catalog and to the housing placeholder', async () => {
    const wrapper = mount(ProductionPage, { global: globalOptions })
    const tabs = wrapper.findAll('.mode-tab')
    await tabs[0].trigger('click')
    expect(wrapper.text()).toContain('采集资源')
    expect(wrapper.text()).toContain('自然资源产出')
    await tabs[4].trigger('click')
    expect(wrapper.text()).toContain('住房经营')
  })

  it('opens the production life tab from the mobile 生活 entry (user-rq 界面需求 7)', async () => {
    await router.push({ name: 'production', query: { mode: 'life' } })
    const wrapper = mount(ProductionPage, { global: globalOptions })
    expect(wrapper.text()).toContain('生活与维护')
    expect(wrapper.text()).toContain('营养餐')
  })

  it('opens the recipe modal and enqueues batches', async () => {
    const wrapper = mount(ProductionPage, { global: globalOptions })
    const startButtons = wrapper.findAll('button.recipe-start')
    expect(startButtons.length).toBeGreaterThan(0)
    await startButtons[0].trigger('click')
    await flushRender()
    expect(wrapper.text()).toContain('生产配方')
    expect(wrapper.text()).toContain('本次总成本')
    const confirm = wrapper.get<HTMLButtonElement>('.modal-start')
    expect(confirm.text()).toContain('加入生产队列')
    await confirm.trigger('click')
    await flushRender()
    // TDesign 弹层关闭后内容仍留在 DOM，这里验证入队结果而不是弹层消失
    expect(wrapper.text()).toContain('3 项进行中')
    expect(wrapper.text()).toContain('口粮')
    expect(wrapper.text()).toContain('1 批 · 自动入库')
  })
})

describe('placeholder pages', () => {
  it('renders market, life and assets cards', () => {
    expect(mount(MarketPage, { global: globalOptions }).text()).toContain('交易市场')
    expect(mount(LifePage, { global: globalOptions }).text()).toContain('我的生活')
    const assets = mount(AssetsPage, { global: globalOptions })
    expect(assets.text()).toContain('资产与仓库')
    expect(assets.text()).toContain('4,519.49 G')
  })
})
