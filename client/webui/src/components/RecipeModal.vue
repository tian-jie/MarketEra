<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { MessagePlugin } from 'tdesign-vue-next'
import { batchLimit, itemEmoji, money, performWork, world, type RecipeItem } from '@/store/world'
import { parseQuantity } from '../../../minigame/assets/scripts/view'

const props = defineProps<{ item: RecipeItem | null; open: boolean }>()
const emit = defineEmits<{
  (e: 'update:open', value: boolean): void
}>()

const batchInput = ref('1')
const submitError = ref('')

watch(
  [() => props.open, () => props.item?.id],
  () => {
    batchInput.value = '1'
    submitError.value = ''
  },
)

const visible = computed({
  get: () => props.open,
  set: (value: boolean) => emit('update:open', value),
})

const batchCount = computed(() => parseQuantity(batchInput.value))
const maxBatchesPerAction = computed(() => Math.max(0, Math.floor(100 / (props.item?.output ?? 1))))
const allowedBatches = computed(() => Math.min(batchLimit.value, maxBatchesPerAction.value))
const outputQuantity = computed(() => {
  const batches = batchCount.value
  const item = props.item
  if (batches === undefined || !item) return undefined
  return batches * item.output
})
const batchInvalid = computed(() => batchCount.value === undefined || batchCount.value > allowedBatches.value)
const totalCost = computed(() => batchInvalid.value ? null : (props.item?.cost ?? 0) * (batchCount.value ?? 0))
const startDisabled = computed(() => !world.username || world.busy || !props.item || batchInvalid.value)

function changeBatch(delta: number): void {
  batchInput.value = String(Math.max(1, Math.min(allowedBatches.value, (batchCount.value ?? 1) + delta)))
}

function ingredientNote(ing: RecipeItem['ingredients'][number]): string {
  return `${itemEmoji(ing.key)} ${ing.name} ${ing.qty}${ing.wear ? ' 耐久' : ''}`
}

async function confirmStart(): Promise<void> {
  const item = props.item
  const quantity = outputQuantity.value
  if (!item || quantity === undefined || startDisabled.value) return
  submitError.value = ''
  if (!await performWork({ action: item.category === 'raw' ? 'produce' : 'craft', item: item.id, quantity })) {
    submitError.value = world.accountError
    return
  }
  emit('update:open', false)
  MessagePlugin.success(`${item.name} × ${quantity} 件已加入生产队列`)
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
          <h2>{{ item.name }}</h2>
        </div>
      </div>
    </template>

    <div v-if="item" class="recipe-modal">
      <div class="modal-section">
        <div class="modal-section-title">
          生产配方 <span>每批产出 <b>{{ item.output }} 件</b></span>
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
        <div><small>预计产出</small><b>{{ item.output }} 件</b></div>
      </div>

      <div class="batch-row">
        <div><b>生产批数</b><small>当前最多可追加 {{ allowedBatches }} 批（单次产出不超过 100 件）</small></div>
        <div class="stepper">
          <t-button variant="outline" aria-label="减少 10 批" @click="changeBatch(-10)">−10</t-button>
          <t-button variant="outline" aria-label="减少批数" @click="changeBatch(-1)">−</t-button>
          <input v-model="batchInput" class="field-input" inputmode="numeric" aria-label="生产批数" :aria-invalid="batchInvalid">
          <t-button variant="outline" aria-label="增加批数" @click="changeBatch(1)">＋</t-button>
          <t-button variant="outline" aria-label="增加 10 批" @click="changeBatch(10)">＋10</t-button>
        </div>
      </div>

      <t-alert v-if="batchInvalid" theme="error" role="alert"
        :message="allowedBatches ? `请输入 1 至 ${allowedBatches} 的整数批数。` : '队列已满，请等待或取消排队任务。'" />
      <div class="modal-total"><span>预计总金币成本</span><strong>{{ totalCost === null ? '—' : `${money(totalCost)} G` }}</strong></div>
      <t-alert v-if="submitError" theme="error" role="alert" :message="submitError" />
      <t-button class="modal-start" theme="primary" block :loading="world.busy" :disabled="startDisabled" @click="confirmStart">
        加入生产队列
      </t-button>
      <div class="modal-disclaimer">按批开工扣除材料和金币，成品由服务端入库。</div>
    </div>
  </t-dialog>
</template>
