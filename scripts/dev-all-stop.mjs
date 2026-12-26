#!/usr/bin/env node

import { setTimeout as delay } from 'node:timers/promises'
import { listenerPidsOnPort, portFrom, resolveDevAllUrls, signalPid, stopDevAllListeners } from './dev-all-lib.mjs'

const args = process.argv.slice(2)
const { apiUrl, webUrl } = resolveDevAllUrls()

if (args.includes('--help') || args.includes('-h')) {
  console.log(`Usage: node scripts/dev-all-stop.mjs

Stops listeners on the dev-all API and Vite ports (default 5000 and 5173).
Respects MARKETERA_API_URL and MARKETERA_WEB_URL.

Options:
  --dry-run   List listener PIDs without killing them.
  -h, --help  Show this help.`)
  process.exit(0)
}

const apiPort = portFrom(apiUrl, 'MARKETERA_API_URL')
const webPort = portFrom(webUrl, 'MARKETERA_WEB_URL')
const listenerPids = () => [...new Set([...listenerPidsOnPort(apiPort), ...listenerPidsOnPort(webPort)])]

const before = listenerPids()

if (args.includes('--dry-run')) {
  console.log(JSON.stringify({ apiUrl, webUrl, apiPort, webPort, listenerPids: before }, null, 2))
  process.exit(0)
}

if (before.length === 0) {
  console.log(`[dev-all:stop] No listeners on ports ${apiPort} or ${webPort}.`)
  process.exit(0)
}

console.log(`[dev-all:stop] Stopping PIDs: ${before.join(', ')} (ports ${apiPort}, ${webPort})`)
stopDevAllListeners(apiUrl, webUrl, 'SIGTERM')
await delay(2500)

let remaining = listenerPids()
if (remaining.length === 0) {
  console.log('[dev-all:stop] Done.')
  process.exit(0)
}

console.log(`[dev-all:stop] Sending SIGKILL to: ${remaining.join(', ')}`)
for (const pid of remaining) {
  signalPid(pid, 'SIGKILL')
  if (process.platform !== 'win32') {
    try {
      process.kill(-pid, 'SIGKILL')
    } catch {
      // ignore
    }
  }
}

await delay(300)
remaining = listenerPids()
if (remaining.length > 0) {
  console.error(`[dev-all:stop] Still listening: ${remaining.join(', ')}`)
  process.exit(1)
}
console.log('[dev-all:stop] Done.')