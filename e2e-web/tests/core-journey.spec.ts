import { expect, test } from '@playwright/test'
import { e2ePassword, registerAndLogin, uniqueUsername } from './helpers/auth'

test.describe('MarketEra web core journey', () => {
  test('public visitor can browse home and market without placing orders', async ({ page }) => {
    await page.goto('/#/')
    await expect(page.getByRole('heading', { name: '欢迎来到 MarketEra 小镇' })).toBeVisible()
    await expect(page.locator('.world-clock')).toBeVisible()

    await page.getByRole('link', { name: '逛集市' }).click()
    await expect(page.getByRole('heading', { name: '交易市场' })).toBeVisible()
    await expect(page.getByRole('heading', { name: '商品行情' })).toBeVisible()

    const firstQuote = page.locator('.trade-quote').first()
    await expect(firstQuote).toBeVisible()
    await firstQuote.click()
    await expect(page.getByRole('heading', { name: /商品详情/ })).toBeVisible()
    await expect(page.getByText('登录后可提交限价单。')).toBeVisible()
    await expect(page.locator('.trade-form')).toHaveCount(0)
  })

  test('registered player navigates production, assets, and can review a limit order', async ({ page }) => {
    const username = uniqueUsername()
    await registerAndLogin(page, username)

    await page.locator('.side-nav').getByRole('link', { name: '生产经营' }).click()
    await expect(page.getByRole('heading', { name: '生产中心' })).toBeVisible()
    await expect(page.getByText('生产队列')).toBeVisible()
    await page.getByRole('radiogroup', { name: '生产类别' }).getByText('采集', { exact: true }).click()
    await expect(page.getByRole('heading', { name: '采集资源' })).toBeVisible()

    const startRecipe = page.getByRole('button', { name: '开始采集' }).first()
    await expect(startRecipe).toBeEnabled({ timeout: 30_000 })
    await startRecipe.click()
    await expect(page.getByText('生产配方')).toBeVisible()
    await page.getByRole('button', { name: '加入生产队列' }).click()
    await expect(page.locator('.queue-job').filter({ hasText: /件排队中|件产出|生产中/ })).toBeVisible()

    await page.locator('.side-nav').getByRole('link', { name: '资产与仓库' }).click()
    await expect(page.getByRole('heading', { name: '资产与仓库' })).toBeVisible()
    await expect(page.getByLabel('资产概览')).toBeVisible()
    await expect(page.getByText('资产估值')).toBeVisible()

    await page.locator('.side-nav').getByRole('link', { name: '交易市场' }).click()
    await page.locator('.trade-quote').first().click()
    await expect(page.getByRole('heading', { name: '限价委托' })).toBeVisible()
    await page.locator('.trade-form input[inputmode="numeric"]').fill('1')
    await page.getByRole('button', { name: '以涨停价买入' }).click()
    await expect(page.getByText(/订单 #\d+：/)).toBeVisible({ timeout: 30_000 })

    await page.locator('.side-nav').getByRole('link', { name: '交易市场' }).click()
    await page.getByRole('link', { name: '活动订单' }).click()
    await expect(page.getByRole('heading', { name: '活动订单' })).toBeVisible()
    await expect(page.getByRole('button', { name: /撤销订单 #/ }).first()).toBeVisible()

    await page.getByRole('button', { name: '退出登录' }).click()
    await expect(page.getByRole('button', { name: '登录' })).toBeVisible()
    await expect(page.getByText(`已登录：${username}`)).toHaveCount(0)
  })

  test('life page explains city demand without personal actions', async ({ page }) => {
    await registerAndLogin(page, uniqueUsername(), e2ePassword)
    await page.locator('.side-nav').getByRole('link', { name: '我的生活' }).click()
    await expect(page.getByRole('heading', { name: '城市生活' })).toBeVisible()
    await expect(page.getByText(/口粮|衣服/)).toBeVisible()
  })
})