<template>
  <t-card title="机器人历史" :loading="loading">
    <t-alert v-if="error" theme="error" :message="error" class="page-alert" />
    <t-empty v-else-if="!loading && !visible.length" description="此页暂无机器人历史" />
    <template v-else>
      <div class="bot-chart" aria-label="每日机器人工时占比">
        <div class="chart-axis" aria-hidden="true"><span>100%</span><span>75%</span><span>50%</span><span>25%</span><span>0%</span></div>
        <div class="chart-plot">
          <div v-for="day in chartDays" :key="day.day" class="chart-day">
            <button class="chart-hit" type="button" :aria-label="`第 ${day.day + 1} 天的工时占比`" :aria-describedby="`bot-chart-day-${day.day}`">
              <span class="chart-stack"><i v-for="part in day.parts" :key="part.key" :class="part.key" :style="{ height: `${part.percent}%` }" /></span>
            </button>
            <small>第{{ day.day + 1 }}天{{ day.partial ? '*' : '' }}</small>
            <div :id="`bot-chart-day-${day.day}`" class="chart-tooltip" role="tooltip">
              <strong>第 {{ day.day + 1 }} 天</strong><small>记录 {{ day.hoursObserved }}/24 小时，容量 {{ format(day.capacity) }} 工时</small>
              <dl><template v-for="part in day.parts" :key="part.key"><dt>{{ part.label }}</dt><dd>{{ part.percent.toFixed(2) }}% · {{ part.value }} 工时</dd></template></dl>
            </div>
          </div>
        </div>
      </div>
      <t-table :data="visible" :columns="columns" row-key="day" hover />
    </template>
    <t-space class="pagination">
      <t-button variant="outline" @click="move(-1)">较新记录</t-button><span>第 {{ page }} 页</span><t-button variant="outline" @click="move(1)">较早记录</t-button>
    </t-space>
  </t-card>
</template>
<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api, type BotDay } from '../api'
type ChartPart = { key: string; label: string; value: number; percent: number }
const route = useRoute(); const router = useRouter(); const rows = ref<BotDay[]>([]); const names = ref<Record<string, string>>({}); const loading = ref(false); const error = ref('')
const page = computed(() => Math.max(1, Number(route.query.page) || 1)); const visible = computed(() => rows.value.slice(0, 30)); const hasOlder = computed(() => rows.value.length > 30)
const labels = [['grain', '采粮'], ['ration', '做口粮'], ['clothes', '做衣服']] as const
const breakdown = (day: BotDay): ChartPart[] => {
  const busy = Object.values(day.workHours).reduce((sum, value) => sum + value, 0)
  const capacity = day.hoursObserved ? (busy + day.idleHours) * 24 / day.hoursObserved : 0
  const values: ChartPart[] = labels.map(([key, label]) => ({ key, label, value: day.workHours[key] ?? 0, percent: 0 }))
  values.push({ key: 'other', label: '其他生产', value: busy - values.reduce((sum, part) => sum + part.value, 0), percent: 0 })
  values.push({ key: 'idle', label: '空闲', value: day.idleHours, percent: 0 })
  return values.map(part => ({ ...part, percent: capacity ? part.value / capacity * 100 : 0 }))
}
const chartDays = computed(() => [...visible.value].reverse().map(day => {
  const busy = Object.values(day.workHours).reduce((sum, value) => sum + value, 0)
  const capacity = day.hoursObserved ? (busy + day.idleHours) * 24 / day.hoursObserved : 0
  return { ...day, capacity, partial: day.hoursObserved < 24, parts: breakdown(day) }
}))
const format = (value: number) => Number.isInteger(value) ? String(value) : value.toFixed(2)
const workText = (day?: BotDay) => !day ? '—' : Object.entries(day.workHours).map(([key, value]) => `${names.value[key] ?? key} ${value}`).join('；') || '无工单'
const columns = [
  { colKey: 'day', title: '游戏日', cell: (_h: unknown, { row }: { row: BotDay }) => `第 ${row.day + 1} 天` }, { colKey: 'hoursObserved', title: '已记录小时', cell: (_h: unknown, { row }: { row: BotDay }) => `${row.hoursObserved} / 24` },
  { colKey: 'busy', title: '忙碌工时', cell: (_h: unknown, { row }: { row: BotDay }) => Object.values(row.workHours).reduce((a, b) => a + b, 0) }, { colKey: 'idleHours', title: '空闲工时' },
  { colKey: 'rate', title: '忙碌率', cell: (_h: unknown, { row }: { row: BotDay }) => { const busy = Object.values(row.workHours).reduce((a, b) => a + b, 0); const total = busy + row.idleHours; return total ? `${(busy / total * 100).toFixed(1)}%` : '—' } }, { colKey: 'work', title: '按商品工时', cell: (_h: unknown, { row }: { row: BotDay }) => workText(row) },
]
async function load() { loading.value = true; error.value = ''; try { const history = await api.botHistory(page.value); rows.value = history.days; names.value = Object.fromEntries(history.rules.catalog.map(item => [item.id, item.name])) } catch (cause) { error.value = cause instanceof Error ? cause.message : '加载失败' } finally { loading.value = false } }
function move(offset: number) {
  if ((offset < 0 && page.value <= 1) || (offset > 0 && !hasOlder.value)) return
  router.push({ path: '/bots/history', query: { page: String(page.value + offset) } })
}
onMounted(load); watch(page, load)
</script>
