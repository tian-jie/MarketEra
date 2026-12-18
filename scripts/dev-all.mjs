#!/usr/bin/env node

import { spawn } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import path from 'node:path'

const repositoryRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
const webRoot = path.join(repositoryRoot, 'client', 'webui')
const apiUrl = process.env.MARKETERA_API_URL ?? 'http://127.0.0.1:5000'
const webUrl = process.env.MARKETERA_WEB_URL ?? 'http://127.0.0.1:5173'
const npmCommand = process.platform === 'win32' ? 'npm.cmd' : 'npm'
const args = process.argv.slice(2)

function portFrom(url, name) {
  try {
    const parsed = new URL(url)
    return parsed.port || (parsed.protocol === 'https:' ? '443' : '80')
  } catch {
    throw new Error(`${name} must be a valid URL, received "${url}".`)
  }
}

function commands() {
  const web = new URL(webUrl)
  return [
    {
      name: 'api',
      command: 'dotnet',
      args: ['run', '--project', 'src/MarketEra.Api', '--no-launch-profile', '--urls', apiUrl],
      cwd: repositoryRoot,
    },
    {
      name: 'web',
      command: npmCommand,
      args: ['run', 'dev', '--', '--host', web.hostname.replace(/^\[|\]$/g, ''), '--port', portFrom(webUrl, 'MARKETERA_WEB_URL')],
      cwd: webRoot,
    },
  ]
}

if (args.includes('--dry-run')) {
  console.log(JSON.stringify({ apiUrl, webUrl, commands: commands() }, null, 2))
} else if (args.includes('--help') || args.includes('-h')) {
  console.log(`Usage: node scripts/dev-all.mjs

Starts the .NET API and Vue/Vite development server together. Press Ctrl+C to stop both.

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
  const running = new Set()
  let stopping = false
  let exitCode = 0

  console.log(`[dev-all] API: ${apiUrl}`)
  console.log(`[dev-all] Vue: ${webUrl}`)
  console.log('[dev-all] Starting both processes; press Ctrl+C to stop.')

  function stop(child, signal) {
    if (child.exitCode !== null || child.signalCode !== null) return
    try {
      if (process.platform === 'win32') child.kill(signal)
      else process.kill(-child.pid, signal)
    } catch (error) {
      if (error?.code !== 'ESRCH') console.error(`[dev-all] Failed to stop ${child.spawnargs[0]}:`, error)
    }
  }

  function stopAll(code, source) {
    if (stopping) return
    stopping = true
    exitCode = code
    if (source) console.log(`[dev-all] Stopping both processes after ${source}.`)
    for (const child of running) stop(child, 'SIGTERM')
  }

  function childEnded(child) {
    running.delete(child)
    if (stopping && running.size === 0) process.exitCode = exitCode
  }

  for (const spec of commands()) {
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

  process.once('SIGINT', () => stopAll(130, 'SIGINT'))
  process.once('SIGTERM', () => stopAll(143, 'SIGTERM'))
}
