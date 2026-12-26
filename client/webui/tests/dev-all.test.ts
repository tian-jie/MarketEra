import { execFileSync } from 'node:child_process'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it } from 'vitest'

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
    expect(plan.commands.map((item: { name: string }) => item.name)).toEqual(['api', 'web'])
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
    expect(plan.commands[1]).toMatchObject({
      args: ['run', 'dev', '--', '--host', '127.0.0.1', '--port', '5173'],
      cwd: path.join(repositoryRoot, 'client', 'webui'),
    })
  })

  it('stop script dry-run reports default dev ports', () => {
    const output = execFileSync(process.execPath, ['scripts/dev-all-stop.mjs', '--dry-run'], {
      cwd: repositoryRoot,
      encoding: 'utf8',
    })
    const report = JSON.parse(output)
    expect(report.apiPort).toBe('5000')
    expect(report.webPort).toBe('5173')
    expect(report.apiUrl).toBe('http://127.0.0.1:5000')
    expect(report.webUrl).toBe('http://127.0.0.1:5173')
    expect(Array.isArray(report.listenerPids)).toBe(true)
  })
})
