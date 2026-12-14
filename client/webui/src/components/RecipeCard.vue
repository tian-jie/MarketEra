<script setup lang="ts">
import { computed } from 'vue'
import type { RecipeItem } from '@/types'
import { MAX_QUEUE_SLOTS } from '@/data/seed'
import { inventoryCount, money, world } from '@/store/world'

const props = defineProps<{
  item: RecipeItem
  mode: 'gather' | 'craft' | 'life'
}>()

const emit = defineEmits<{ (e: 'select', id: string): void }>()

const isGather = computed(() => props.mode === 'gather')
const queueFull = computed(() => world.jobs.length >= MAX_QUEUE_SLOTS)
const costLabel = computed(() => (props.item.cost === 0 ? '免费' : `${money(props.item.cost)} G`))
const stock = computed(() => (isGather.value ? inventoryCount(props.item.resultKey) : null))
const materialNote = computed(() => {
  if (isGather.value) return `${inventoryCount(props.item.resultKey)}`
  if (!props.item.ingredients.length) return '—'
  return props.item.ingredients.map((i) => `${i.name} ${inventoryCount(i.key)}`).join(' · ')
})
const artClass = computed(() =>
  props.item.category === 'tool' ? 'tool' : props.item.category === 'clothing' ? 'clothing' : 'food',
)
</script>

<template>
  <article class="recipe-card">
    <div class="recipe-card-top">
      <div class="recipe-art" :class="artClass">{{ item.emoji }}</div>
      <span class="recipe-type">{{ isGather ? '资源采集' : item.label || '制造配方' }}</span>
    </div>
    <h3>{{ item.name }}</h3>
    <p class="recipe-desc">{{ item.description }}</p>
    <div class="recipe-yield">
      <strong>{{ item.output }}</strong>
      <span>{{ item.outputUnit }} / {{ item.duration }} 游戏小时</span>
    </div>
    <div class="recipe-details">
      <span class="detail-chip">◷ <b>{{ item.duration }}h</b></span>
      <span class="detail-chip">金币 <b>{{ costLabel }}</b></span>
      <span v-if="isGather" class="detail-chip">库存 <b>{{ stock }}</b></span>
    </div>
    <div class="ingredients-mini">
      <template v-if="item.ingredients.length">
        <template v-for="(ing, idx) in item.ingredients" :key="ing.key">
          <span v-if="idx" class="plus-sign">+</span>
          <span class="ingredient-token">{{ ing.emoji }} {{ ing.name }} <em>{{ ing.qty }}</em></span>
        </template>
      </template>
      <span v-else class="ingredient-token">🌱 自然资源产出</span>
    </div>
    <div class="recipe-footer">
      <span class="stock-note">
        {{ isGather ? '当前库存 ' : '可用材料 ' }}<b>{{ materialNote }}</b>
      </span>
      <button class="recipe-start" :disabled="queueFull" @click="emit('select', item.id)">
        {{ queueFull ? '队列已满' : isGather ? '开始采集 →' : '安排生产 →' }}
      </button>
    </div>
  </article>
</template>
