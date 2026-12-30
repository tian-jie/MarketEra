import path from 'node:path'
import { defineConfig, devices } from '@playwright/test'
import { mergeDevConfiguration, portFrom, repositoryRoot } from '../scripts/dev-all-lib.mjs'

const e2eRoot = path.join(repositoryRoot, 'e2e-web')

const merged = mergeDevConfiguration(process.env)
const apiUrl = merged.MARKETERA_API_URL?.trim()
const webUrl = merged.MARKETERA_WEB_URL?.trim()
if (!apiUrl || !webUrl) {
  throw new Error(
    'Set MARKETERA_API_URL and MARKETERA_WEB_URL in the repository-root .env (see .env.example) before running E2E.',
  )
}

const webPort = portFrom(webUrl, 'MARKETERA_WEB_URL')
const repoRoot = repositoryRoot

export default defineConfig({
  testDir: path.join(e2eRoot, 'tests'),
  fullyParallel: false,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  workers: 1,
  timeout: 60_000,
  reporter: [['list']],
  use: {
    ...devices['Desktop Chrome'],
    baseURL: webUrl,
    trace: 'on-first-retry',
  },
  webServer: [
    {
      command: `dotnet run --project src/MarketEra.Api/MarketEra.Api.csproj --no-launch-profile --urls ${apiUrl}`,
      cwd: repoRoot,
      url: `${apiUrl}/market`,
      reuseExistingServer: !process.env.CI,
      timeout: 180_000,
      env: { ...process.env, ...merged },
    },
    {
      command: `npx vite --config vite.game.config.ts`,
      cwd: path.join(repoRoot, 'e2e-web'),
      url: webUrl,
      reuseExistingServer: !process.env.CI,
      timeout: 120_000,
      env: { ...process.env, ...merged },
    },
  ],
})