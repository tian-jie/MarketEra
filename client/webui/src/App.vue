<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { MessagePlugin } from 'tdesign-vue-next'
import { useRoute } from 'vue-router'
import { authenticate, clock, closeMarketStream, marketPhase, refreshAccount, refreshMarket, restoreSession, signOut, world } from '@/store/world'

const route = useRoute()
const username = ref('')
const password = ref('')
const registering = ref(false)
const themeKey = 'marketera-webui-theme'
const themes = {
  warm: { label: '橘红经典', mode: 'light', next: 'tech' },
  tech: { label: '深蓝科技', mode: 'dark', next: 'neon' },
  neon: { label: '霓虹科技', mode: 'dark', next: 'warm' },
} as const
const savedTheme = localStorage.getItem(themeKey)
const theme = ref<keyof typeof themes>(savedTheme === 'tech' || savedTheme === 'neon' ? savedTheme : 'warm')
const activeTheme = computed(() => themes[theme.value])

const navItems = [
  { name: 'home', label: '世界首页' },
  { name: 'production', label: '生产经营' },
  { name: 'market', label: '交易市场' },
  { name: 'life', label: '我的生活' },
  { name: 'assets', label: '资产与仓库' },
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
    return route.name === 'production' && (route.query.mode === 'life') === (item.to.query?.mode === 'life')
  }
  return (route.meta.section ?? route.name) === item.to.name
}

const pageTitle = computed(() => String(route.meta.title ?? '世界首页'))
const jobCount = computed(() => world.living
  ? Number(Boolean(world.living.job)) + world.living.batches.filter((batch) => batch.status === 1).length
  : 0)

async function submitAccount(): Promise<void> {
  const success = await authenticate({ username: username.value.trim(), password: password.value }, registering.value)
  if (success) password.value = ''
}

function applyTheme(): void {
  document.documentElement.setAttribute('theme-mode', activeTheme.value.mode)
  document.documentElement.dataset.appTheme = theme.value
  localStorage.setItem(themeKey, theme.value)
}

function cycleTheme(): void {
  theme.value = activeTheme.value.next
  applyTheme()
  MessagePlugin.success(`已切换到${activeTheme.value.label}主题`)
}

function notify(message: string): void {
  MessagePlugin.info(message)
}

let timer: number | undefined
let poller: number | undefined

onMounted(() => {
  applyTheme()
  const run = () => {
    void refreshMarket()
    void refreshAccount()
  }
  void restoreSession()
  run()
  timer = window.setInterval(() => { world.now = Date.now() }, 1000)
  poller = window.setInterval(run, 5000)
})

onBeforeUnmount(() => {
  window.clearInterval(timer)
  window.clearInterval(poller)
  closeMarketStream()
})
</script>

<template>
  <div class="app-shell">
    <aside class="sidebar">
      <RouterLink class="brand" to="/" aria-label="MarketEra 首页">
        <span class="brand-mark">M</span>
        <span><strong>MarketEra</strong><small>LIVE YOUR ERA</small></span>
      </RouterLink>
      <div class="world-clock">{{ clock }}</div>
      <nav class="side-nav" aria-label="主导航">
        <RouterLink
          v-for="item in navItems"
          :key="item.name"
          class="nav-item"
          :class="{ active: (route.meta.section ?? route.name) === item.name }"
          :aria-current="(route.meta.section ?? route.name) === item.name ? (route.name === item.name ? 'page' : 'location') : undefined"
          :to="{ name: item.name }"
        >
          <span>{{ item.label }}</span>
          <t-tag v-if="item.name === 'production' && jobCount" theme="primary" variant="light" size="small">{{ jobCount }}</t-tag>
        </RouterLink>
      </nav>
    </aside>

    <div class="main-area">
      <header class="topbar">
        <RouterLink class="mobile-brand" to="/"><span class="brand-mark">M</span><strong>MarketEra</strong></RouterLink>
        <t-breadcrumb class="breadcrumb">
          <t-breadcrumb-item>我的世界</t-breadcrumb-item>
          <t-breadcrumb-item>{{ pageTitle }}</t-breadcrumb-item>
        </t-breadcrumb>
        <div class="top-actions">
          <t-tag variant="light">{{ marketPhase }}</t-tag>
          <t-button title="主题" variant="outline"
            :aria-label="`主题：${activeTheme.label}，切换到${themes[activeTheme.next].label}`" @click="cycleTheme">
            {{ activeTheme.label }}
          </t-button>
          <t-button variant="text" @click="notify('暂时没有新通知')">通知</t-button>
          <t-button variant="text" @click="notify('帮助中心原型暂未开放')">帮助</t-button>
        </div>
      </header>

      <section class="account-bar" aria-label="游戏账号">
        <t-alert v-if="world.marketError" theme="error" :message="`行情更新失败：${world.marketError}`" role="alert" />
        <t-alert v-if="world.accountError" theme="error" :message="`${world.username ? '账号数据更新失败：' : ''}${world.accountError}`" role="alert" />
        <p v-if="world.restoring" role="status">正在恢复登录…</p>
        <div v-else-if="world.username" class="account-controls">
          <span>已登录：{{ world.username }}</span>
          <t-button variant="outline" :disabled="world.busy" @click="signOut">退出登录</t-button>
        </div>
        <form v-else class="account-controls" @submit.prevent="submitAccount">
          <input v-model="username" class="field-input" aria-label="用户名" placeholder="用户名" autocomplete="username" required>
          <input v-model="password" class="field-input" aria-label="密码" placeholder="密码" type="password"
            :autocomplete="registering ? 'new-password' : 'current-password'" required>
          <t-button theme="primary" type="submit" :disabled="world.busy">{{ registering ? '注册并登录' : '登录' }}</t-button>
          <t-button variant="text" :disabled="world.busy" @click="registering = !registering">
            {{ registering ? '已有账号' : '创建账号' }}
          </t-button>
        </form>
      </section>

      <main class="page-content">
        <RouterView />
        <span v-if="theme === 'neon'" :key="route.fullPath" class="route-scan" aria-hidden="true"></span>
      </main>
    </div>

    <nav class="mobile-nav" aria-label="移动端导航">
      <RouterLink v-for="item in mobileNavItems" :key="item.short" :to="item.to" custom v-slot="{ href, navigate }">
        <a :href="href" :class="{ active: isMobileActive(item) }"
          :aria-current="isMobileActive(item) ? (route.name === item.to.name ? 'page' : 'location') : undefined" @click="navigate">
          <span aria-hidden="true">{{ item.icon }}</span>
          <small>{{ item.short }}</small>
        </a>
      </RouterLink>
    </nav>
  </div>
</template>
