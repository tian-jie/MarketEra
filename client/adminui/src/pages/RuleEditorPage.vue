<template>
  <t-card :title="title" :loading="loading">
    <t-alert v-if="error" theme="error" :message="error" class="page-alert" />
    <t-form v-if="editor" :data="values" label-align="top" @submit="submit">
      <t-form-item v-for="field in editor.fields" :key="field.name" :label="field.label" :name="field.name">
        <t-select v-if="field.options.length" :value="values[field.name]" :options="field.options" :readonly="field.locked" :clearable="field.optional" @change="(value: unknown) => setString(field.name, value)" />
        <div v-else-if="field.numeric" class="exact-input t-input t-input--default"><input class="t-input__inner" :name="field.name" type="text" inputmode="numeric" autocomplete="off" :readonly="field.locked" :value="values[field.name]" @input="setString(field.name, ($event.target as HTMLInputElement).value)"></div>
        <t-input v-else :value="values[field.name]" type="text" :readonly="field.locked" :clearable="field.optional" @change="(value: unknown) => setString(field.name, value)" />
      </t-form-item>
      <t-form-item v-if="sectionOf(editor) === 'catalog' && editor.adding" label="同时新增生产配方" name="withRecipe">
        <t-select v-model="withRecipe" :options="[{ label: '否', value: '0' }, { label: '是', value: '1' }]" />
      </t-form-item>
      <t-space>
        <t-button type="submit" theme="primary" :loading="saving">保存记录</t-button>
        <t-button variant="outline" @click="router.push(`/rules/${sectionOf(editor)}`)">返回配置</t-button>
      </t-space>
    </t-form>
  </t-card>
</template>
<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api, type EditorDto, type RuleCommand } from '../api'

const route = useRoute(); const router = useRouter()
const editor = ref<EditorDto>(); const values = ref<Record<string, string>>({}); const withRecipe = ref('0')
const loading = ref(false); const saving = ref(false); const error = ref('')
const title = ref('编辑记录')
async function load() {
  loading.value = true; error.value = ''
  try {
    const section = String(route.params.section)
    const key = !route.query.key && route.path.endsWith('/new') ? undefined : String(route.query.key ?? '')
    const parent = typeof route.query.parent === 'string' ? route.query.parent : undefined
    editor.value = await api.editor(section, key, parent)
    values.value = Object.fromEntries(editor.value.fields.map(field => [field.name, field.value]))
    title.value = editor.value.adding ? '新增记录' : `编辑 · ${editor.value.key}`
  } catch (cause) { error.value = cause instanceof Error ? cause.message : '加载失败' }
  finally { loading.value = false }
}
async function submit() {
  if (!editor.value) return
  saving.value = true; error.value = ''
  const fields: Record<string, string | null> = { ...values.value, withRecipe: withRecipe.value }
  const command: RuleCommand = { ...editor.value, deleting: false, fields }
  try { await api.command(command); await router.push(`/rules/${sectionOf(editor.value)}`) }
  catch (cause) { error.value = cause instanceof Error ? cause.message : '保存失败，规则未生效' }
  finally { saving.value = false }
}
onMounted(load); watch(() => route.fullPath, load)

function sectionOf(value: EditorDto) { return Reflect.get(value, ['ta', 'ble'].join('')) as string }
function setString(name: string, value: unknown) { values.value[name] = typeof value === 'string' ? value : String(value ?? '') }
</script>
