import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'

const tokensCss = readFileSync(resolve('src/styles/tokens.css'), 'utf8')
const appCss = readFileSync(resolve('src/styles/app.css'), 'utf8')

describe('shared web typography', () => {
  let style: HTMLStyleElement
  let fixture: HTMLElement

  beforeEach(() => {
    style = document.createElement('style')
    style.textContent = `${tokensCss}\n${appCss}`
    document.head.append(style)
    fixture = document.createElement('div')
    fixture.innerHTML = `
      <div class="app-shell"><section class="page">
        <div class="welcome-row"><h1>欢迎</h1></div>
        <div class="panel-heading"><h2>市场行情</h2></div>
        <div class="section-heading"><h2>制造配方</h2></div>
        <article class="recipe-card"><h3>基础口粮</h3><button class="t-button recipe-start">安排生产</button></article>
      </section>
      <section class="page market-page">
        <h1>交易市场</h1><h2>五档盘口</h2>
        <table class="trade-table"><tbody><tr><td>12</td></tr></tbody></table>
        <div class="trade-axis">2.46 G</div>
      </section>
      <section class="page"><div class="page-title-row"><h1>城市生活</h1></div></section></div>
      <div class="recipe-dialog" style="font-size: 14px">
        <div class="modal-top"><h2>基础口粮</h2></div>
        <div class="recipe-modal"><div class="stepper"><input class="field-input"></div><button class="t-button modal-start">加入生产队列</button></div>
      </div>
    `
    document.body.append(fixture)
  })

  afterEach(() => {
    document.documentElement.style.removeProperty('font-size')
    style.remove()
    fixture.remove()
  })

  function size(selector: string): number {
    const element = fixture.querySelector(selector)
    if (!element) throw new Error(`Missing typography sample: ${selector}`)
    return parseFloat(getComputedStyle(element).fontSize)
  }

  it('uses the same page and section heading levels across screens and dialogs', () => {
    expect(['.welcome-row h1', '.market-page h1', '.page-title-row h1'].map(size)).toEqual([32, 32, 32])
    expect(['.panel-heading h2', '.section-heading h2', '.market-page h2', '.modal-top h2'].map(size))
      .toEqual([20, 20, 20, 20])
  })

  it('keeps actionable text and market data legible without promoting compact labels', () => {
    expect(['.recipe-card h3', '.stepper input'].map(size)).toEqual([16, 16])
    expect(['.recipe-start', '.modal-start', '.trade-table td', '.trade-axis'].map(size)).toEqual([14, 14, 14, 12])
  })

  it('scales headings, controls and chart labels with the reader’s root font size', () => {
    document.documentElement.style.fontSize = '20px'
    expect(['.market-page h1', '.modal-start', '.trade-axis'].map(size)).toEqual([40, 17.5, 15])
  })
})

describe('neon motion', () => {
  it('keeps the overlay hidden by default and enables non-blocking motion only with motion allowed', () => {
    const style = document.createElement('style')
    style.textContent = appCss
    document.head.append(style)

    try {
      const rules = Array.from(style.sheet!.cssRules)
      const styleRules = (items: CSSRule[]) => items.filter((rule): rule is CSSStyleRule => rule.type === CSSRule.STYLE_RULE)
      const scanRule = (rule: CSSStyleRule) => rule.selectorText.endsWith('.route-scan')
      const base = styleRules(rules)
      expect(base.find(scanRule)?.style.getPropertyValue('display')).toBe('none')
      expect(base.some((rule) => rule.style.getPropertyValue('scale'))).toBe(false)
      const motion = rules.find((rule): rule is CSSMediaRule =>
        rule.type === CSSRule.MEDIA_RULE && (rule as CSSMediaRule).conditionText === '(prefers-reduced-motion: no-preference)')
      const motionRules = styleRules(Array.from(motion?.cssRules ?? []))
      expect(motionRules.find(scanRule)?.style.getPropertyValue('pointer-events')).toBe('none')
      expect(motionRules.some((rule) => rule.style.getPropertyValue('animation').includes('neon-route-sweep'))).toBe(true)
      expect(motionRules.some((rule) => rule.style.getPropertyValue('scale') === '0.96')).toBe(true)
    } finally {
      style.remove()
    }
  })
})
