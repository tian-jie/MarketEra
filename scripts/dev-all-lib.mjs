#!/usr/bin/env node

import fs from 'node:fs'
import { execFileSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import path from 'node:path'

export const repositoryRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
export const webRoot = path.join(repositoryRoot, 'client', 'webui')
export const adminRoot = path.join(repositoryRoot, 'client', 'adminui')

export const devUrlKeys = [
  'MARKETERA_API_URL',
  'MARKETERA_WEB_URL',
  'MARKETERA_ADMIN_URL',
  'MARKETERA_ADMIN_UI_URL',
  'MARKETERA_INTERNAL_PORT',
]

export function readEnvFile(filePath) {
  if (!fs.existsSync(filePath)) return {}
  const fields = {}
  for (const line of fs.readFileSync(filePath, 'utf8').split('\n')) {
    const text = line.trim()
    if (!text || text.startsWith('#')) continue
    const separator = text.indexOf('=')
    if (separator < 1) continue
    let value = text.slice(separator + 1).trim()
    if (value.length >= 2 && (value[0] === '"' || value[0] === "'") && value[0] === value.at(-1))
      value = value.slice(1, -1)
    fields[text.slice(0, separator).trim()] = value
  }
  return fields
}

export function readRepoEnvFile(root = repositoryRoot) {
  return readEnvFile(path.join(root, '.env'))
}

/** process.env overrides `.env`, which overrides `.env.example`. */
export function mergeDevConfiguration(env = process.env, root = repositoryRoot) {
  const example = readEnvFile(path.join(root, '.env.example'))
  const local = readEnvFile(path.join(root, '.env'))
  const merged = { ...env }
  for (const key of devUrlKeys) {
    const value = env[key]?.trim() || local[key]?.trim() || example[key]?.trim()
    if (value) merged[key] = value
  }
  return merged
}

export function resolveAdminUsername(env, fileFields) {
  const fromEnv = env.Admin__Username?.trim()
  if (fromEnv) return fromEnv
  return fileFields.Admin__Username?.trim() || 'local-operator'
}

export function resolveAdminPassword(env, fileFields) {
  const fromEnv = env.Admin__Password?.trim()
  if (fromEnv) return fromEnv
  return (fileFields.Admin__Password || fileFields.Admin_Password || '').trim()
}

export function resolveDevAllUrls(env = process.env) {
  const requireKey = (key) => {
    const value = env[key]?.trim()
    if (!value) {
      throw new Error(
        `Missing ${key}. Copy .env.example to .env and set the dev listen URLs (see MARKETERA_* entries).`,
      )
    }
    return value
  }
  return {
    apiUrl: requireKey('MARKETERA_API_URL'),
    webUrl: requireKey('MARKETERA_WEB_URL'),
    adminUrl: requireKey('MARKETERA_ADMIN_URL'),
    adminUiUrl: requireKey('MARKETERA_ADMIN_UI_URL'),
    internalPort: requireKey('MARKETERA_INTERNAL_PORT'),
  }
}

export function assertDevPortsFree(env = process.env, portProbe = listenerPidsOnPort) {
  const merged = mergeDevConfiguration(env)
  const urls = resolveDevAllUrls(merged)
  const entries = [
    ['MARKETERA_API_URL', urls.apiUrl],
    ['MARKETERA_WEB_URL', urls.webUrl],
    ['MARKETERA_ADMIN_URL', urls.adminUrl],
    ['MARKETERA_ADMIN_UI_URL', urls.adminUiUrl],
    ['MARKETERA_INTERNAL_PORT', `http://127.0.0.1:${urls.internalPort}`],
  ]
  const busy = entries.filter(([, address]) => portProbe(portFrom(address, 'dev')).length > 0)
  if (busy.length > 0) {
    const detail = busy.map(([key, address]) => `${key} (${address})`).join(', ')
    throw new Error(
      `Dev port(s) already in use: ${detail}. Change them in .env or run: npm run dev:all:stop`,
    )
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
  const merged = mergeDevConfiguration(env)
  const urls = resolveDevAllUrls(merged)
  const { apiUrl, webUrl, adminUrl, adminUiUrl, internalPort } = urls
  const web = new URL(webUrl)
  const adminUi = new URL(adminUiUrl)
  const file = readRepoEnvFile()
  const adminUsername = resolveAdminUsername(merged, file)
  const npmCommand = process.platform === 'win32' ? 'npm.cmd' : 'npm'
  return {
    ...urls,
    mergedEnv: merged,
    adminUsername,
    promptsForPassword: false,
    adminPasswordConfigured: resolveAdminPassword(merged, file).length >= 12,
    commands: [
      {
        name: 'api',
        command: 'dotnet',
        args: ['run', '--project', 'src/MarketEra.Api', '--no-launch-profile', '--urls', apiUrl],
        cwd: repositoryRoot,
      },
      {
        name: 'admin',
        command: 'dotnet',
        args: ['run', '--project', 'src/MarketEra.Admin.Api', '--no-launch-profile', '--urls', adminUrl],
        cwd: repositoryRoot,
        env: {
          Admin__Username: adminUsername,
          InternalApi__BaseUrl: `http://127.0.0.1:${internalPort}`,
          InternalApi__Port: internalPort,
          InternalApi__BindAddress: 'localhost',
        },
      },
      {
        name: 'web',
        command: npmCommand,
        args: ['run', 'dev', '--', '--host', web.hostname.replace(/^\[|\]$/g, ''), '--port', portFrom(webUrl, 'MARKETERA_WEB_URL')],
        cwd: webRoot,
      },
      {
        name: 'admin-ui',
        command: npmCommand,
        args: ['run', 'dev', '--', '--host', adminUi.hostname.replace(/^\[|\]$/g, ''), '--port', portFrom(adminUiUrl, 'MARKETERA_ADMIN_UI_URL')],
        cwd: adminRoot,
        env: { MARKETERA_ADMIN_API_URL: adminUrl },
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

export function devAllListenerPorts(env = process.env) {
  const merged = mergeDevConfiguration(env)
  const { apiUrl, webUrl, adminUrl, adminUiUrl, internalPort } = resolveDevAllUrls(merged)
  return [
    portFrom(apiUrl, 'MARKETERA_API_URL'),
    portFrom(webUrl, 'MARKETERA_WEB_URL'),
    portFrom(adminUrl, 'MARKETERA_ADMIN_URL'),
    portFrom(adminUiUrl, 'MARKETERA_ADMIN_UI_URL'),
    internalPort,
  ]
}

export function stopDevAllListeners(env = process.env, signal = 'SIGTERM') {
  const seen = new Set()
  for (const port of devAllListenerPorts(env)) {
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