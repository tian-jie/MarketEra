<template>
  <t-card title="城市历史" :loading="loading">
    <template #actions><t-button variant="outline" @click="router.push('/city')">返回城市概况</t-button></template>
    <t-alert v-if="error" theme="error" :message="error" class="page-alert" />
    <t-empty v-else-if="!loading && !visible.length" description="此页暂无城市历史记录" />
    <t-table v-else :data="visible" :columns="columns" row-key="day" hover />
    <t-space class="pagination">
      <t-button variant="outline" @click="move(-1)">较新记录</t-button>
      <span>第 {{ page }} 页</span>
      <t-button variant="outline" @click="move(1)">较早记录</t-button>
    </t-space>
    <p class="hint">未知入库或出库保持「—」，不会伪造为零。</p>
  </t-card>
</template>
<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api, type CityDay } from '../api'
const route = useRoute(); const router = useRouter(); const rows = ref<CityDay[]>([]); const loading = ref(false); const error = ref('')
const page = computed(() => Math.max(1, Number(route.query.page) || 1)); const hasOlder = computed(() => rows.value.length > 30); const visible = computed(() => rows.value.slice(0, 30))
const nullable = (value: number | null | undefined) => value == null ? '—' : String(value)
const flowColumns = (prefix: keyof CityDay, label: string) => ([
  { colKey: `${prefix}Received`, title: `${label}入库`, cell: (_h: unknown, { row }: { row: CityDay }) => nullable(row[`${prefix}Received` as keyof CityDay] as number | null) },
  { colKey: `${prefix}Issued`, title: `${label}出库`, cell: (_h: unknown, { row }: { row: CityDay }) => nullable(row[`${prefix}Issued` as keyof CityDay] as number | null) },
  { colKey: String(prefix), title: `${label}结余`, cell: (_h: unknown, { row }: { row: CityDay }) => nullable(row[prefix] as number | null | undefined) },
] as const).flat()
const columns = [
  { colKey: 'day', title: '游戏日', cell: (_h: unknown, { row }: { row: CityDay }) => `第 ${row.day + 1} 天` },
  { colKey: 'population', title: '居民数' },
  ...flowColumns('rations', '口粮'),
  ...flowColumns('fineRation', '高级口粮'),
  ...flowColumns('clothes', '衣服'),
  ...flowColumns('fineClothes', '华丽衣服'),
  ...flowColumns('jewelry', '首饰'),
  ...flowColumns('decoration', '装饰品'),
  ...flowColumns('fineFurnishing', '精致家具'),
]
async function load() { loading.value = true; error.value = ''; try { rows.value = (await api.cityHistory(page.value)).days } catch (cause) { error.value = cause instanceof Error ? cause.message : '加载失败' } finally { loading.value = false } }
function move(offset: number) {
  if ((offset < 0 && page.value <= 1) || (offset > 0 && !hasOlder.value)) return
  router.push({ path: '/city/history', query: { page: String(page.value + offset) } })
}
onMounted(load); watch(page, load)
</script>