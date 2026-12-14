import type { RecipeItem, WorldState } from '@/types'

export const STORAGE_KEY = 'marketera-webui-v01'

/** Demo queue capacity, mirroring the web prototype (`jobs.length < 5`). */
export const MAX_QUEUE_SLOTS = 5
export const MAX_BATCHES = 99

export const craftRecipes: RecipeItem[] = [
  {
    id: 'ration',
    name: '口粮',
    emoji: '🥣',
    category: 'food',
    label: '生活食品',
    description: '基础生活补给，可用于恢复体力与提升工作状态。',
    output: 1,
    outputUnit: '份',
    duration: 1,
    cost: 5,
    ingredients: [
      { key: 'grain', name: '粮食', emoji: '🌾', qty: 2 },
      { key: 'toolDurability', name: '农具耐久', emoji: '🔨', qty: 1, wear: true },
    ],
    resultKey: 'ration',
  },
  {
    id: 'tool',
    name: '农具',
    emoji: '🔨',
    category: 'tool',
    label: '生产工具',
    description: '用于采集与生产的基础工具，具有独立耐久。',
    output: 1,
    outputUnit: '件',
    duration: 2,
    cost: 10,
    ingredients: [
      { key: 'iron', name: '铁料', emoji: '⛏️', qty: 1 },
      { key: 'wood', name: '木料', emoji: '🪵', qty: 1 },
    ],
    resultKey: 'tool',
  },
  {
    id: 'clothes',
    name: '衣服',
    emoji: '👕',
    category: 'clothing',
    label: '生活用品',
    description: '满足日常穿着需求，也可以作为品质生活的选择。',
    output: 1,
    outputUnit: '件',
    duration: 2,
    cost: 10,
    ingredients: [{ key: 'cloth', name: '布匹', emoji: '🧵', qty: 2 }],
    resultKey: 'clothes',
  },
]

export const gatherRecipes: RecipeItem[] = [
  {
    id: 'grain-gather',
    name: '粮食',
    emoji: '🌾',
    category: 'raw',
    label: '资源采集',
    description: '基础农产品，可用于加工口粮。',
    output: 8,
    outputUnit: '件',
    duration: 1,
    cost: 0,
    ingredients: [],
    resultKey: 'grain',
  },
  {
    id: 'wood-gather',
    name: '木料',
    emoji: '🪵',
    category: 'raw',
    label: '资源采集',
    description: '基础建材，可用于工具制造与建设。',
    output: 6,
    outputUnit: '件',
    duration: 1,
    cost: 0,
    ingredients: [],
    resultKey: 'wood',
  },
  {
    id: 'cloth-gather',
    name: '布匹',
    emoji: '🧵',
    category: 'raw',
    label: '资源采集',
    description: '可用于制作衣服与其他生活用品。',
    output: 4,
    outputUnit: '件',
    duration: 1,
    cost: 0,
    ingredients: [],
    resultKey: 'cloth',
  },
]

export const lifeRecipes: RecipeItem[] = [
  {
    id: 'meal-life',
    name: '营养餐',
    emoji: '🍲',
    category: 'food',
    label: '生活消费',
    description: '使用口粮与食材，改善短期饮食状态。',
    output: 1,
    outputUnit: '份',
    duration: 1,
    cost: 2,
    ingredients: [{ key: 'ration', name: '口粮', emoji: '🥣', qty: 1 }],
    resultKey: 'ration',
    demoOnly: true,
  },
  {
    id: 'repair-life',
    name: '农具保养',
    emoji: '🧰',
    category: 'tool',
    label: '维修服务',
    description: '使用金币与材料恢复部分工具耐久。',
    output: 20,
    outputUnit: '耐久',
    duration: 1,
    cost: 3,
    ingredients: [{ key: 'toolDurability', name: '农具耐久', emoji: '🔨', qty: 0, wear: true }],
    resultKey: 'toolDurability',
    demoOnly: true,
  },
]

export const allRecipes: RecipeItem[] = [...craftRecipes, ...gatherRecipes, ...lifeRecipes]

export const inventoryLabels: Array<[string, string, string]> = [
  ['grain', '🌾', '粮食'],
  ['wood', '🪵', '木料'],
  ['iron', '⛏️', '铁料'],
  ['cloth', '🧵', '布匹'],
  ['ration', '🥣', '口粮'],
  ['tool', '🔨', '农具'],
  ['clothes', '👕', '衣服'],
]

/** Demo seed values from the web prototype README. */
export function initialWorld(now: number = Date.now()): WorldState {
  return {
    balance: 4519.49,
    inventory: { grain: 1540, wood: 156, cloth: 53, iron: 66, ration: 24, tool: 6, clothes: 8 },
    toolDurability: 520,
    jobs: [
      {
        id: 'legacy-iron',
        name: '铁料 · 采集批次',
        emoji: '⛏️',
        batches: 3,
        startedAt: now - 41 * 1000,
        durationSeconds: 64,
        outputKey: 'iron',
        outputPerBatch: 1,
        legacy: true,
      },
      {
        id: 'legacy-wood',
        name: '木料 · 采集批次',
        emoji: '🪵',
        batches: 2,
        startedAt: now - 14 * 1000,
        durationSeconds: 50,
        outputKey: 'wood',
        outputPerBatch: 6,
        legacy: true,
      },
    ],
  }
}
