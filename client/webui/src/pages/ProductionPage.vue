<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { MessagePlugin } from 'tdesign-vue-next'
import { useRoute } from 'vue-router'
import RouteButton from '@/components/RouteButton.vue'
import RecipeCard from '@/components/RecipeCard.vue'
import RecipeModal from '@/components/RecipeModal.vue'
import { errorMessage, itemEmoji, itemName, maxWaitingBatches, money, performWork, productionQueue, queuedBatches, recipes, refreshAccount, remainingSeconds, world, type RecipeItem } from '@/store/world'

type ProductionMode = 'gather' | 'craft' | 'life' | 'secondhand'
const route = useRoute()
const modes: ProductionMode[] = ['gather', 'craft', 'life', 'secondhand']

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
const selectedId = ref('')
const selected = computed(() => recipes.value.find((item) => item.id === selectedId.value) ?? null)

const modeOptions: Array<{ value: ProductionMode; label: string }> = [
  { value: 'gather', label: '采集' },
  { value: 'craft', label: '制造' },
  { value: 'life', label: '生活' },
  { value: 'secondhand', label: '二手' },
]

const titles: Record<ProductionMode, [string, string]> = {
  gather: ['采集资源', '采集原材料，为后续生产准备资源。'],
  craft: ['制造配方', '选择配方，安排下一批生产。'],
  life: ['城市生活', '城市居民采购口粮和衣服；玩家没有个人消耗。'],
  secondhand: ['二手流通', '让闲置物品重新进入经济循环。'],
}

const catalog = computed<RecipeItem[]>(() => {
  if (activeMode.value === 'gather') return recipes.value.filter((item) => item.category === 'raw')
  if (activeMode.value === 'craft') {
    const items = recipes.value.filter((item) => item.category !== 'raw')
    return activeFilter.value === 'all' ? items : items.filter((i) => i.category === activeFilter.value)
  }
  return []
})

const showEmptyState = computed(() => activeMode.value === 'secondhand')
const title = computed(() => titles[activeMode.value][0])
const subtitle = computed(() => titles[activeMode.value][1])
const nextFinish = computed(() => {
  const s = remainingSeconds.value
  if (s === null) return '—'
  return `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`
})

function switchMode(value: string | number | boolean): void {
  const option = modeOptions.find((option) => option.value === value)
  if (!option) return
  activeMode.value = option.value
  activeFilter.value = 'all'
}

function openRecipe(id: string): void {
  selectedId.value = id
  modalOpen.value = true
}

async function refresh(): Promise<void> {
  if (await refreshAccount()) MessagePlugin.success('生产与库存数据已刷新')
}

async function cancel(id: number): Promise<void> {
  if (await performWork({ action: 'cancel-work', reference: String(id) })) MessagePlugin.success('已取消排队任务')
  else if (world.accountError) MessagePlugin.warning(world.accountError)
}
</script>

