<template>
  <router-view v-if="route.meta.public" />
  <t-layout v-else class="app-shell">
    <t-aside width="232px">
      <strong class="wordmark">MARKETERA / ADMIN</strong>
      <t-menu theme="light" :value="activeMenu" router-link>
        <t-menu-item value="catalog" to="/rules/catalog"><template #icon><dashboard-icon /></template>商品目录</t-menu-item>
        <t-menu-item value="recipes" to="/rules/recipes"><template #icon><edit1-icon /></template>生产配方</t-menu-item>
        <t-menu-item value="inputs" to="/rules/inputs"><template #icon><edit1-icon /></template>配方耗材</t-menu-item>
        <t-menu-item v-if="hasHousing" value="housing" to="/rules/housing"><template #icon><edit1-icon /></template>住房</t-menu-item>
        <t-menu-item value="city" to="/city"><template #icon><dashboard-icon /></template>城市概况</t-menu-item>
        <t-menu-item value="bots" to="/bots"><template #icon><dashboard-icon /></template>机器人现况</t-menu-item>
        <t-menu-item value="bot-history" to="/bots/history"><template #icon><dashboard-icon /></template>机器人历史</t-menu-item>
      </t-menu>
    </t-aside>
    <t-layout>
      <t-header class="app-header">
        <span>MarketEra 经济管理</span>
        <t-space align="center">
          <span class="operator">{{ session.username }}</span>
          <t-button theme="default" variant="outline" size="small" :loading="loggingOut" @click="logout">退出登录</t-button>
        </t-space>
      </t-header>
      <t-content class="app-content"><router-view /></t-content>
    </t-layout>
  </t-layout>
</template>
<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { DashboardIcon, Edit1Icon } from 'tdesign-icons-vue-next'
import { useRoute, useRouter } from 'vue-router'
import { api } from './api'
import { session } from './session'

const route = useRoute()
const router = useRouter()
const loggingOut = ref(false)
const hasHousing = ref(false)
const activeMenu = computed(() => {
  if (route.path.startsWith('/bots/history')) return 'bot-history'
  if (route.path.startsWith('/bots')) return 'bots'
  if (route.path.startsWith('/city')) return 'city'
  return String(route.params.section ?? 'catalog')
})
async function logout() {
  loggingOut.value = true
  try { await api.logout() } finally {
    session.username = ''
    session.checked = true
    loggingOut.value = false
    await router.replace('/login')
  }
}
onMounted(async () => {
  if (session.username) hasHousing.value = (await api.sections()).some(section => section.id === 'housing')
})
</script>
<style scoped>
.app-header {
  height: var(--td-comp-size-xxxl);
  min-height: var(--td-comp-size-xxxl);
  flex-shrink: 0;
}
</style>
