<script setup lang="ts">
import { computed } from 'vue'
import RouteButton from '@/components/RouteButton.vue'
import { assetValue, clock, grain, itemEmoji, itemName, marketPhase, maxWaitingBatches, money, queuedBatches, remainingSeconds, world } from '@/store/world'

const chartPoints = computed(() => {
  const points = world.chart?.intraday ?? []
  if (points.length < 2) return ''
  const prices = points.map(({ price }) => price)
  const low = Math.min(...prices)
  const range = Math.max(...prices) - low
  return points.map(({ hour, price }) => `${hour * 20},${range ? 82 - (price - low) / range * 72 : 46}`).join(' ')
})
const grainChange = computed(() => grain.value && grain.value.previousClose > 0
  ? `${((grain.value.price / grain.value.previousClose - 1) * 100).toFixed(2)}%` : '—')
</script>

<template>
  <section class="page town-home">
    <header class="hero-card town-banner">
      <div class="hero-content">
        <div class="town-stamps">
          <t-tag theme="primary" variant="light">小镇公告板</t-tag>
          <t-tag variant="light">{{ clock }}</t-tag>
        </div>
        <h1>{{ world.username ? `${world.username}，欢迎回到小镇` : '欢迎来到 MarketEra 小镇' }}</h1>
        <p>先去工坊备料，还是到集市看看粮价？今天的小镇由你慢慢经营。</p>
        <div class="hero-actions">
          <RouteButton theme="primary" variant="base" to="/production">去工坊</RouteButton>
          <RouteButton to="/market">逛集市</RouteButton>
        </div>
      </div>
      <svg class="town-art" viewBox="0 0 480 300" aria-hidden="true" focusable="false">
        <circle class="town-sun" cx="358" cy="72" r="44" />
        <path class="town-cloud" d="M66 81h116m-97-15h58m205 60h84" />
        <path class="town-hill" d="M0 213q83-87 172-55t156 3q82-41 152-7v146H0Z" />
        <path class="town-meadow" d="M0 252q93-76 195-28t285-29v105H0Z" />
        <path class="town-road" d="M278 203q66 5 69 36t108 61h-85q-80-31-68-57t-45-36Z" />
        <g class="town-field">
          <path d="M0 282q98-67 200-34M20 305q92-64 176-44m-108 41q52-29 113-27" />
          <path d="M52 231v-27m0 14-9-8m9 2 9-9m-29 35v-23m0 15-8-7m8 2 8-8" />
        </g>
        <path class="town-wall" d="M95 147h139v80H95zm233 37h98v39h-98z" />
        <path class="town-roof" d="m81 152 84-68 84 68Zm246 27 16-27h68l16 27Z" />
        <path class="town-roof" d="M183 227v-41a18 18 0 0 1 36 0v41zm146-38h96v-7h-96z" />
        <path class="town-window" d="M114 168h42v33h-42zm225 22h76v14h-76z" />
        <path class="town-cloud" d="M135 170v29m-19-15h38" />
        <path class="town-tree" d="M266 224v-35m-24 0 24-49 24 49zm153 53v-20m-16 0 16-37 16 37z" />
        <path class="town-crate" d="M344 209h23v13h-23zm37 0h24v13h-24z" />
      </svg>
    </header>

    <section class="stats-grid">
      <article class="stat-card balance-card">
        <div class="stat-label">可用金币</div>
        <div class="stat-value"><span>{{ world.living ? money(world.living.availableCash) : '—' }}</span><small> G</small></div>
        <div class="stat-foot"><span>不含冻结金币</span></div>
      </article>
      <article class="stat-card">
        <div class="stat-label">资产估值</div>
        <div class="stat-value">{{ assetValue === null ? '—' : money(assetValue) }}<small> G</small></div>
        <div class="stat-foot"><span class="neutral">现金 + 持仓</span></div>
      </article>
    </section>

    <div class="content-grid home-grid">
      <section class="panel production-panel">
        <div class="panel-heading">
          <h2>工坊近况</h2>
          <t-tag v-if="world.living?.job" theme="success" variant="light">生产中</t-tag>
        </div>
        <div v-if="world.living?.job" class="active-job">
          <div class="job-emoji">{{ itemEmoji(world.living.job.item) }}</div>
          <div class="job-main">
            <div class="job-title"><b>{{ itemName(world.living.job.item) }}</b><span>进行中</span></div>
            <div class="job-meta"><span>当前任务预计剩余</span><b>{{ remainingSeconds === null ? '—' : `${remainingSeconds} 秒` }}</b></div>
          </div>
        </div>
        <t-empty v-else class="empty-state" :description="world.living ? '队列暂时空闲' : world.username ? '暂无生产数据' : '登录后查看生产队列'" />
        <div class="job-footer">
          <div class="slot-info">
            <span>等待批次</span><b>{{ world.living ? `${queuedBatches} / ${maxWaitingBatches}` : '—' }}</b>
          </div>
          <RouteButton to="/production">管理队列</RouteButton>
        </div>
      </section>

      <section class="panel market-panel">
        <div class="panel-heading">
          <h2>集市行情</h2>
          <t-tag variant="light">{{ marketPhase }}</t-tag>
        </div>
        <div class="market-feature">
          <div>
            <span class="commodity-icon grain">🌾</span>
            <div><b>粮食</b><small>主市场 · 金币/件</small></div>
          </div>
          <div class="price-block"><strong>{{ grain ? money(grain.price) : '—' }}</strong><span>较昨收 {{ grainChange }}</span></div>
        </div>
        <svg v-if="chartPoints" class="spark-chart" viewBox="0 0 460 92" preserveAspectRatio="none" aria-label="粮食日内价格走势">
          <polyline :points="chartPoints" fill="none" stroke="var(--td-brand-color)" stroke-width="3" />
        </svg>
        <div v-if="chartPoints" class="chart-labels"><span>00:00</span><span>23:00</span></div>
        <p v-else class="muted">暂无足够的日内行情</p>
        <t-alert v-if="world.chartError" theme="error" :message="`走势更新失败：${world.chartError}`" role="alert" />
        <RouteButton variant="text" theme="primary" to="/market">查看行情</RouteButton>
      </section>
    </div>

    <div class="content-grid bottom-grid">
      <section class="panel goals-panel">
        <div class="panel-heading">
          <h2>小镇远景</h2>
          <t-tag variant="light">暂未开放</t-tag>
        </div>
        <div class="goal-main">
          <div><b>打造自己的工作室</b><small>为日常经营准备一个空间</small></div>
        </div>
      </section>
    </div>

    <footer class="page-footer">
      <span>MarketEra</span><span>一个自由发展的虚拟经济与生活世界</span><span>Web UI · v0.1</span>
    </footer>
  </section>
