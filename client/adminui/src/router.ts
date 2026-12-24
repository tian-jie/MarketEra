import { createRouter, createWebHistory } from 'vue-router'
import LoginPage from './pages/LoginPage.vue'
import RuleListPage from './pages/RuleListPage.vue'
import RuleEditorPage from './pages/RuleEditorPage.vue'
import CityPage from './pages/CityPage.vue'
import HistoryPage from './pages/HistoryPage.vue'
import BotsPage from './pages/BotsPage.vue'
import BotHistoryPage from './pages/BotHistoryPage.vue'
import NotFoundPage from './pages/NotFoundPage.vue'
import { session, loadSession } from './session'

export const router = createRouter({
  history: createWebHistory('/admin/'),
  routes: [
    { path: '/', redirect: '/rules/catalog' },
    { path: '/login', component: LoginPage, meta: { public: true } },
    { path: '/rules/:section', component: RuleListPage },
    { path: '/rules/:section/new', component: RuleEditorPage, props: { adding: true } },
    { path: '/rules/:section/edit', component: RuleEditorPage },
    { path: '/city', component: CityPage },
    { path: '/city/history', component: HistoryPage },
    { path: '/bots', component: BotsPage },
    { path: '/bots/history', component: BotHistoryPage },
    { path: '/:pathMatch(.*)*', component: NotFoundPage },
  ],
})

router.beforeEach(async to => {
  if (!session.checked) await loadSession()
  if (!to.meta.public && !session.username) return { path: '/login', query: { next: to.fullPath } }
})
