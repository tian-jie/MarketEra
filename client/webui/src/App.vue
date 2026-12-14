<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { MessagePlugin } from 'tdesign-vue-next'
import { useRoute } from 'vue-router'
import { gameTime, tick, world } from '@/store/world'

const route = useRoute()
const clockText = ref('')
const theme = ref<'warm' | 'tech'>(
  localStorage.getItem('marketera-webui-theme') === 'tech' ? 'tech' : 'warm',
)

const navItems = [
  { name: 'home', icon: '⌂', label: '世界首页', short: '首页' },
  { name: 'production', icon: '⚒', label: '生产经营', short: '经营' },
  { name: 'market', icon: '↗', label: '交易市场', short: '市场' },
  { name: 'life', icon: '♡', label: '我的生活', short: '生活' },
  { name: 'assets', icon: '▦', label: '资产与仓库', short: '资产' },
]

/** 底部导航按 user-rq 界面需求 7：首页、经营、市场、生活；「生活」进入经营页的生活页签。 */
const mobileNavItems = [
  { short: '首页', icon: '⌂', to: { name: 'home' as const } },
  { short: '经营', icon: '⚒', to: { name: 'production' as const } },
  { short: '市场', icon: '↗', to: { name: 'market' as const } },
  { short: '生活', icon: '♡', to: { name: 'production' as const, query: { mode: 'life' } } },
]

function isMobileActive(item: (typeof mobileNavItems)[number]): boolean {
  if (item.to.name === 'production') {
    return route.name === 'production' && (route.query.mode ?? '') === (item.to.query?.mode ?? '')
  }
  return route.name === item.to.name
}

const pageTitle = computed(() => String(route.meta.title ?? '世界首页'))
const jobCount = computed(() => world.jobs.length)

function applyTheme(): void {
  document.documentElement.classList.toggle('theme-tech', theme.value === 'tech')
  localStorage.setItem('marketera-webui-theme', theme.value)
}

function toggleTheme(): void {
  theme.value = theme.value === 'warm' ? 'tech' : 'warm'
  applyTheme()
  MessagePlugin.success(theme.value === 'tech' ? '已切换到深蓝科技主题' : '已切换到橘红经典主题')
}

function notify(message: string): void {
  MessagePlugin.info(message)
}

let timer: number | undefined

onMounted(() => {
  applyTheme()
  const run = () => {
    clockText.value = gameTime().text
    tick()
  }
  run()
  timer = window.setInterval(run, 1000)
})

onBeforeUnmount(() => window.clearInterval(timer))
</script>

<template>
  <div class="app-shell">
    <aside class="sidebar">
      <RouterLink class="brand" to="/" aria-label="MarketEra 首页">
        <span class="brand-mark">M</span>
        <span><strong>MarketEra</strong><small>LIVE YOUR ERA</small></span>
      </RouterLink>
      <div class="world-clock">
        <span class="pulse-dot"></span>
        <span>{{ clockText }}</span>
      </div>
      <nav class="side-nav" aria-label="主导航">
        <RouterLink
          v-for="item in navItems"
          :key="item.name"
          class="nav-item"
          :class="{ active: route.name === item.name }"
          :to="{ name: item.name }"
        >
          <span class="nav-icon">{{ item.icon }}</span>
          <span>{{ item.label }}</span>
          <span v-if="item.name === 'production' && jobCount" class="nav-count">{{ jobCount }}</span>
        </RouterLink>
      </nav>
      <div class="sidebar-bottom">
        <div class="side-tip">
          <span class="tip-spark">✦</span>
          <div><b>今日灵感</b><p>慢慢经营，也是一种生活。</p></div>
        </div>
        <div class="profile-mini">
          <div class="avatar">A</div>
          <div class="profile-copy"><b>冒险者 A</b><small>Lv. 08 · 自由经营者</small></div>
          <button class="icon-button" title="个人设置" @click="notify('个人设置原型暂未开放')">···</button>
        </div>
      </div>
    </aside>

    <main class="main-area">
      <header class="topbar">
        <div class="mobile-brand"><span class="brand-mark">M</span><strong>MarketEra</strong></div>
        <div class="breadcrumb"><span>我的世界</span><i>/</i><b>{{ pageTitle }}</b></div>
        <div class="top-actions">
          <div class="market-status"><span class="status-dot"></span> 市场休市 <small>06:00 开市</small></div>
          <button class="top-icon" title="主题" @click="toggleTheme">◑</button>
          <button class="top-icon" title="通知" @click="notify('暂时没有新通知')">♧<i></i></button>
          <button class="top-icon" title="帮助" @click="notify('帮助中心原型暂未开放')">?</button>
        </div>
      </header>

      <RouterView />
    </main>

    <nav class="mobile-nav" aria-label="移动端导航">
      <RouterLink v-for="item in mobileNavItems" :key="item.short" :to="item.to" custom v-slot="{ navigate }">
        <button :class="{ active: isMobileActive(item) }" @click="navigate">
          <span>{{ item.icon }}</span>
          <small>{{ item.short }}</small>
        </button>
      </RouterLink>
    </nav>
  </div>
</template>
