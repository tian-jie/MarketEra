export interface OptionDto { value: string; label: string }
export interface FieldDto { name: string; label: string; value: string; numeric: boolean; optional: boolean; options: OptionDto[]; locked: boolean }
export interface TableRowDto { key: string; cells: string[]; parent: string | null }
export interface TableGroupDto { key: string; label: string; hasRecipe: boolean; canAdd: boolean; rows: TableRowDto[] }
export interface TableDto { id: string; title: string; description: string; headers: string[]; rows: TableRowDto[]; addLabel: string | null; groups: TableGroupDto[] }
export interface EditorDto { table: string; key: string | null; parent: string | null; adding: boolean; fields: FieldDto[] }
export interface RuleCommand { table: string; key: string | null; parent: string | null; adding: boolean; deleting: boolean; fields: Record<string, string | null> }
export interface CityStock { item: string; quantity: number; dailyDemand: number; pendingDemand: number; reserveTarget: number }
export interface CityOverview { hour: number; population: number; warehouse: CityStock[]; botTarget: number; residentRatio: string; activeBots: number; dormantBots: number; cityId: string }
export interface CityDay {
  day: number; population: number; rations: number; clothes: number
  rationsReceived: number | null; rationsIssued: number | null; clothesReceived: number | null; clothesIssued: number | null
  fineRation?: number | null; fineRationReceived?: number | null; fineRationIssued?: number | null
  fineClothes?: number | null; fineClothesReceived?: number | null; fineClothesIssued?: number | null
  jewelry?: number | null; jewelryReceived?: number | null; jewelryIssued?: number | null
  decoration?: number | null; decorationReceived?: number | null; decorationIssued?: number | null
  fineFurnishing?: number | null; fineFurnishingReceived?: number | null; fineFurnishingIssued?: number | null
}
export interface RulesSummary { catalog: { id: string; name: string }[] }
export interface LivingJob { item: string; quantity: number; startedHour: number; completesHour: number }
export interface BotStatus { index: number; job: LivingJob | null; target: string | null; funding: boolean; dormant: boolean }
export interface BotNow { hour: number; rules: RulesSummary; bots: BotStatus[] }
export interface BotDay { day: number; hoursObserved: number; idleHours: number; workHours: Record<string, number> }
export interface History<T> { rules: RulesSummary; days: T[] }

export class AdminApiError extends Error {
  constructor(public status: number, message: string) { super(message) }
}

let csrfToken = ''

export async function refreshCsrf() {
  const data = await request<{ requestToken: string }>('/admin/api/v1/csrf', { anonymous: true })
  csrfToken = data.requestToken
  return csrfToken
}

export async function request<T>(path: string, options: RequestInit & { anonymous?: boolean; csrf?: boolean } = {}): Promise<T> {
  const { anonymous, csrf, ...init } = options
  const headers = new Headers(init.headers)
  if (init.body && !headers.has('Content-Type')) headers.set('Content-Type', 'application/json')
  if (csrf) headers.set('RequestVerificationToken', csrfToken || await refreshCsrf())
  const response = await fetch(path, { ...init, headers, credentials: 'same-origin', cache: 'no-store' })
  if (!response.ok) {
    let message = response.statusText
    try {
      const body = await response.json() as { error?: string }
      message = body.error ?? message
    } catch { /* status text is retained */ }
    throw new AdminApiError(response.status, message)
  }
  if (response.status === 204) return undefined as T
  return await response.json() as T
}

export const api = {
  session: () => request<{ username: string }>('/admin/api/v1/session'),
  login: async (username: string, password: string) => {
    await refreshCsrf()
    const result = await request<{ username: string }>('/admin/api/v1/login', {
      method: 'POST', anonymous: true, csrf: true, body: JSON.stringify({ username, password }),
    })
    await refreshCsrf()
    return result
  },
  logout: () => request<void>('/admin/api/v1/logout', { method: 'POST', csrf: true }),
  tables: () => request<TableDto[]>('/admin/api/v1/rules/tables'),
  sections: () => request<TableDto[]>('/admin/api/v1/rules/tables'),
  table: (table: string) => request<TableDto>(`/admin/api/v1/rules/table/${encodeURIComponent(table)}`),
  editor: (table: string, key?: string, parent?: string) => {
    const query = new URLSearchParams()
    if (key) query.set('key', key)
    if (parent) query.set('parent', parent)
    return request<EditorDto>(`/admin/api/v1/rules/editor/${encodeURIComponent(table)}${query.size ? `?${query}` : ''}`)
  },
  command: (command: RuleCommand) => request<unknown>('/admin/api/v1/rules/command', {
    method: 'POST', csrf: true, body: JSON.stringify(command),
  }),
  city: () => request<CityOverview | null>('/admin/api/v1/city'),
  savePopulation: (botCount: string, residentRatio: string) => request<CityOverview>('/admin/api/v1/population', {
    method: 'POST', csrf: true, body: JSON.stringify({ botCount, residentRatio }),
  }),
  saveCityStock: (cityId: string, items: { item: string; quantity: number }[]) =>
    request<CityOverview>('/admin/api/v1/city/stock', {
      method: 'POST', csrf: true, body: JSON.stringify({ cityId, items }),
    }),
  cityHistory: (page = 1) => request<History<CityDay>>(`/admin/api/v1/city/history?page=${page}`),
  bots: () => request<BotNow>('/admin/api/v1/bots'),
  botHistory: (page = 1) => request<History<BotDay>>(`/admin/api/v1/bots/history?page=${page}`),
}
