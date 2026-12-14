<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { MessagePlugin } from 'tdesign-vue-next'
import { useRoute } from 'vue-router'
import RecipeCard from '@/components/RecipeCard.vue'
import RecipeModal from '@/components/RecipeModal.vue'
import type { ProductionMode, RecipeItem } from '@/types'
import { craftRecipes, gatherRecipes, inventoryLabels, lifeRecipes, MAX_QUEUE_SLOTS } from '@/data/seed'
import { jobProgress, jobRemainingSeconds, money, world } from '@/store/world'

const route = useRoute()
const modes: ProductionMode[] = ['gather', 'craft', 'life', 'secondhand', 'housing']

function modeFromQuery(): ProductionMode {
  const value = String(route.query.mode ?? '')
  return modes.includes(value as ProductionMode) ? (value as ProductionMode) : 'craft'
}

const activeMode = ref<ProductionMode>(modeFromQuery())
const activeFilter = ref<'all' | 'food' | 'tool' | 'clothing'>('all')

watch(
  () => route.query.mode,
  () => {
    activeMode.value = modeFromQuery()
    activeFilter.value = 'all'
  },
)
const modalOpen = ref(false)
const selected = ref<RecipeItem | null>(null)
const now = ref(Date.now())

const modeTabs: Array<{ mode: ProductionMode; icon: string; label: string }> = [
  { mode: 'gather', icon: '🌿', label: '采集' },
  { mode: 'craft', icon: '🛠️', label: '制造' },
  { mode: 'life', icon: '🏡', label: '生活' },
  { mode: 'secondhand', icon: '♻️', label: '二手' },
  { mode: 'housing', icon: '⌂', label: '住房' },
]

const titles: Record<ProductionMode, [string, string]> = {
  gather: ['采集资源', '采集原材料，为后续生产准备资源。'],
  craft: ['制造配方', '选择配方，安排下一批生产。'],
  life: ['生活与维护', '通过消费和维护改善生活状态。'],
  secondhand: ['二手流通', '让闲置物品重新进入经济循环。'],
  housing: ['住房经营', '建设自己的生活空间与经营场所。'],
}

const catalog = computed<RecipeItem[]>(() => {
  if (activeMode.value === 'gather') return gatherRecipes
  if (activeMode.value === 'craft') {
    const items = craftRecipes
    return activeFilter.value === 'all' ? items : items.filter((i) => i.category === activeFilter.value)
  }
  if (activeMode.value === 'life') return lifeRecipes
  return []
})

const showEmptyState = computed(() => activeMode.value === 'secondhand' || activeMode.value === 'housing')
const title = computed(() => titles[activeMode.value][0])
const subtitle = computed(() => titles[activeMode.value][1])
const balanceText = computed(() => money(world.balance))
const runningText = computed(() => String(world.jobs.length))
const nextFinish = computed(() => {
  const job = world.jobs[0]
  if (!job) return '—'
  const s = jobRemainingSeconds(job, now.value)
  return `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`
})

function switchMode(mode: ProductionMode): void {
  activeMode.value = mode
  activeFilter.value = 'all'
}

function openRecipe(id: string): void {
  const item = [...craftRecipes, ...gatherRecipes, ...lifeRecipes].find((r) => r.id === id)
  if (!item) return
  selected.value = item
  modalOpen.value = true
}

function refresh(): void {
  now.value = Date.now()
  MessagePlugin.success('生产与库存数据已刷新')
}
</script>

