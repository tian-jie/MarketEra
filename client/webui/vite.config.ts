import path from 'node:path'
import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vitest/config'
import vue from '@vitejs/plugin-vue'
import { mergeDevConfiguration } from '../../scripts/dev-all-lib.mjs'

const repositoryRoot = path.resolve(fileURLToPath(new URL('.', import.meta.url)), '../..')

export default defineConfig(() => {
  const env = mergeDevConfiguration(process.env)
  const apiUrl = env.MARKETERA_API_URL
  const webUrl = env.MARKETERA_WEB_URL
  if (!apiUrl || !webUrl) {
    throw new Error('Set MARKETERA_API_URL and MARKETERA_WEB_URL in the repository-root .env (see .env.example).')
  }
  const webPort = Number(new URL(webUrl).port)
  if (!webPort) throw new Error('MARKETERA_WEB_URL must include an explicit port.')
  const proxy = {
    '/api/': {
      target: apiUrl,
      changeOrigin: true,
      ws: true,
      rewrite: (path: string) => path.slice('/api'.length),
    },
  }

  return {
    plugins: [vue()],
    cacheDir: path.join(repositoryRoot, '.vite-cache', 'webui'),
    envDir: repositoryRoot,
    resolve: {
      alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) },
    },
    server: { port: webPort, proxy },
    preview: { proxy },
    test: {
      environment: 'jsdom',
      include: ['tests/**/*.test.ts'],
      globals: false,
    },
  }
})