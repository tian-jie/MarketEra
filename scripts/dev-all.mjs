#!/usr/bin/env node

import { spawn } from 'node:child_process'
import { commands, signalChildTree, stopDevAllListeners } from './dev-all-lib.mjs'

const args = process.argv.slice(2)
const plan = commands()

if (args.includes('--dry-run')) {
  console.log(JSON.stringify(plan, null, 2))
} else if (args.includes('--help') || args.includes('-h')) {
  console.log(`Usage: node scripts/dev-all.mjs

Starts the .NET API and Vue/Vite development server together. Press Ctrl+C to stop both.
Press Ctrl+C twice to force kill. Or run: npm run dev:all:stop

Environment:
  MARKETERA_API_URL  API listen URL (default: http://127.0.0.1:5000)
  MARKETERA_WEB_URL  Vite listen URL (default: http://127.0.0.1:5173)

Options:
  --dry-run          Print the resolved commands without starting them.
  -h, --help         Show this help.`)
} else if (args.length > 0) {
  console.error(`Unknown argument: ${args[0]}`)
  process.exitCode = 2
} else {
  const { apiUrl, webUrl, commands: specs } = plan
  const running = new Set()
  let stopping = false
  let exitCode = 0
  let forceTimer
  let interruptCount = 0

  console.log(`[dev-all] API: ${apiUrl}`)
  console.log(`[dev-all] Vue: ${webUrl}`)
  console.log('[dev-all] Starting both processes; press Ctrl+C to stop (twice to force).')

  function clearForceTimer() {
    if (forceTimer !== undefined) {
      clearTimeout(forceTimer)
      forceTimer = undefined
    }
  }

  function finish(code) {
    clearForceTimer()
    stopDevAllListeners(apiUrl, webUrl, 'SIGKILL')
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
      stopDevAllListeners(apiUrl, webUrl, 'SIGKILL')
    }, 3000)
    forceTimer.unref?.()
  }

  function stopAll(code, source) {
    if (stopping) return
    stopping = true
    exitCode = code
    if (source) console.log(`[dev-all] Stopping both processes after ${source}.`)
    stopChildren('SIGTERM')
    scheduleForceKill()
  }

  function childEnded(child) {
    running.delete(child)
    if (stopping && running.size === 0) finish(exitCode)
  }

  for (const spec of specs) {
    const child = spawn(spec.command, spec.args, {
      cwd: spec.cwd,
      env: process.env,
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
      if (!stopping) stopAll(code ?? (signal === 'SIGINT' ? 130 : 1), `${spec.name} exited`)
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