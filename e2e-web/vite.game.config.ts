import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import { mergeDevConfiguration, repositoryRoot, webRoot } from '../scripts/dev-all-lib.mjs'

const webSrc = path.join(webRoot, 'src')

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
      rewrite: (p: string) => p.slice('/api'.length),
    },
  }

  return {
    root: webRoot,
    plugins: [vue()],
    cacheDir: path.join(repositoryRoot, '.vite-cache', 'webui-e2e'),
    envDir: repositoryRoot,
    resolve: {
      alias: { '@': webSrc },
    },
    server: { host: '127.0.0.1', port: webPort, strictPort: true, proxy },
    preview: { proxy },
  }
})