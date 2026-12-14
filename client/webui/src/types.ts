export interface Ingredient {
  key: string
  name: string
  emoji: string
  qty: number
  wear?: boolean
}

export interface RecipeItem {
  id: string
  name: string
  emoji: string
  category: 'food' | 'tool' | 'clothing' | 'raw'
  label: string
  description: string
  output: number
  outputUnit: string
  /** game hours per submitted job (demo: 1 game hour = 1 real minute) */
  duration: number
  cost: number
  ingredients: Ingredient[]
  resultKey: string
  demoOnly?: boolean
}

export interface Job {
  id: string
  name: string
  emoji: string
  batches: number
  startedAt: number
  durationSeconds: number
  outputKey: string
  outputPerBatch: number
  legacy?: boolean
}

export interface WorldState {
  balance: number
  inventory: Record<string, number>
  toolDurability: number
  jobs: Job[]
}

export type ProductionMode = 'gather' | 'craft' | 'life' | 'secondhand' | 'housing'
