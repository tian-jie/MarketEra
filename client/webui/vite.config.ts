import { fileURLToPath, URL } from 'node:url'
import { defineConfig } from 'vitest/config'
import vue from '@vitejs/plugin-vue'

const proxy = {
  '/api/': {
    target: process.env.MARKETERA_API_URL ?? 'http://127.0.0.1:5000',
    changeOrigin: true,
    ws: true,
    rewrite: (path: string) => path.slice('/api'.length),
  },
}

export default defineConfig({
  plugins: [vue()],
  resolve: {
    alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) },
  },
  server: { port: 5173, proxy },
  preview: { proxy },
  test: {
    environment: 'jsdom',
    include: ['tests/**/*.test.ts'],
    globals: false,
  },
})
