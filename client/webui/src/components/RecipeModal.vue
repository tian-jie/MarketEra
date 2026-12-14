<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { MessagePlugin } from 'tdesign-vue-next'
import type { RecipeItem } from '@/types'
import { MAX_BATCHES, MAX_QUEUE_SLOTS } from '@/data/seed'
import { canAfford, inventoryCount, money, startProduction, world } from '@/store/world'

const props = defineProps<{ item: RecipeItem | null; open: boolean }>()
const emit = defineEmits<{
  (e: 'update:open', value: boolean): void
  (e: 'started', name: string, batches: number): void
}>()

const batchCount = ref(1)

watch(
  () => props.item,
  () => {
    batchCount.value = 1
  },
)

const visible = computed({
  get: () => props.open,
  set: (value: boolean) => emit('update:open', value),
})

const totalCost = computed(() => (props.item?.cost ?? 0) * batchCount.value)
const affordable = computed(() => (props.item ? canAfford(props.item, batchCount.value) : false))
const queueFull = computed(() => world.jobs.length >= MAX_QUEUE_SLOTS)
const startDisabled = computed(() => !props.item || !affordable.value || queueFull.value)
const startLabel = computed(() => {
  if (queueFull.value) return '生产队列已满'
  return affordable.value ? '加入生产队列' : '材料或金币不足'
})

function changeBatch(delta: number): void {
  batchCount.value = Math.min(MAX_BATCHES, Math.max(1, batchCount.value + delta))
}

function ingredientNote(ing: RecipeItem['ingredients'][number]): string {
  return `${ing.emoji} ${ing.name} ${ing.qty}${ing.wear ? ' 耐久' : ''}`
}

function confirmStart(): void {
  if (!props.item) return
  const result = startProduction(props.item, batchCount.value)
  if (!result.ok) {
    const messages: Record<string, string> = {
      queue_full: '生产队列已满，请先等待任务完成',
      unaffordable: '材料或金币不足，无法启动生产',
      demo_only: '该生活配方为交互示意，暂不扣除库存',
      bad_batches: '批数无效',
      unknown_recipe: '未知配方',
    }
    MessagePlugin.warning(messages[result.reason] ?? '无法开始生产')
    return
  }
  emit('started', props.item.name, batchCount.value)
  emit('update:open', false)
  MessagePlugin.success(`${props.item.name} × ${batchCount.value} 批已加入生产队列`)
}
</script>

<template>
  <t-dialog
    v-model:visible="visible"
    :footer="false"
    width="480px"
    class="recipe-dialog"
    :close-btn="true"
    :confirm-btn="null"
    :cancel-btn="null"
  >
    <template #header>
      <div v-if="item" class="modal-top">
        <div class="modal-emoji">{{ item.emoji }}</div>
        <div>
          <div class="eyebrow">RECIPE DETAILS</div>
          <h2>{{ item.name }}</h2>
          <p>{{ item.description }}</p>
        </div>
      </div>
    </template>

    <div v-if="item" class="recipe-modal">
      <div class="modal-section">
        <div class="modal-section-title">
          生产配方 <span>每批产出 <b>{{ item.output }} {{ item.outputUnit }}</b></span>
        </div>
        <div class="ingredient-list">
          <span v-if="!item.ingredients.length" class="ingredient-token">🌱 自然资源产出</span>
          <span v-for="ing in item.ingredients" :key="ing.key" class="ingredient-token">
            {{ ingredientNote(ing) }}
          </span>
        </div>
      </div>

      <div class="modal-meta-grid">
        <div><small>生产耗时</small><b>{{ item.duration }} 游戏小时</b></div>
        <div><small>金币成本</small><b>{{ money(item.cost) }} G</b></div>
        <div><small>预计产出</small><b>{{ item.output }} {{ item.outputUnit }}</b></div>
      </div>

      <div class="batch-row">
        <div><b>生产批数</b><small>可根据材料库存调整（1–{{ MAX_BATCHES }}）</small></div>
        <div class="stepper">
          <button type="button" aria-label="减少批数" @click="changeBatch(-1)">−</button>
          <strong>{{ batchCount }}</strong>
          <button type="button" aria-label="增加批数" @click="changeBatch(1)">＋</button>
        </div>
      </div>

      <div class="modal-total"><span>本次总成本</span><strong>{{ money(totalCost) }} G</strong></div>
      <button class="button button-primary modal-start" :disabled="startDisabled" @click="confirmStart">
        {{ startLabel }} <span>→</span>
      </button>
      <div class="modal-disclaimer">原型演示：每游戏小时按 1 分钟换算，完成后自动入库。</div>
    </div>
  </t-dialog>
</template>
