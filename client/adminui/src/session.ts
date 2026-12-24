import { reactive } from 'vue'
import { AdminApiError, api } from './api'

export const session = reactive({ username: '', checked: false })
export async function loadSession() {
  try { session.username = (await api.session()).username }
  catch (error) { if (!(error instanceof AdminApiError) || error.status !== 401) throw error; session.username = '' }
  finally { session.checked = true }
  return session.username
}
