<template>
  <t-card title="城市概况" :loading="loading">
    <template #actions><t-button variant="outline" @click="router.push('/city/history')">查看城市历史</t-button></template>
    <t-alert v-if="error" theme="error" :message="error" class="page-alert" />
    <t-empty v-else-if="!loading && !city" description="当前世界未启用城市" />
    <template v-else>
      <t-space class="metrics" break-line>
        <t-card class="metric"><small>居民数</small><strong>{{ city?.population }} 人</strong></t-card>
        <t-card class="metric"><small>游戏时间</small><strong>{{ time(city?.hour ?? 0) }}</strong></t-card>
      </t-space>
      <t-form v-if="city" class="mix" label-width="120px" @submit="save">
        <t-form-item label="机器人数量"><t-input v-model="botCount" /></t-form-item>
        <t-form-item label="居民比率"><t-input v-model="ratio" /></t-form-item>
        <t-button type="submit" :loading="saving">保存人口参数</t-button>
      </t-form>
      <t-alert v-if="saveError" theme="error" :message="saveError" class="page-alert" />
      <t-table :data="city?.warehouse ?? []" :columns="columns" row-key="item" hover />
      <p class="hint">库存不计在制品、卖盘或未来采购；本轮缺口不会滚入下一轮。</p>
    </template>
  </t-card>
</template>
<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { api, type CityOverview, type CityStock } from '../api'
const router = useRouter(); const city = ref<CityOverview | null>(null); const loading = ref(false); const error = ref('')
const botCount = ref(''); const ratio = ref(''); const saving = ref(false); const saveError = ref('')
const remember = (value: CityOverview) => { botCount.value = String(value.botTarget); ratio.value = value.residentRatio }
const time = (hour: number) => `第 ${Math.floor(hour / 24) + 1} 天 ${String(hour % 24).padStart(2, '0')}:00`
const itemNames: Record<string, string> = {
  ration: '基础口粮', 'fine-ration': '高级口粮', clothes: '普通衣服', 'fine-clothes': '华丽衣服',
  jewelry: '首饰', decoration: '装饰品', 'fine-furnishing': '精致家具',
}
const itemName = (id: string) => itemNames[id] ?? id
const formatDemand = (value: number) => Number.isInteger(value) ? String(value) : value.toFixed(2)
const coverage = (row: CityStock) => row.dailyDemand ? `${(row.quantity / row.dailyDemand).toFixed(1)} 天` : '—'
const columns = [
  { colKey: 'item', title: '物资', cell: (_h: unknown, { row }: { row: CityStock }) => itemName(row.item) },
  { colKey: 'dailyDemand', title: '日均需求', cell: (_h: unknown, { row }: { row: CityStock }) => formatDemand(row.dailyDemand) },
  { colKey: 'quantity', title: '当前库存' },
  { colKey: 'coverage', title: '可维持', cell: (_h: unknown, { row }: { row: CityStock }) => coverage(row) },
  { colKey: 'pendingDemand', title: '本轮未满足' }, { colKey: 'reserveTarget', title: '30 天目标' },
]
const save = async () => {
  saving.value = true; saveError.value = ''
  try { city.value = await api.savePopulation(botCount.value, ratio.value); if (city.value) remember(city.value) }
  catch (cause) {
    saveError.value = cause instanceof Error ? cause.message : '保存失败'
    if (city.value) remember(city.value)
  } finally { saving.value = false }
}
onMounted(async () => { loading.value = true; try { city.value = await api.city(); if (city.value) remember(city.value) } catch (cause) { error.value = cause instanceof Error ? cause.message : '加载失败' } finally { loading.value = false } })
</script>