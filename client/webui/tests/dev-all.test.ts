import { execFileSync } from 'node:child_process'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it } from 'vitest'
import {
  assertDevPortsFree,
  commands,
  devAllListenerPorts,
  mergeDevConfiguration,
  resolveAdminPassword,
  resolveAdminUsername,
} from '../../../scripts/dev-all-lib.mjs'

const testDirectory = path.dirname(fileURLToPath(import.meta.url))
const repositoryRoot = path.resolve(testDirectory, '../../..')

const exampleUrls = mergeDevConfiguration({})

describe('combined development launcher', () => {
  it('resolves one command for each application from .env.example', () => {
    const output = execFileSync(process.execPath, ['scripts/dev-all.mjs', '--dry-run'], {
      cwd: repositoryRoot,
      encoding: 'utf8',
    })
    const plan = JSON.parse(output)

    expect(plan.apiUrl).toBe(exampleUrls.MARKETERA_API_URL)
    expect(plan.webUrl).toBe(exampleUrls.MARKETERA_WEB_URL)
    expect(plan.adminUrl).toBe(exampleUrls.MARKETERA_ADMIN_URL)
    expect(plan.adminUiUrl).toBe(exampleUrls.MARKETERA_ADMIN_UI_URL)
    expect(plan.internalPort).toBe(exampleUrls.MARKETERA_INTERNAL_PORT)
    expect(plan.promptsForPassword).toBe(false)
    expect(plan).not.toHaveProperty('adminPassword')
    expect(plan.commands.map((item: { name: string }) => item.name)).toEqual(['api', 'admin', 'web', 'admin-ui'])
    expect(plan.commands[0]).toMatchObject({
      command: 'dotnet',
      args: [
        'run',
        '--project',
        'src/MarketEra.Api',
        '--no-launch-profile',
        '--urls',
        exampleUrls.MARKETERA_API_URL,
      ],
      cwd: repositoryRoot,
    })
    expect(plan.commands[1].args).toContain(exampleUrls.MARKETERA_ADMIN_URL)
    expect(plan.commands[1].env.Admin__Password).toBeUndefined()
    expect(plan.commands[2]).toMatchObject({
      args: ['run', 'dev', '--', '--host', '127.0.0.1', '--port', '5173'],
      cwd: path.join(repositoryRoot, 'client', 'webui'),
    })
    expect(plan.commands[3]).toMatchObject({
      args: ['run', 'dev', '--', '--host', '127.0.0.1', '--port', '5174'],
      cwd: path.join(repositoryRoot, 'client', 'adminui'),
      env: { MARKETERA_ADMIN_API_URL: exampleUrls.MARKETERA_ADMIN_URL },
    })
  })

  it('reads the admin password from the env file without printing it', () => {
    expect(resolveAdminUsername({}, {})).toBe('local-operator')
    expect(resolveAdminUsername({ Admin__Username: 'from-env' }, { Admin__Username: 'from-file' })).toBe('from-env')
    expect(resolveAdminPassword({}, { Admin_Password: 'from-single-underscore' })).toBe('from-single-underscore')
    expect(resolveAdminPassword({}, { Admin__Password: 'from-dotenv', Admin_Password: 'ignored' })).toBe('from-dotenv')
    expect(resolveAdminPassword({ Admin__Password: 'from-env' }, { Admin__Password: 'from-dotenv' })).toBe('from-env')
  })

  it('lists dev ports from .env for stop', () => {
    const ports = devAllListenerPorts({})
    expect(ports).toEqual(['5050', '5173', '5444', '5174', '5101'])
  })

  it('rejects busy dev ports before start', () => {
    const merged = mergeDevConfiguration({})
    const alwaysBusy = () => [42]
    expect(() => assertDevPortsFree(merged, alwaysBusy)).toThrow(/already in use/)
  })

  it('stop script dry-run reports configured dev ports', () => {
    const output = execFileSync(process.execPath, ['scripts/dev-all-stop.mjs', '--dry-run'], {
      cwd: repositoryRoot,
      encoding: 'utf8',
    })
    const report = JSON.parse(output)
    expect(report.ports).toEqual(['5050', '5173', '5444', '5174', '5101'])
    expect(report.apiUrl).toBe(exampleUrls.MARKETERA_API_URL)
    expect(report.webUrl).toBe(exampleUrls.MARKETERA_WEB_URL)
    expect(report.adminUrl).toBe(exampleUrls.MARKETERA_ADMIN_URL)
    expect(report.adminUiUrl).toBe(exampleUrls.MARKETERA_ADMIN_UI_URL)
    expect(Array.isArray(report.listenerPids)).toBe(true)
  })
})