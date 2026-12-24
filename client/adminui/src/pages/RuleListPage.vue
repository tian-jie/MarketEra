<template>
  <t-card :title="table?.title || '经济规则'" :loading="loading">
    <template #actions v-if="table?.addLabel && table.id !== 'inputs'"><t-button theme="primary" @click="router.push(`/rules/${table.id}/new`)" >{{ table.addLabel }}</t-button></template>
    <p class="hint">{{ table?.description }}</p>
    <t-alert v-if="error" theme="error" :message="error" class="page-alert" />
    <t-empty v-else-if="!loading && !table?.rows.length && table?.id !== 'inputs'" description="暂无记录" />
    <template v-else-if="table?.id === 'inputs'">
      <section v-for="group in table.groups" :key="group.key" class="input-group">
        <div class="group-heading">
          <h3>{{ group.label }}</h3>
          <t-button v-if="group.canAdd" theme="primary" variant="outline" size="small" @click="addInput(group.key)">新增耗材</t-button>
        </div>
        <p v-if="!group.hasRecipe" class="hint">暂无生产配方。<t-button variant="text" size="small" @click="router.push('/rules/recipes/new')">新增生产配方</t-button></p>
        <p v-else-if="!group.canAdd" class="hint">基础原料生产不允许耗材。</p>
        <t-table :data="group.rows" :columns="inputColumns" row-key="key" hover empty="暂无耗材" />
      </section>
    </template>
    <t-table v-else :data="table?.rows || []" :columns="columns" row-key="key" hover />
  </t-card>
</template>
<script setup lang="ts">
import { computed, h, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { Button, Popconfirm, Space, type BaseTableCol } from 'tdesign-vue-next'
import { api, type RuleCommand, type TableDto, type TableRowDto } from '../api'

const route = useRoute(); const router = useRouter()
const table = ref<TableDto>(); const loading = ref(false); const error = ref('')
const displayColumns = computed(() => table.value?.headers.map((title, index) => ({
  colKey: `cells.${index}`, title, cell: (_h: unknown, { row }: { row: TableRowDto }) => row.cells[index] || '—',
})) ?? [])
const actionColumn: BaseTableCol<TableRowDto> = { colKey: 'actions', title: '操作', width: 180, cell: (render, { row }) => render(Space, null, () => [
  render(Button, { theme: 'primary', variant: 'text', size: 'small', onClick: () => edit(row) }, () => '编辑'),
  table.value?.id === 'inputs' ? render(Popconfirm, {
    theme: 'danger', content: '删除该耗材后立即生效，是否继续？', confirmBtn: '确认删除', cancelBtn: '取消',
    onConfirm: () => remove(row),
  }, () => render(Button, { theme: 'danger', variant: 'text', size: 'small' }, () => '删除')) : null,
]) }
const columns = computed(() => [...displayColumns.value, actionColumn] as BaseTableCol<TableRowDto>[])
const inputColumns = computed(() => [displayColumns.value[1], displayColumns.value[2], actionColumn].filter(Boolean) as BaseTableCol<TableRowDto>[])
async function load() {
  loading.value = true; error.value = ''
  try { table.value = await api.table(String(route.params.section)) }
  catch (cause) { error.value = cause instanceof Error ? cause.message : '加载失败' }
  finally { loading.value = false }
}
function addInput(parent: string) { router.push({ path: '/rules/inputs/new', query: { parent } }) }
function edit(row: TableRowDto) {
  router.push({ path: `/rules/${table.value?.id}/edit`, query: { key: row.key, ...(row.parent ? { parent: row.parent } : {}) } })
}
async function remove(row: TableRowDto) {
  const command: RuleCommand = { table: 'inputs', key: row.key, parent: row.parent, adding: false, deleting: true, fields: {} }
  try { await api.command(command); await load() }
  catch (cause) { error.value = cause instanceof Error ? cause.message : '删除失败' }
}
onMounted(load); watch(() => route.params.section, load)
</script>
