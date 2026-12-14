import { createRouter, createWebHashHistory } from 'vue-router'
import HomePage from '@/pages/HomePage.vue'
import ProductionPage from '@/pages/ProductionPage.vue'
import MarketPage from '@/pages/MarketPage.vue'
import LifePage from '@/pages/LifePage.vue'
import AssetsPage from '@/pages/AssetsPage.vue'

export const pageNames: Record<string, string> = {
  home: '世界首页',
  production: '生产经营',
  market: '交易市场',
  life: '我的生活',
  assets: '资产与仓库',
}

export const router = createRouter({
  history: createWebHashHistory(),
  routes: [
    { path: '/', name: 'home', component: HomePage, meta: { title: '世界首页' } },
    { path: '/production', name: 'production', component: ProductionPage, meta: { title: '生产经营' } },
    { path: '/market', name: 'market', component: MarketPage, meta: { title: '交易市场' } },
    { path: '/life', name: 'life', component: LifePage, meta: { title: '我的生活' } },
    { path: '/assets', name: 'assets', component: AssetsPage, meta: { title: '资产与仓库' } },
    { path: '/:pathMatch(.*)*', redirect: '/' },
  ],
})
