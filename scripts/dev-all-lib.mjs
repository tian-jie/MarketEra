#!/usr/bin/env node

import fs from 'node:fs'
import { execFileSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import path from 'node:path'

export const repositoryRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
export const webRoot = path.join(repositoryRoot, 'client', 'webui')
export const adminRoot = path.join(repositoryRoot, 'client', 'adminui')

export function readRepoEnvFile(root = repositoryRoot) {
  const envPath = path.join(root, '.env')
  if (!fs.existsSync(envPath)) return {}
  const fields = {}
  for (const line of fs.readFileSync(envPath, 'utf8').split('\n')) {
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
  return {
    apiUrl: env.MARKETERA_API_URL ?? 'http://127.0.0.1:5000',
    webUrl: env.MARKETERA_WEB_URL ?? 'http://127.0.0.1:5173',
    adminUrl: env.MARKETERA_ADMIN_URL ?? 'http://127.0.0.1:5444',
    adminUiUrl: env.MARKETERA_ADMIN_UI_URL ?? 'http://127.0.0.1:5174',
  }
}

const fallbackApiPorts = [5050, 5051, 5080, 5100]

export function commandsAvoidingBusyApiPort(env = process.env, isPortBusy = (port) => listenerPidsOnPort(port).length > 0) {
  const plan = commands(env)
  if (env.MARKETERA_API_URL) return plan
  const preferred = Number(portFrom(plan.apiUrl, 'MARKETERA_API_URL'))
  if (!isPortBusy(preferred)) return plan
  const fallback = fallbackApiPorts.find(port => !isPortBusy(port))
  if (fallback === undefined)
    throw new Error(`Port ${preferred} is already in use, and none of ${fallbackApiPorts.join(', ')} is free. Set MARKETERA_API_URL to a free listen URL.`)
  const apiUrl = `http://127.0.0.1:${fallback}`
  return {
    ...commands({ ...env, MARKETERA_API_URL: apiUrl }),
    apiPortNote: `Port ${preferred} is already in use. Using ${apiUrl} for the game API and the Vite proxy.`,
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
  const urls = resolveDevAllUrls(env)
  const { apiUrl, webUrl, adminUrl, adminUiUrl } = urls
  const web = new URL(webUrl)
  const adminUi = new URL(adminUiUrl)
  const file = readRepoEnvFile()
  const adminUsername = resolveAdminUsername(env, file)
  const npmCommand = process.platform === 'win32' ? 'npm.cmd' : 'npm'
  const internalPort = env.MARKETERA_INTERNAL_PORT ?? '5101'
  return {
    ...urls,
    adminUsername,
    promptsForPassword: false,
    adminPasswordConfigured: resolveAdminPassword(env, file).length >= 12,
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

export function stopDevAllListeners(urls, signal = 'SIGTERM') {
  const ports = [
    portFrom(urls.apiUrl, 'MARKETERA_API_URL'),
    portFrom(urls.webUrl, 'MARKETERA_WEB_URL'),
    portFrom(urls.adminUrl, 'MARKETERA_ADMIN_URL'),
    portFrom(urls.adminUiUrl, 'MARKETERA_ADMIN_UI_URL'),
  ]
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