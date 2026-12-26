<template>
  <t-card title="机器人现况" :loading="loading">
    <t-alert v-if="error" theme="error" :message="error" class="page-alert" />
    <p v-else-if="now" class="hint">{{ time(now.hour) }} · {{ active }} 台在岗 · {{ dormant }} 台休眠 · {{ busy }} 台忙碌</p>
    <t-empty v-if="!loading && !now?.bots.length" description="暂无机器人" />
    <t-table v-else :data="now?.bots || []" :columns="columns" row-key="index" hover />
  </t-card>
</template>
<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { api, type BotNow, type BotStatus } from '../api'
const now = ref<BotNow>(); const loading = ref(false); const error = ref('')
const activeBots = computed(() => now.value?.bots.filter(bot => !bot.dormant) ?? [])
const active = computed(() => activeBots.value.length)
const dormant = computed(() => (now.value?.bots.length ?? 0) - active.value)
const busy = computed(() => activeBots.value.filter(bot => bot.job).length)
const time = (hour: number) => `第 ${Math.floor(hour / 24) + 1} 天 ${String(hour % 24).padStart(2, '0')}:00`
const itemName = (id: string | null) => id ? now.value?.rules.catalog.find(item => item.id === id)?.name ?? id : '—'
const columns = [
  { colKey: 'index', title: '机器人编号' },
  { colKey: 'dormant', title: '状态', cell: (_h: unknown, { row }: { row: BotStatus }) => row.dormant ? '休眠' : '在岗' },
  { colKey: 'job', title: '当前工单及产量', cell: (_h: unknown, { row }: { row: BotStatus }) => row.dormant ? '—' : row.job ? `${itemName(row.job.item)} × ${row.job.quantity}` : '空闲' },
  { colKey: 'target', title: '生产目标', cell: (_h: unknown, { row }: { row: BotStatus }) => itemName(row.target) }, { colKey: 'funding', title: '筹款', cell: (_h: unknown, { row }: { row: BotStatus }) => row.funding ? '筹款中' : '—' },
  { colKey: 'startedHour', title: '开工时间', cell: (_h: unknown, { row }: { row: BotStatus }) => row.job ? time(row.job.startedHour) : '—' },
  { colKey: 'remaining', title: '剩余游戏时间', cell: (_h: unknown, { row }: { row: BotStatus }) => row.job && now.value ? `${Math.max(0, row.job.completesHour - now.value.hour)} 小时` : '—' },
]
onMounted(async () => { loading.value = true; try { now.value = await api.bots() } catch (cause) { error.value = cause instanceof Error ? cause.message : '加载失败' } finally { loading.value = false } })
</script>
