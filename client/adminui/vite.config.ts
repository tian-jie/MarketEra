import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vitest/config'
import vue from '@vitejs/plugin-vue'

const target = process.env.MARKETERA_ADMIN_API_URL ?? 'http://127.0.0.1:5444'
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

export default defineConfig({
  base: '/admin/',
  plugins: [vue()],
  resolve: { alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) } },
  server: {
    host: '127.0.0.1',
    port: 5174,
    proxy: adminProxy,
  },
  preview: { proxy: adminProxy },
  test: { environment: 'jsdom', include: ['tests/**/*.test.ts'], globals: true },
})
