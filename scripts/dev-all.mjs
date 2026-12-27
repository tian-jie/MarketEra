#!/usr/bin/env node

import { spawn } from 'node:child_process'
import {
  assertDevPortsFree,
  commands,
  mergeDevConfiguration,
  readRepoEnvFile,
  repositoryRoot,
  resolveAdminPassword,
  signalChildTree,
  stopDevAllListeners,
} from './dev-all-lib.mjs'

const args = process.argv.slice(2)
const mergedEnv = mergeDevConfiguration()
let plan
try {
  plan = commands(mergedEnv)
} catch (error) {
  console.error(`[dev-all] ${error instanceof Error ? error.message : error}`)
  process.exit(1)
}

if (args.includes('--dry-run')) {
  console.log(JSON.stringify(plan, null, 2))
} else if (args.includes('--help') || args.includes('-h')) {
  console.log(`Usage: node scripts/dev-all.mjs

Starts the game API, admin API, game UI, and admin UI. Press Ctrl+C to stop them.
Press Ctrl+C twice to force kill. Or run: npm run dev:all:stop

Listen URLs are read from the repository-root .env (see .env.example):
  MARKETERA_API_URL, MARKETERA_WEB_URL, MARKETERA_ADMIN_URL,
  MARKETERA_ADMIN_UI_URL, MARKETERA_INTERNAL_PORT

Options:
  --dry-run          Print the resolved commands without starting them.
  -h, --help         Show this help.`)
} else if (args.length > 0) {
  console.error(`Unknown argument: ${args[0]}`)
  process.exitCode = 2
} else {
  const adminPassword = resolveAdminPassword(process.env, readRepoEnvFile(repositoryRoot))
  if (adminPassword.length < 12) {
    console.error('[dev-all] Set Admin__Password in the repository-root .env to at least 12 characters.')
    process.exit(1)
  }
  try {
    assertDevPortsFree(mergedEnv)
  } catch (error) {
    console.error(`[dev-all] ${error instanceof Error ? error.message : error}`)
    process.exit(1)
  }
  const { apiUrl, webUrl, adminUrl, adminUiUrl, commands: specs } = plan
  const running = new Set()
  let stopping = false
  let exitCode = 0
  let forceTimer
  let interruptCount = 0

  console.log(`[dev-all] Game API: ${apiUrl}`)
  console.log(`[dev-all] Admin API: ${adminUrl}`)
  console.log(`[dev-all] Game: ${webUrl}`)
  console.log(`[dev-all] Admin: ${new URL('admin/', adminUiUrl).href}`)
  console.log('[dev-all] Starting all four processes; press Ctrl+C to stop (twice to force).')

  function clearForceTimer() {
    if (forceTimer !== undefined) {
      clearTimeout(forceTimer)
      forceTimer = undefined
    }
  }

  function finish(code) {
    clearForceTimer()
    stopDevAllListeners(mergedEnv, 'SIGKILL')
    process.exit(code)
  }

  function stopChildren(signal) {
    for (const child of running) signalChildTree(child, signal)
  }

  function scheduleForceKill() {
    clearForceTimer()
    forceTimer = setTimeout(() => {
      console.log('[dev-all] Grace period ended; sending SIGKILL.')
      stopChildren('SIGKILL')
      stopDevAllListeners(mergedEnv, 'SIGKILL')
    }, 3000)
    forceTimer.unref?.()
  }

  function stopAll(code, source) {
    if (stopping) return
    stopping = true
    exitCode = code
    if (source) console.log(`[dev-all] Stopping all processes after ${source}.`)
    stopChildren('SIGTERM')
    scheduleForceKill()
  }

  function childEnded(child) {
    running.delete(child)
    if (stopping && running.size === 0) finish(exitCode)
  }

  function childEnv(spec) {
    const env = {
      ...process.env,
      ...mergedEnv,
      MARKETERA_API_URL: apiUrl,
      MARKETERA_WEB_URL: webUrl,
      MARKETERA_ADMIN_URL: adminUrl,
      MARKETERA_ADMIN_UI_URL: adminUiUrl,
      ...spec.env,
    }
    delete env.Admin__Password
    if (spec.name === 'admin') env.Admin__Password = adminPassword
    return env
  }

  for (const spec of specs) {
    const child = spawn(spec.command, spec.args, {
      cwd: spec.cwd,
      env: childEnv(spec),
      stdio: 'inherit',
      detached: process.platform !== 'win32',
    })
    running.add(child)
    child.on('error', (error) => {
      console.error(`[dev-all] Could not start ${spec.name}:`, error.message)
      running.delete(child)
      stopAll(1, `${spec.name} failed to start`)
    })
    child.on('close', (code, signal) => {
      childEnded(child)
      if (!stopping) {
        if (spec.name === 'web' || spec.name === 'admin-ui') {
          if (code === 1) {
            console.error(`[dev-all] ${spec.name} exited. If Vite reports a command lock, run: npm run dev:all:stop`)
          }
        }
        stopAll(code ?? (signal === 'SIGINT' ? 130 : 1), `${spec.name} exited`)
      }
    })
  }

  function onInterrupt() {
    interruptCount += 1
    if (interruptCount >= 2) {
      console.log('[dev-all] Force stop (SIGKILL).')
      stopChildren('SIGKILL')
      finish(130)
      return
    }
    stopAll(130, 'SIGINT')
  }

  process.on('SIGINT', onInterrupt)
  process.on('SIGTERM', () => stopAll(143, 'SIGTERM'))
}