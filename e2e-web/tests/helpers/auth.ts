import type { Page } from '@playwright/test'

export const e2ePassword = 'e2e-test-password'

export function uniqueUsername(prefix = 'e2e'): string {
  return `${prefix}-${Date.now()}-${Math.random().toString(36).slice(2, 8)}`
}

export async function registerAndLogin(page: Page, username: string, password = e2ePassword): Promise<void> {
  await page.goto('/#/')
  await page.getByRole('button', { name: '创建账号' }).click()
  await page.getByLabel('用户名').fill(username)
  await page.getByLabel('密码').fill(password)
  await page.getByRole('button', { name: '注册并登录' }).click()
  await page.getByText(`已登录：${username}`).waitFor()
}