import { reactive } from 'vue'
import type { Job, RecipeItem, WorldState } from '@/types'
import { MAX_BATCHES, MAX_QUEUE_SLOTS, STORAGE_KEY, allRecipes, initialWorld } from '@/data/seed'

export function money(n: number): string {
  return Number(n).toLocaleString('zh-CN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
}

export function loadWorld(): WorldState {
  try {
    const saved = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? 'null')
    if (saved && saved.inventory && Array.isArray(saved.jobs)) return saved as WorldState
  } catch {
    /* fall through to seed */
  }
  return initialWorld()
}

const state = reactive<WorldState>(loadWorld())

let worldStartMs = Date.now()

/** Mutable reactive world state (demo layer, persisted to localStorage). */
export const world = state

export function saveWorld(): void {
  localStorage.setItem(STORAGE_KEY, JSON.stringify(state))
}

export function resetWorld(now: number = Date.now()): void {
  const seed = initialWorld(now)
  state.balance = seed.balance
  state.inventory = seed.inventory
  state.toolDurability = seed.toolDurability
  state.jobs = seed.jobs
  worldStartMs = now
  saveWorld()
}

export function inventoryCount(key: string): number {
  return key === 'toolDurability' ? state.toolDurability : state.inventory[key] ?? 0
}

export function canAfford(item: RecipeItem, batches = 1): boolean {
  if (item.demoOnly) return true
  if (state.balance < item.cost * batches) return false
  return item.ingredients.every((i) => inventoryCount(i.key) >= i.qty * batches)
}

export function findRecipe(id: string): RecipeItem | undefined {
  return allRecipes.find((r) => r.id === id)
}

export type StartResult = { ok: true; job: Job } | { ok: false; reason: 'queue_full' | 'unaffordable' | 'bad_batches' | 'unknown_recipe' | 'demo_only' }

export function startProduction(recipe: RecipeItem | string, batches: number, now: number = Date.now()): StartResult {
  const item = typeof recipe === 'string' ? findRecipe(recipe) : recipe
  if (!item) return { ok: false, reason: 'unknown_recipe' }
  if (!Number.isInteger(batches) || batches < 1 || batches > MAX_BATCHES) return { ok: false, reason: 'bad_batches' }
  if (item.demoOnly) return { ok: false, reason: 'demo_only' }
  if (state.jobs.length >= MAX_QUEUE_SLOTS) return { ok: false, reason: 'queue_full' }
  if (!canAfford(item, batches)) return { ok: false, reason: 'unaffordable' }

  state.balance -= item.cost * batches
  for (const ing of item.ingredients) {
    if (ing.key === 'toolDurability') state.toolDurability -= ing.qty * batches
    else state.inventory[ing.key] = (state.inventory[ing.key] ?? 0) - ing.qty * batches
  }

  const job: Job = {
    id: `job-${now}-${item.id}`,
    name: item.name,
    emoji: item.emoji,
    batches,
    startedAt: now,
    durationSeconds: item.duration * 60,
    outputKey: item.resultKey,
    outputPerBatch: item.output,
  }
  state.jobs.push(job)
  saveWorld()
  return { ok: true, job }
}

export function cancelJob(id: string): boolean {
  const index = state.jobs.findIndex((j) => j.id === id)
  if (index < 0) return false
  state.jobs.splice(index, 1)
  saveWorld()
  return true
}

function finishJob(job: Job): void {
  if (job.outputKey === 'toolDurability') state.toolDurability += job.outputPerBatch * job.batches
  else state.inventory[job.outputKey] = (state.inventory[job.outputKey] ?? 0) + job.outputPerBatch * job.batches
}

/** Remove finished jobs and bank their output. Returns the completed jobs. */
export function tick(now: number = Date.now()): Job[] {
  const completed: Job[] = []
  state.jobs = state.jobs.filter((job) => {
    if (now - job.startedAt >= job.durationSeconds * 1000) {
      finishJob(job)
      completed.push(job)
      return false
    }
    return true
  })
  if (completed.length) saveWorld()
  return completed
}

export function jobProgress(job: Job, now: number = Date.now()): number {
  return Math.min(100, Math.floor(((now - job.startedAt) / (job.durationSeconds * 1000)) * 100))
}

export function jobRemainingSeconds(job: Job, now: number = Date.now()): number {
  return Math.max(0, Math.ceil(job.durationSeconds - (now - job.startedAt) / 1000))
}

/** 1 real second = 1 game minute; the demo day starts at 04:00 on day 49. */
export function gameTime(now: number = Date.now()): { day: number; text: string; clock: string } {
  const gameMinutes = Math.max(0, Math.floor((now - worldStartMs) / 1000))
  const baseMinutes = 4 * 60 + gameMinutes
  const h = Math.floor(baseMinutes / 60) % 24
  const m = baseMinutes % 60
  const clock = `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}`
  return { day: 49, text: `第 49 天 · ${clock}`, clock }
}

export function setWorldStart(now: number): void {
  worldStartMs = now
}
