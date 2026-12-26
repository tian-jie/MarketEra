#!/usr/bin/env node

import { execFileSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import path from 'node:path'

export const repositoryRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
export const webRoot = path.join(repositoryRoot, 'client', 'webui')

export function resolveDevAllUrls(env = process.env) {
  return {
    apiUrl: env.MARKETERA_API_URL ?? 'http://127.0.0.1:5000',
    webUrl: env.MARKETERA_WEB_URL ?? 'http://127.0.0.1:5173',
  }
}

export function portFrom(url, name) {
  try {
    const parsed = new URL(url)
    return parsed.port || (parsed.protocol === 'https:' ? '443' : '80')
  } catch {
    throw new Error(`${name} must be a valid URL, received "${url}".`)
  }
}

export function commands(env = process.env) {
  const { apiUrl, webUrl } = resolveDevAllUrls(env)
  const web = new URL(webUrl)
  const npmCommand = process.platform === 'win32' ? 'npm.cmd' : 'npm'
  return {
    apiUrl,
    webUrl,
    commands: [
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
    ],
  }
}

/** @returns {number[]} */
export function listenerPidsOnPort(port) {
  if (process.platform === 'win32') return []
  const portText = String(port)
  try {
    const output = execFileSync('lsof', ['-nP', `-iTCP:${portText}`, '-sTCP:LISTEN', '-t'], {
      encoding: 'utf8',
      stdio: ['ignore', 'pipe', 'ignore'],
    }).trim()
    if (!output) return []
    return [...new Set(output.split('\n').map(line => Number(line.trim())).filter(n => Number.isFinite(n) && n > 0))]
  } catch {
    return []
  }
}

export function signalPid(pid, signal) {
  if (!Number.isFinite(pid) || pid <= 0) return false
  try {
    process.kill(pid, signal)
    return true
  } catch (error) {
    return error?.code === 'ESRCH' ? false : false
  }
}

/** Kill a process and, on Unix, its process group when possible. */
export function signalChildTree(child, signal) {
  if (child.exitCode !== null || child.signalCode !== null) return
  if (process.platform === 'win32') {
    child.kill(signal)
    return
  }
  const pid = child.pid
  if (!pid) return
  try {
    process.kill(-pid, signal)
  } catch {
    signalPid(pid, signal)
  }
}

export function stopDevAllListeners(apiUrl, webUrl, signal = 'SIGTERM') {
  const ports = [portFrom(apiUrl, 'MARKETERA_API_URL'), portFrom(webUrl, 'MARKETERA_WEB_URL')]
  const seen = new Set()
  for (const port of ports) {
    for (const pid of listenerPidsOnPort(port)) {
      if (seen.has(pid)) continue
      seen.add(pid)
      signalPid(pid, signal)
      if (process.platform !== 'win32') {
        try {
          process.kill(-pid, signal)
        } catch {
          // ignore
        }
      }
    }
  }
  return [...seen]
}