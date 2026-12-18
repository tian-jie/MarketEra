<script setup lang="ts">
import { computed } from 'vue'
import { batchLimit, itemEmoji, money, world, type RecipeItem } from '@/store/world'

const props = defineProps<{
  item: RecipeItem
}>()

const emit = defineEmits<{ (e: 'select', id: string): void }>()

const isGather = computed(() => props.item.category === 'raw')
const stockCount = (id: string) => world.living?.inventory.find((stock) => stock.item === id)?.availableQuantity ?? 0
const costLabel = computed(() => (props.item.cost === 0 ? '免费' : `${money(props.item.cost)} G`))
const stock = computed(() => stockCount(props.item.id))
const materialNote = computed(() => {
  if (isGather.value) return String(stock.value)
  return props.item.ingredients.filter((i) => !i.wear).map((i) => `${i.name} ${stockCount(i.key)}`).join(' · ') || '—'
})
const artClass = computed(() =>
  props.item.category === 'tool' ? 'tool' : props.item.category === 'clothing' ? 'clothing' : 'food',
)
</script>

<template>
  <article class="recipe-card">
    <div class="recipe-card-top">
      <div class="recipe-art" :class="artClass">{{ item.emoji }}</div>
      <t-tag variant="light">{{ isGather ? '资源采集' : '制造配方' }}</t-tag>
    </div>
    <h3>{{ item.name }}</h3>
    <div class="recipe-yield">
      <strong>{{ item.output }}</strong>
      <span>件 / {{ item.duration }} 游戏小时</span>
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
          <span class="ingredient-token">{{ itemEmoji(ing.key) }} {{ ing.name }} <em>{{ ing.qty }}{{ ing.wear ? ' 耐久' : '' }}</em></span>
        </template>
      </template>
      <span v-else class="ingredient-token">🌱 自然资源产出</span>
    </div>
    <div class="recipe-footer">
      <span class="stock-note">
        {{ isGather ? '当前库存 ' : '可用材料 ' }}<b>{{ materialNote }}</b>
      </span>
      <t-button class="recipe-start" variant="outline" theme="primary" :disabled="world.busy || !batchLimit" @click="emit('select', item.id)">
        {{ !batchLimit ? '队列已满' : isGather ? '开始采集' : '安排生产' }}
      </t-button>
    </div>
  </article>
</template>
