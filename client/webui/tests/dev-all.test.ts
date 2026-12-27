import { execFileSync } from 'node:child_process'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it } from 'vitest'
import { commandsAvoidingBusyApiPort, resolveAdminPassword, resolveAdminUsername } from '../../../scripts/dev-all-lib.mjs'

const testDirectory = path.dirname(fileURLToPath(import.meta.url))
const repositoryRoot = path.resolve(testDirectory, '../../..')

describe('combined development launcher', () => {
  it('resolves one command for each application', () => {
    const output = execFileSync(process.execPath, ['scripts/dev-all.mjs', '--dry-run'], {
      cwd: repositoryRoot,
      encoding: 'utf8',
    })
    const plan = JSON.parse(output)

    expect(plan.apiUrl).toBe('http://127.0.0.1:5000')
    expect(plan.webUrl).toBe('http://127.0.0.1:5173')
    expect(plan.adminUrl).toBe('http://127.0.0.1:5444')
    expect(plan.adminUiUrl).toBe('http://127.0.0.1:5174')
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
        'http://127.0.0.1:5000',
      ],
      cwd: repositoryRoot,
    })
    expect(plan.commands[1].args).toContain('http://127.0.0.1:5444')
    expect(plan.commands[1].env.Admin__Password).toBeUndefined()
    expect(plan.commands[2]).toMatchObject({
      args: ['run', 'dev', '--', '--host', '127.0.0.1', '--port', '5173'],
      cwd: path.join(repositoryRoot, 'client', 'webui'),
    })
    expect(plan.commands[3]).toMatchObject({
      args: ['run', 'dev', '--', '--host', '127.0.0.1', '--port', '5174'],
      cwd: path.join(repositoryRoot, 'client', 'adminui'),
      env: { MARKETERA_ADMIN_API_URL: 'http://127.0.0.1:5444' },
    })
  })

  it('reads the admin password from the env file without printing it', () => {
    expect(resolveAdminUsername({}, {})).toBe('local-operator')
    expect(resolveAdminUsername({ Admin__Username: 'from-env' }, { Admin__Username: 'from-file' })).toBe('from-env')
    expect(resolveAdminPassword({}, { Admin_Password: 'from-single-underscore' })).toBe('from-single-underscore')
    expect(resolveAdminPassword({}, { Admin__Password: 'from-dotenv', Admin_Password: 'ignored' })).toBe('from-dotenv')
    expect(resolveAdminPassword({ Admin__Password: 'from-env' }, { Admin__Password: 'from-dotenv' })).toBe('from-env')
  })

  it('moves the API off a busy default port and keeps an explicit URL', () => {
    const moved = commandsAvoidingBusyApiPort({}, (port: number) => port === 5000)
    expect(moved.apiUrl).toBe('http://127.0.0.1:5050')
    expect(moved.apiPortNote).toContain('5000')
    expect(moved.commands[0].args).toContain('http://127.0.0.1:5050')

    const explicit = commandsAvoidingBusyApiPort(
      { MARKETERA_API_URL: 'http://127.0.0.1:5000' },
      () => true,
    )
    expect(explicit.apiUrl).toBe('http://127.0.0.1:5000')
    expect(explicit.apiPortNote).toBeUndefined()
  })

  it('stop script dry-run reports default dev ports', () => {
    const output = execFileSync(process.execPath, ['scripts/dev-all-stop.mjs', '--dry-run'], {
      cwd: repositoryRoot,
      encoding: 'utf8',
    })
    const report = JSON.parse(output)
    expect(report.apiPort).toBe('5000')
    expect(report.webPort).toBe('5173')
    expect(report.adminPort).toBe('5444')
    expect(report.adminUiPort).toBe('5174')
    expect(report.apiUrl).toBe('http://127.0.0.1:5000')
    expect(report.webUrl).toBe('http://127.0.0.1:5173')
    expect(report.adminUrl).toBe('http://127.0.0.1:5444')
    expect(report.adminUiUrl).toBe('http://127.0.0.1:5174')
    expect(Array.isArray(report.listenerPids)).toBe(true)
  })
})
