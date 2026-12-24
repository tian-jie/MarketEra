<template>
  <t-card title="机器人现况" :loading="loading">
    <t-alert v-if="error" theme="error" :message="error" class="page-alert" />
    <p v-else-if="now" class="hint">{{ time(now.hour) }} · {{ now.bots.length }} 台 · {{ busy }} 台忙碌 · {{ now.bots.length - busy }} 台空闲</p>
    <t-empty v-if="!loading && !now?.bots.length" description="暂无机器人" />
    <t-table v-else :data="now?.bots || []" :columns="columns" row-key="index" hover />
  </t-card>
</template>
<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { api, type BotNow, type BotStatus } from '../api'
const now = ref<BotNow>(); const loading = ref(false); const error = ref(''); const busy = computed(() => now.value?.bots.filter(bot => bot.job).length ?? 0)
const time = (hour: number) => `第 ${Math.floor(hour / 24) + 1} 天 ${String(hour % 24).padStart(2, '0')}:00`
const itemName = (id: string | null) => id ? now.value?.rules.catalog.find(item => item.id === id)?.name ?? id : '—'
const columns = [
  { colKey: 'index', title: '机器人编号' }, { colKey: 'job', title: '当前工单及产量', cell: (_h: unknown, { row }: { row: BotStatus }) => row.job ? `${itemName(row.job.item)} × ${row.job.quantity}` : '空闲' },
  { colKey: 'target', title: '生产目标', cell: (_h: unknown, { row }: { row: BotStatus }) => itemName(row.target) }, { colKey: 'funding', title: '筹款', cell: (_h: unknown, { row }: { row: BotStatus }) => row.funding ? '筹款中' : '—' },
  { colKey: 'startedHour', title: '开工时间', cell: (_h: unknown, { row }: { row: BotStatus }) => row.job ? time(row.job.startedHour) : '—' },
  { colKey: 'remaining', title: '剩余游戏时间', cell: (_h: unknown, { row }: { row: BotStatus }) => row.job && now.value ? `${Math.max(0, row.job.completesHour - now.value.hour)} 小时` : '—' },
]
onMounted(async () => { loading.value = true; try { now.value = await api.bots() } catch (cause) { error.value = cause instanceof Error ? cause.message : '加载失败' } finally { loading.value = false } })
</script>
