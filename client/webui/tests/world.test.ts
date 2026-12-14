import { beforeEach, describe, expect, it } from 'vitest'
import {
  canAfford,
  cancelJob,
  gameTime,
  inventoryCount,
  jobProgress,
  jobRemainingSeconds,
  loadWorld,
  money,
  resetWorld,
  saveWorld,
  startProduction,
  tick,
  world,
} from '@/store/world'
import { MAX_QUEUE_SLOTS, STORAGE_KEY, craftRecipes, initialWorld } from '@/data/seed'

const ration = craftRecipes.find((r) => r.id === 'ration')!
const tool = craftRecipes.find((r) => r.id === 'tool')!

const T0 = 1_700_000_000_000

beforeEach(() => {
  localStorage.clear()
  resetWorld(T0)
})

describe('demo seed (prototype data)', () => {
  it('matches the web prototype initial state', () => {
    const seed = initialWorld(T0)
    expect(seed.balance).toBe(4519.49)
    expect(seed.inventory).toEqual({ grain: 1540, wood: 156, cloth: 53, iron: 66, ration: 24, tool: 6, clothes: 8 })
    expect(seed.toolDurability).toBe(520)
    expect(seed.jobs).toHaveLength(2)
    expect(seed.jobs[0]).toMatchObject({ id: 'legacy-iron', batches: 3, outputKey: 'iron', outputPerBatch: 1 })
    expect(seed.jobs[1]).toMatchObject({ id: 'legacy-wood', batches: 2, outputKey: 'wood', outputPerBatch: 6 })
  })

  it('formats gold with two decimals', () => {
    expect(money(4519.49)).toBe('4,519.49')
    expect(money(5)).toBe('5.00')
  })
})

describe('world clock', () => {
  it('starts at day 49 04:00 and advances one game minute per real second', () => {
    expect(gameTime(T0)).toEqual({ day: 49, text: '第 49 天 · 04:00', clock: '04:00' })
    expect(gameTime(T0 + 1_000).clock).toBe('04:01')
    expect(gameTime(T0 + 60_000).clock).toBe('05:00')
    expect(gameTime(T0 + 61_000).text).toBe('第 49 天 · 05:01')
  })
})

describe('production start', () => {
  it('deducts gold and materials and queues the job', () => {
    const result = startProduction(ration, 2, T0)
    expect(result.ok).toBe(true)
    expect(world.balance).toBeCloseTo(4519.49 - 5 * 2, 2)
    expect(world.inventory.grain).toBe(1540 - 4)
    expect(world.toolDurability).toBe(520 - 2)
    expect(world.jobs).toHaveLength(3)
    expect(world.jobs[2]).toMatchObject({ batches: 2, outputKey: 'ration', outputPerBatch: 1, durationSeconds: 60 })
  })

  it('rejects batches beyond 1..99 and unknown recipes', () => {
    expect(startProduction(ration, 0, T0)).toEqual({ ok: false, reason: 'bad_batches' })
    expect(startProduction(ration, 100, T0)).toEqual({ ok: false, reason: 'bad_batches' })
    expect(startProduction('no-such-recipe', 1, T0)).toEqual({ ok: false, reason: 'unknown_recipe' })
  })

  it('rejects when gold or materials are short', () => {
    world.balance = 1
    expect(startProduction(ration, 1, T0)).toEqual({ ok: false, reason: 'unaffordable' })
    resetWorld(T0)
    world.inventory.grain = 1
    expect(startProduction(ration, 1, T0)).toEqual({ ok: false, reason: 'unaffordable' })
  })

  it('rejects when the demo queue is full', () => {
    while (world.jobs.length < MAX_QUEUE_SLOTS) {
      expect(startProduction(tool, 1, T0).ok).toBe(true)
    }
    expect(startProduction(tool, 1, T0)).toEqual({ ok: false, reason: 'queue_full' })
  })

  it('allows cancelling queued jobs', () => {
    const result = startProduction(tool, 1, T0)
    expect(result.ok).toBe(true)
    const id = result.ok ? result.job.id : ''
    expect(cancelJob(id)).toBe(true)
    expect(world.jobs.find((j) => j.id === id)).toBeUndefined()
    expect(cancelJob(id)).toBe(false)
  })
})

describe('production completion', () => {
  function clearQueue(): void {
    while (world.jobs.length) cancelJob(world.jobs[0].id)
  }

  it('banks output after the job duration and drops the job', () => {
    clearQueue()
    startProduction(ration, 3, T0)
    expect(tick(T0 + 59_000)).toHaveLength(0)
    const done = tick(T0 + 60_000)
    expect(done).toHaveLength(1)
    expect(done[0].name).toBe('口粮')
    expect(world.inventory.ration).toBe(24 + 3)
    expect(world.jobs.some((j) => j.name === '口粮')).toBe(false)
  })

  it('banks tool durability for repair-style outputs', () => {
    clearQueue()
    const before = world.toolDurability
    world.jobs.push({
      id: 'repair',
      name: '农具保养',
      emoji: '🧰',
      batches: 2,
      startedAt: T0,
      durationSeconds: 60,
      outputKey: 'toolDurability',
      outputPerBatch: 20,
    })
    tick(T0 + 60_000)
    expect(world.toolDurability).toBe(before + 40)
  })

  it('reports progress and remaining time', () => {
    clearQueue()
    startProduction(ration, 1, T0)
    const job = world.jobs[0]
    expect(jobProgress(job, T0 + 30_000)).toBe(50)
    expect(jobProgress(job, T0 + 100_000)).toBe(100)
    expect(jobRemainingSeconds(job, T0 + 15_000)).toBe(45)
  })
})

describe('persistence', () => {
  it('round-trips through localStorage', () => {
    startProduction(tool, 1, T0)
    const reloaded = loadWorld()
    expect(reloaded.balance).toBeCloseTo(4519.49 - 10, 2)
    expect(reloaded.jobs).toHaveLength(3)
    expect(JSON.parse(localStorage.getItem(STORAGE_KEY)!).balance).toBeCloseTo(4519.49 - 10, 2)
  })

  it('falls back to the seed when storage is empty or invalid', () => {
    localStorage.setItem(STORAGE_KEY, 'not json')
    expect(loadWorld().balance).toBe(4519.49)
    localStorage.clear()
    expect(loadWorld().inventory.grain).toBe(1540)
  })

  it('saveWorld persists the current state', () => {
    world.balance = 12.5
    saveWorld()
    expect(loadWorld().balance).toBe(12.5)
  })
})

describe('canAfford', () => {
  it('treats demo-only recipes as always affordable', () => {
    world.balance = 0
    expect(canAfford({ ...ration, demoOnly: true }, 10)).toBe(true)
    expect(canAfford(ration, 10)).toBe(false)
  })

  it('reads inventory including tool durability', () => {
    expect(inventoryCount('toolDurability')).toBe(520)
    expect(inventoryCount('grain')).toBe(1540)
    expect(inventoryCount('nothing')).toBe(0)
  })
})