<template>
  <section class="page">
    <div class="page-title-row">
      <div>
        <div class="eyebrow">MAKE · GROW · CREATE</div>
        <h1>生产中心</h1>
        <p class="muted">把资源变成价值，建立自己的生产节奏。</p>
      </div>
      <button class="button button-secondary" @click="refresh">↻ 刷新状态</button>
    </div>

    <section class="production-overview">
      <div class="overview-item">
        <span class="overview-icon">⚒</span>
        <div><small>运行中的任务</small><strong>{{ runningText }} <em>/ {{ MAX_QUEUE_SLOTS }}</em></strong></div>
      </div>
      <div class="overview-divider"></div>
      <div class="overview-item">
        <span class="overview-icon peach">◷</span>
        <div><small>预计完成</small><strong>{{ nextFinish }} <em>后</em></strong></div>
      </div>
      <div class="overview-divider"></div>
      <div class="overview-item">
        <span class="overview-icon green">▣</span>
        <div><small>可用金币</small><strong>{{ balanceText }} <em>G</em></strong></div>
      </div>
      <div class="overview-note"><span>✦</span> 合理安排队列，让生产持续运转</div>
    </section>

    <div class="production-tabs" role="tablist" aria-label="生产类别">
      <button
        v-for="tab in modeTabs"
        :key="tab.mode"
        class="mode-tab"
        :class="{ active: activeMode === tab.mode }"
        role="tab"
        :aria-selected="activeMode === tab.mode"
        @click="switchMode(tab.mode)"
      >
        <span>{{ tab.icon }}</span> {{ tab.label }}
      </button>
    </div>

    <div class="production-layout">
      <section class="production-main-col">
        <div class="section-heading">
          <div><h2>{{ title }}</h2><p>{{ subtitle }}</p></div>
          <div v-if="activeMode === 'craft'" class="filter-pills">
            <button
              v-for="filter in ([['all', '全部'], ['food', '食品'], ['tool', '工具'], ['clothing', '服饰']] as const)"
              :key="filter[0]"
              class="filter-pill"
              :class="{ active: activeFilter === filter[0] }"
              @click="activeFilter = filter[0]"
            >
              {{ filter[1] }}
            </button>
          </div>
        </div>

        <div v-if="showEmptyState" class="recipe-grid">
          <div class="empty-state">
            <div>{{ activeMode === 'housing' ? '⌂' : '♻️' }}</div>
            <b>{{ activeMode === 'housing' ? '住房经营' : '二手流通' }}</b>
            <p>这个板块将在后续原型中接入商品流转、资产配置与生活品质玩法。</p>
            <button class="small-button" @click="MessagePlugin.info('该功能正在规划中')">了解规划</button>
          </div>
        </div>
        <div v-else class="recipe-grid">
          <RecipeCard
            v-for="item in catalog"
            :key="item.id"
            :item="item"
            :mode="activeMode === 'gather' ? 'gather' : activeMode === 'life' ? 'life' : 'craft'"
            @select="openRecipe"
          />
        </div>
      </section>

      <aside class="production-side-col">
        <section class="panel queue-panel">
          <div class="panel-heading">
            <div><div class="eyebrow">IN PROGRESS</div><h3>生产队列</h3></div>
            <span class="queue-badge">{{ world.jobs.length }} 项进行中</span>
          </div>
          <div class="queue-list">
            <div v-if="!world.jobs.length" class="empty-queue">
              <span>✧</span><b>队列暂时空闲</b><small>选择一个配方，开始新的生产计划。</small>
            </div>
            <div v-for="job in world.jobs.slice(0, 4)" :key="job.id" class="queue-job">
              <div class="queue-job-top">
                <span class="queue-job-emoji">{{ job.emoji }}</span>
                <div class="queue-job-copy"><b>{{ job.name }}</b><small>{{ job.batches }} 批 · 自动入库</small></div>
                <span class="queue-job-pct">{{ jobProgress(job, now) }}%</span>
              </div>
              <div class="queue-progress"><i :style="{ width: `${jobProgress(job, now)}%` }"></i></div>
              <div class="queue-remaining">
                <span>生产进度</span>
                <b>{{ jobRemainingSeconds(job, now) }} 秒</b>
              </div>
            </div>
          </div>
          <button class="queue-add" @click="MessagePlugin.info(`当前演示最多 ${MAX_QUEUE_SLOTS} 个生产队列`)">
            ＋ 添加生产计划
          </button>
        </section>

        <section class="panel inventory-panel">
          <div class="panel-heading">
            <div><div class="eyebrow">YOUR STORAGE</div><h3>常用库存</h3></div>
            <RouterLink class="text-link" to="/assets">全部 <span>→</span></RouterLink>
          </div>
          <div class="inventory-list">
            <div v-for="[key, emoji, name] in inventoryLabels" :key="key" class="inventory-row">
              <span class="inventory-emoji">{{ emoji }}</span>
              <b>{{ name }}</b>
              <span>{{ world.inventory[key] ?? 0 }}<small>件</small></span>
            </div>
          </div>
        </section>

        <div class="production-tip">
          <span>✧</span>
          <div><b>生产小贴士</b><p>工具耐久会随生产消耗。记得留意库存，并为下一批任务准备材料。</p></div>
        </div>
      </aside>
    </div>

    <footer class="page-footer">
      <span>MarketEra</span><span>生产与采集 · 让每份资源都有去处</span><span>Web UI · v0.1</span>
    </footer>

    <RecipeModal v-model:open="modalOpen" :item="selected" @started="refresh" />
  </section>
</template>