</template>

<style scoped>
.town-home {
  --town-pigment: var(--td-brand-color);
  --town-paper: color-mix(in srgb, var(--td-warning-color) 12%, var(--td-bg-color-container));
  --town-ink: color-mix(in srgb, var(--td-brand-color) 25%, var(--td-text-color-primary));
}

.town-banner {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  align-items: center;
  overflow: hidden;
  padding: 0;
  border: 1px solid var(--td-border-level-1-color);
  border-radius: var(--td-radius-large);
  background: var(--town-paper);
}

.hero-content {
  align-content: center;
  padding: var(--app-gutter);
}

.town-stamps { display: flex; flex-wrap: wrap; gap: var(--td-comp-margin-s); }
.hero-content h1 { max-inline-size: 15ch; color: var(--town-ink); line-height: 1.2; }
.hero-content p { max-inline-size: 24em; }
.town-art { display: block; inline-size: 100%; align-self: end; }
.town-sun { fill: color-mix(in srgb, var(--td-warning-color) 65%, var(--town-paper)); }
.town-cloud { fill: none; stroke: var(--td-text-color-anti); stroke-width: 3; stroke-linecap: round; opacity: 0.75; }
.town-hill { fill: color-mix(in srgb, var(--td-success-color) 45%, var(--town-paper)); }
.town-meadow { fill: color-mix(in srgb, var(--td-success-color) 68%, var(--town-paper)); }
.town-road { fill: var(--town-paper); }
.town-field { fill: none; stroke: var(--td-warning-color); stroke-width: 4; stroke-linecap: round; }
.town-wall { fill: var(--td-brand-color-light); }
.town-roof { fill: var(--town-pigment); }
.town-window { fill: color-mix(in srgb, var(--town-ink) 70%, var(--town-paper)); }
.town-tree { fill: var(--td-success-color-active); stroke: var(--td-success-color-active); stroke-width: 4; }
.town-crate { fill: var(--td-warning-color); }

.stat-card, .home-grid .panel, .goals-panel { border-radius: var(--td-radius-large); }
.balance-card { background: var(--td-brand-color-light); }
.home-grid .panel-heading h2, .goals-panel .panel-heading h2 { color: var(--town-ink); }
.goals-panel { background: var(--td-bg-color-secondarycontainer); }

@media (max-width: 680px) {
  .town-banner { grid-template-columns: minmax(0, 1fr); }
  .town-art { max-block-size: 11rem; }
}
</style>
