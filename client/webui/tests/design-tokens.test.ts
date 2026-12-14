import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'

const tokensCss = readFileSync(resolve(process.cwd(), 'src/styles/tokens.css'), 'utf8')
const appCss = readFileSync(resolve(process.cwd(), 'src/styles/app.css'), 'utf8')

function tokenPx(name: string): number {
  const match = tokensCss.match(new RegExp(`--${name}:\\s*(\\d+)px`))
  if (!match) throw new Error(`token --${name} not found`)
  return Number(match[1])
}

/**
 * 结论：原型字号偏小，webui 字号整体放大 1–2 号（docs/user-rq.md 界面需求 1）。
 * 下表为原型 styles.css 中的实际字号与 webui 令牌的对照。
 */
const scale: Array<[string, number]> = [
  ['fs-2xs', 8],
  ['fs-xs', 9],
  ['fs-sm', 10],
  ['fs-md', 11],
  ['fs-base', 12],
  ['fs-body', 14],
  ['fs-lg', 16],
  ['fs-xl', 19],
  ['fs-2xl', 22],
  ['fs-3xl', 25],
  ['fs-4xl', 27],
  ['fs-5xl', 29],
  ['fs-6xl', 34],
]

describe('type scale is the prototype size + 1–2 号', () => {
  for (const [name, prototypePx] of scale) {
    it(`--${name} is at least 1 step above the prototype ${prototypePx}px`, () => {
      const value = tokenPx(name)
      expect(value).toBeGreaterThanOrEqual(prototypePx + 1)
      expect(value).toBeLessThanOrEqual(prototypePx + 2)
    })
  }

  it('keeps body copy at 16px (prototype 14px)', () => {
    expect(tokenPx('fs-body')).toBe(16)
    expect(appCss).toContain('font-size: var(--fs-body)')
  })

  it('never renders decorative labels below 10px', () => {
    expect(tokenPx('fs-2xs')).toBeGreaterThanOrEqual(10)
    for (const match of appCss.matchAll(/font-size:\s*(\d+)px/g)) {
      expect(Number(match[1])).toBeGreaterThanOrEqual(10)
    }
  })
})
