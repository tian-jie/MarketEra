import path from 'node:path'
import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vitest/config'
import vue from '@vitejs/plugin-vue'
import { mergeDevConfiguration } from '../../scripts/dev-all-lib.mjs'

const repositoryRoot = path.resolve(fileURLToPath(new URL('.', import.meta.url)), '../..')

export default defineConfig(() => {
  const env = mergeDevConfiguration(process.env)
  const target = env.MARKETERA_ADMIN_API_URL || env.MARKETERA_ADMIN_URL
  const adminUiUrl = env.MARKETERA_ADMIN_UI_URL
  if (!target || !adminUiUrl) {
    throw new Error('Set MARKETERA_ADMIN_URL and MARKETERA_ADMIN_UI_URL in the repository-root .env (see .env.example).')
  }
  const port = Number(new URL(adminUiUrl).port)
  if (!port) throw new Error('MARKETERA_ADMIN_UI_URL must include an explicit port.')
  const adminProxy = {
    '/admin/api': {
      target,
      changeOrigin: true,
      configure(proxy) {
        proxy.on('proxyReq', (proxyReq) => {
          proxyReq.setHeader('x-forwarded-proto', 'https')
        })
      },
    },
  }

  return {
    base: '/admin/',
    plugins: [vue()],
    envDir: repositoryRoot,
    resolve: { alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) } },
    server: {
      host: '127.0.0.1',
      port,
      proxy: adminProxy,
    },
    preview: { proxy: adminProxy },
    test: { environment: 'jsdom', include: ['tests/**/*.test.ts'], globals: true },
  }
})