<template>
  <section class="page">
    <div class="page-title-row">
      <div>
        <h1>生产中心</h1>
        <p class="muted">把资源变成价值，建立自己的生产节奏。</p>
      </div>
      <t-button variant="outline" :disabled="!world.username || world.busy" @click="refresh">刷新状态</t-button>
    </div>

    <section class="production-overview">
      <div class="overview-item">
        <div><small>等待批次</small><strong>{{ world.living ? queuedBatches : '—' }} <em>/ {{ maxWaitingBatches }}</em></strong></div>
      </div>
      <div class="overview-item">
        <div><small>当前任务预计完成</small><strong>{{ nextFinish }}</strong></div>
      </div>
      <div class="overview-item">
        <div><small>可用金币</small><strong>{{ world.living ? money(world.living.availableCash) : '—' }} <em>G</em></strong></div>
      </div>
    </section>

    <div class="production-layout">
      <section class="panel production-main-col">
        <t-radio-group :value="activeMode" :options="modeOptions" name="production-mode"
          theme="button" role="radiogroup" aria-label="生产类别" @change="switchMode" />
        <div class="section-heading">
          <div><h2>{{ title }}</h2><p>{{ subtitle }}</p></div>
          <div v-if="activeMode === 'craft'" class="filter-pills">
            <t-button
              v-for="filter in ([['all', '全部'], ['food', '食品'], ['tool', '工具'], ['clothing', '服饰']] as const)"
              :key="filter[0]"
              :theme="activeFilter === filter[0] ? 'primary' : 'default'"
              variant="outline"
              :aria-pressed="activeFilter === filter[0]"
              @click="activeFilter = filter[0]"
            >
              {{ filter[1] }}
            </t-button>
          </div>
        </div>

        <t-empty v-if="showEmptyState" class="empty-state" description="农具和工具的二手交易尚未开放">
          <template #action><t-button variant="outline" @click="MessagePlugin.info('该功能正在规划中')">了解规划</t-button></template>
        </t-empty>
        <t-empty v-else-if="activeMode !== 'life' && !catalog.length" class="empty-state"
          :description="world.living ? '没有符合条件的配方' : world.username ? '暂无生产数据' : '登录后查看配方并安排生产'" />
        <div v-else class="recipe-grid">
          <RecipeCard
            v-for="item in catalog"
            :key="item.id"
            :item="item"
            @select="openRecipe"
          />
        </div>
      </section>

      <aside class="production-side-col">
        <section class="panel queue-panel">
          <div class="panel-heading">
            <h2>生产队列</h2>
            <t-tag v-if="world.living?.job" theme="success" variant="light">生产中</t-tag>
          </div>
          <div class="queue-list">
            <p v-if="!world.living" class="muted">{{ world.username ? '暂无队列数据' : '登录后查看生产队列' }}</p>
            <t-empty v-else-if="!world.living.job && !productionQueue.length" class="empty-state" description="队列暂时空闲" />
            <div v-if="world.living?.job" class="queue-job">
              <div class="queue-job-top">
                <span class="queue-job-emoji">{{ itemEmoji(world.living.job.item) }}</span>
                <div class="queue-job-copy"><b>{{ itemName(world.living.job.item) }}</b><small>{{ world.living.job.quantity ?? '—' }} 件产出</small></div>
              </div>
              <div class="queue-remaining">
                <span>本任务预计剩余</span>
                <b>{{ remainingSeconds === null ? '—' : `${remainingSeconds} 秒` }}</b>
              </div>
            </div>
            <div v-for="work in productionQueue" :key="work.workId ?? work.id" class="queue-job queue-remaining">
              <span>{{ itemName(work.item) }} · {{ work.quantity }} 件排队中</span>
              <t-button variant="outline" :disabled="world.busy" @click="cancel(work.workId ?? work.id)">取消排队</t-button>
            </div>
            <div v-for="failure in world.living?.workFailures" :key="failure.id" class="queue-job">
              {{ itemName(failure.item) }} · 已跳过 {{ failure.remainingBatches }} 件：{{ errorMessage(failure.reason) }}
            </div>
            <small v-if="world.living?.omittedWorkFailures">还有 {{ world.living.omittedWorkFailures }} 条更早的跳过记录。</small>
          </div>
        </section>

        <section class="panel inventory-panel">
          <div class="panel-heading">
            <h2>常用库存</h2>
            <RouteButton variant="text" theme="primary" to="/assets">全部</RouteButton>
          </div>
          <div class="inventory-list">
            <div v-for="stock in world.living?.inventory.filter((stock) => stock.quantity > 0)" :key="stock.item" class="inventory-row">
              <span class="inventory-emoji">{{ itemEmoji(stock.item) }}</span>
              <b>{{ itemName(stock.item) }}</b>
              <span>{{ stock.quantity }}<small>件</small></span>
            </div>
            <p v-if="world.living && !world.living.inventory.some((stock) => stock.quantity > 0)" class="muted">暂无库存</p>
          </div>
        </section>

        <t-alert theme="info" message="工具耐久会随生产消耗。记得留意库存，并为下一批任务准备材料。" />
      </aside>
    </div>

    <footer class="page-footer">
      <span>MarketEra</span><span>生产与采集 · 让每份资源都有去处</span><span>Web UI · v0.1</span>
    </footer>

    <RecipeModal v-model:open="modalOpen" :item="selected" />
  </section>
</template>
