#!/usr/bin/env node

import { setTimeout as delay } from 'node:timers/promises'
import {
  devAllListenerPorts,
  listenerPidsOnPort,
  mergeDevConfiguration,
  resolveDevAllUrls,
  signalPid,
  stopDevAllListeners,
} from './dev-all-lib.mjs'

const args = process.argv.slice(2)
const mergedEnv = mergeDevConfiguration()
let urls
let ports
try {
  urls = resolveDevAllUrls(mergedEnv)
  ports = devAllListenerPorts(mergedEnv)
} catch (error) {
  console.error(`[dev-all:stop] ${error instanceof Error ? error.message : error}`)
  process.exit(1)
}
const { apiUrl, webUrl, adminUrl, adminUiUrl } = urls

if (args.includes('--help') || args.includes('-h')) {
  console.log(`Usage: node scripts/dev-all-stop.mjs

Stops listeners on the dev ports from .env (MARKETERA_* URLs and MARKETERA_INTERNAL_PORT).

Options:
  --dry-run   List listener PIDs without killing them.
  -h, --help  Show this help.`)
  process.exit(0)
}

const listenerPids = () => [...new Set(ports.flatMap(listenerPidsOnPort))]

const before = listenerPids()

if (args.includes('--dry-run')) {
  console.log(JSON.stringify({ apiUrl, webUrl, adminUrl, adminUiUrl, ports, listenerPids: before }, null, 2))
  process.exit(0)
}

if (before.length === 0) {
  console.log(`[dev-all:stop] No listeners on dev-all ports (${ports.join(', ')}).`)
  process.exit(0)
}

console.log(`[dev-all:stop] Stopping PIDs: ${before.join(', ')} (ports ${ports.join(', ')})`)
stopDevAllListeners(mergedEnv, 'SIGTERM')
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