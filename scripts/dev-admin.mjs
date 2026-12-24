#!/usr/bin/env node

import http from 'node:http'
import net from 'node:net'
import { spawn } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import path from 'node:path'

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
const gameUrl = new URL(process.env.MARKETERA_API_URL ?? 'http://127.0.0.1:5000')
const adminUrl = new URL(process.env.MARKETERA_ADMIN_URL ?? 'http://127.0.0.1:5444')
const adminUiUrl = new URL(process.env.MARKETERA_ADMIN_UI_URL ?? 'http://127.0.0.1:5174')
const proxyUrl = new URL(process.env.MARKETERA_PROXY_URL ?? 'http://127.0.0.1:5173')

if (process.argv.includes('--dry-run')) {
  console.log(JSON.stringify({ gameUrl: gameUrl.href, adminUrl: adminUrl.href, adminUiUrl: adminUiUrl.href, proxyUrl: proxyUrl.href }, null, 2))
  process.exit(0)
}

const children = []
const common = {
  cwd: root,
  stdio: 'inherit',
  env: {
    ...process.env,
    InternalApi__BaseUrl: `http://127.0.0.1:${process.env.MARKETERA_INTERNAL_PORT ?? '5101'}`,
    InternalApi__Port: process.env.MARKETERA_INTERNAL_PORT ?? '5101',
    InternalApi__BindAddress: 'localhost',
    MARKETERA_ADMIN_API_URL: adminUrl.href,
  },
}
function start(name, command, args, cwd = root) {
  const child = spawn(command, args, { ...common, cwd })
  children.push(child)
  child.on('exit', code => {
    if (code && code !== 0) stop(code, `${name} exited`)
  })
}

function withoutAdminCookies(value) {
  if (!value) return value
  return value.split(';').map(part => part.trim())
    .filter(part => !/^__Secure-MarketEra\.Admin(?:\.Csrf)?=/i.test(part))
    .join('; ')
}

if (!process.env.MARKETERA_PROXY_ONLY) {
  start('game', 'dotnet', ['run', '--project', 'src/MarketEra.Api', '--no-launch-profile', '--urls', gameUrl.href])
  start('admin', 'dotnet', ['run', '--project', 'src/MarketEra.Admin.Api', '--no-launch-profile', '--urls', adminUrl.href,
    '--', '--prompt-admin-password'])
  const npmCommand = process.platform === 'win32' ? 'npm.cmd' : 'npm'
  start('admin-ui', npmCommand, ['run', 'dev', '--', '--host', adminUiUrl.hostname, '--port', adminUiUrl.port], path.join(root, 'client/adminui'))
}

const proxy = http.createServer((request, response) => {
  const pathname = new URL(request.url ?? '/', proxyUrl).pathname
  const isAdmin = pathname === '/admin' || pathname.startsWith('/admin/')
  const target = isAdmin ? adminUiUrl : gameUrl
  const upstreamPath = !isAdmin && pathname.startsWith('/api/')
    ? `${request.url.slice('/api'.length)}`
    : request.url
  const headers = { ...request.headers, host: target.host }
  if (!isAdmin) {
    headers.cookie = withoutAdminCookies(headers.cookie)
    if (!headers.cookie) delete headers.cookie
  } else {
    headers['x-forwarded-proto'] = 'https'
  }
  const upstream = http.request({
    hostname: target.hostname,
    port: target.port,
    path: upstreamPath,
    method: request.method,
    headers,
  }, incoming => {
    response.writeHead(incoming.statusCode ?? 502, incoming.headers)
    incoming.pipe(response)
  })
  upstream.on('error', () => {
    response.writeHead(502, { 'content-type': 'application/json' })
    response.end('{"error":"upstream_unavailable"}')
  })
  request.pipe(upstream)
})
proxy.on('upgrade', (request, socket, head) => {
  const pathname = new URL(request.url ?? '/', proxyUrl).pathname
  const isAdmin = pathname === '/admin' || pathname.startsWith('/admin/')
  const target = isAdmin ? adminUiUrl : gameUrl
  const upstreamPath = !isAdmin && pathname.startsWith('/api/')
    ? request.url.slice('/api'.length)
    : request.url
  const headers = { ...request.headers, host: target.host }
  if (!isAdmin) {
    headers.cookie = withoutAdminCookies(headers.cookie)
    if (!headers.cookie) delete headers.cookie
  }
  const upstream = net.connect(Number(target.port), target.hostname, () => {
    const lines = [`GET ${upstreamPath} HTTP/1.1`]
    for (const [name, value] of Object.entries(headers)) lines.push(`${name}: ${value}`)
    lines.push('', '')
    upstream.write(lines.join('\r\n'))
    if (head.length > 0) upstream.write(head)
    socket.pipe(upstream).pipe(socket)
  })
  upstream.on('error', () => socket.destroy())
  socket.on('error', () => upstream.destroy())
})
proxy.listen(Number(proxyUrl.port || 80), proxyUrl.hostname, () =>
  console.log(`Development proxy: ${proxyUrl.href} ( /admin -> admin, other paths -> game )`))

let stopping = false
function stop(code = 0, reason = 'stopping') {
  if (stopping) return
  stopping = true
  console.log(`[dev-admin] ${reason}`)
  proxy.close()
  for (const child of children) child.kill('SIGTERM')
  process.exitCode = code
}
process.on('SIGINT', () => stop(130))
process.on('SIGTERM', () => stop(143))
