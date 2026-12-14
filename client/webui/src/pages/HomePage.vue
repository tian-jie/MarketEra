<script setup lang="ts">
import { computed, ref } from 'vue'
import { MessagePlugin } from 'tdesign-vue-next'
import { gameTime, jobProgress, jobRemainingSeconds, money, world } from '@/store/world'

const greetingName = 'A'
const assetValue = '6,380'
const lifePercent = 68
const levelPercent = 72

const now = ref(Date.now())
const balanceText = computed(() => money(world.balance))
const firstJob = computed(() => world.jobs[0] ?? null)
const jobPct = computed(() => (firstJob.value ? jobProgress(firstJob.value, now.value) : 0))
const jobRemaining = computed(() => {
  if (!firstJob.value) return ''
  const s = jobRemainingSeconds(firstJob.value, now.value)
  return s < 60 ? `剩余约 ${s} 秒` : `剩余约 ${Math.ceil(s / 60)} 分钟`
})
const jobFinishAt = computed(() => {
  if (!firstJob.value) return '—'
  return gameTime(now.value + jobRemainingSeconds(firstJob.value, now.value) * 1000).clock
})
const filledSlots = computed(() => Math.min(world.jobs.length, 5))
const clockLabel = computed(() => gameTime(now.value).text)

function explainClock(): void {
  MessagePlugin.info('世界时间按 1 游戏小时 = 1 现实分钟运行')
}
</script>

<template>
  <section class="page">
    <div class="welcome-row">
      <div>
        <div class="eyebrow">THURSDAY · DAY 49</div>
        <h1>早上好，{{ greetingName }} <span class="wave">✦</span></h1>
        <p class="muted">今天也为自己创造一点新的价值吧。</p>
      </div>
      <button class="date-pill" @click="explainClock"><span>◷</span> {{ clockLabel }}</button>
    </div>

    <section class="hero-card">
      <div class="hero-content">
        <div class="hero-kicker"><span class="sun-icon">☀</span> 你的经营旅程</div>
        <h2>让财富增长，<br /><em>让生活更丰盛。</em></h2>
        <p>从一份原料、一件商品开始，慢慢建立属于你的经济与生活。</p>
        <div class="hero-actions">
          <RouterLink class="button button-primary" to="/production">进入生产中心 <span>→</span></RouterLink>
          <RouterLink class="button button-ghost" to="/market">查看市场行情</RouterLink>
        </div>
      </div>
      <div class="hero-art" aria-hidden="true">
        <div class="art-sun"></div>
        <div class="art-orbit orbit-one"></div>
        <div class="art-orbit orbit-two"></div>
        <div class="art-hill hill-back"></div>
        <div class="art-hill hill-front"></div>
        <div class="art-house"><div class="house-roof"></div><div class="house-body"><span></span><i></i></div></div>
        <div class="art-tree tree-one">✦</div>
        <div class="art-tree tree-two">✦</div>
        <div class="art-label"><span>✧</span> YOUR WORLD</div>
      </div>
      <div class="hero-decoration">MARKETERA <span>✦</span></div>
    </section>

    <section class="stats-grid">
      <article class="stat-card balance-card">
        <div class="stat-top"><span class="stat-icon coin-icon">◉</span><span class="stat-label">可用金币</span><span class="stat-more">•••</span></div>
        <div class="stat-value"><span>{{ balanceText }}</span><small> G</small></div>
        <div class="stat-foot"><span class="positive">↗ 2.4%</span><span>较昨日</span></div>
      </article>
      <article class="stat-card">
        <div class="stat-top"><span class="stat-icon asset-icon">▤</span><span class="stat-label">资产估值</span><span class="stat-more">•••</span></div>
        <div class="stat-value">{{ assetValue }}<small> G</small></div>
        <div class="stat-foot"><span class="neutral">现金 + 持仓</span></div>
      </article>
      <article class="stat-card life-stat-card">
        <div class="stat-top"><span class="stat-icon life-icon">♡</span><span class="stat-label">生活品质</span><span class="tier-chip">舒适生活</span></div>
        <div class="life-stat-main">
          <strong>良好</strong>
          <div class="life-meter"><i :style="{ width: `${lifePercent}%` }"></i></div>
          <span>{{ lifePercent }}%</span>
        </div>
        <div class="stat-foot"><span>继续改善你的生活空间</span></div>
      </article>
      <article class="stat-card level-card">
        <div class="stat-top"><span class="stat-icon level-icon">✧</span><span class="stat-label">成长等级</span><span class="stat-more">•••</span></div>
        <div class="level-line"><b>Lv. 08</b><span>经营者</span></div>
        <div class="level-progress"><i :style="{ width: `${levelPercent}%` }"></i></div>
        <div class="stat-foot"><span>距离下一级还差 280 EXP</span></div>
      </article>
    </section>

    <div class="content-grid home-grid">
      <section class="panel production-panel">
        <div class="panel-heading">
          <div>
            <div class="eyebrow">WORKSHOP</div>
            <h3>正在进行 <span class="live-tag"><i></i> 生产中</span></h3>
          </div>
          <RouterLink class="text-link" to="/production">全部任务 <span>→</span></RouterLink>
        </div>
        <div v-if="firstJob" class="active-job">
          <div class="job-emoji">{{ firstJob.emoji }}</div>
          <div class="job-main">
            <div class="job-title"><b>{{ firstJob.name }}</b><span>×{{ firstJob.batches }} 批</span></div>
            <div class="progress-track"><i :style="{ width: `${jobPct}%` }"></i></div>
            <div class="job-meta"><span>预计完成 {{ jobFinishAt }}</span><b>{{ jobRemaining }}</b></div>
          </div>
          <div class="job-percent">{{ jobPct }}<span>%</span></div>
        </div>
        <div v-else class="empty-queue">
          <span>✧</span><b>队列暂时空闲</b><small>选择一个配方，开始新的生产计划。</small>
        </div>
        <div class="job-footer">
          <div class="slot-info">
            <span class="mini-avatar">⚒</span><span>生产队列</span><b>{{ world.jobs.length }} / 5</b>
            <span class="slot-dots">
              <i v-for="n in 5" :key="n" :class="{ filled: n <= filledSlots }"></i>
            </span>
          </div>
          <RouterLink class="small-button" to="/production">管理队列</RouterLink>
        </div>
      </section>

      <section class="panel market-panel">
        <div class="panel-heading">
          <div><div class="eyebrow">MARKET WATCH</div><h3>市场行情</h3></div>
          <span class="market-closed">休市中</span>
        </div>
        <div class="market-feature">
          <div>
            <span class="commodity-icon grain">🌾</span>
            <div><b>粮食</b><small>主市场 · 金币/件</small></div>
          </div>
          <div class="price-block"><strong>0.49</strong><span class="negative">↓ 1.2%</span></div>
        </div>
        <svg class="spark-chart" viewBox="0 0 460 92" preserveAspectRatio="none" aria-label="粮食价格走势示意图">
          <defs>
            <linearGradient id="chartFill" x1="0" x2="0" y1="0" y2="1">
              <stop offset="0" stop-color="#C66A4A" stop-opacity=".24" />
              <stop offset="1" stop-color="#C66A4A" stop-opacity="0" />
            </linearGradient>
          </defs>
          <path
            d="M0 63 C22 58 28 48 52 53 S91 39 112 49 S147 57 168 40 S205 42 224 33 S260 46 281 31 S316 25 337 37 S371 18 390 24 S430 10 460 15 L460 92 L0 92Z"
            fill="url(#chartFill)"
          />
          <path
            d="M0 63 C22 58 28 48 52 53 S91 39 112 49 S147 57 168 40 S205 42 224 33 S260 46 281 31 S316 25 337 37 S371 18 390 24 S430 10 460 15"
            fill="none"
            stroke="#B65A3C"
            stroke-width="3"
            stroke-linecap="round"
          />
        </svg>
        <div class="chart-labels"><span>昨日 08:00</span><span>12:00</span><span>16:00</span><span>22:00</span></div>
        <div class="market-bottom"><span>成交量 <b>12,840</b></span><RouterLink class="text-link" to="/market">查看行情 <span>→</span></RouterLink></div>
      </section>
    </div>

    <div class="content-grid bottom-grid">
      <section class="panel life-panel">
        <div class="panel-heading">
          <div><div class="eyebrow">YOUR LIFESTYLE</div><h3>生活品质</h3></div>
          <RouterLink class="text-link" to="/life">我的生活 <span>→</span></RouterLink>
        </div>
        <div class="life-cards">
          <div class="life-item">
            <span class="life-item-icon home-life">⌂</span>
            <div><b>居住环境</b><small>温馨小屋</small></div>
            <span class="life-level">良好</span>
          </div>
          <div class="life-item">
            <span class="life-item-icon food-life">♨</span>
            <div><b>饮食状态</b><small>基础保障</small></div>
            <span class="life-level">普通</span>
          </div>
          <div class="life-item">
            <span class="life-item-icon skill-life">✧</span>
            <div><b>专业成长</b><small>制造 · Lv. 4</small></div>
            <span class="life-level">成长中</span>
          </div>
        </div>
      </section>

      <section class="panel goals-panel">
        <div class="panel-heading">
          <div><div class="eyebrow">YOUR NEXT STEP</div><h3>近期目标</h3></div>
          <span class="goal-count">1 / 3</span>
        </div>
        <div class="goal-main">
          <span class="goal-symbol">⌂</span>
          <div><b>打造自己的工作室</b><small>为专业成长准备一个空间</small></div>
          <button class="circle-arrow" title="目标详情" @click="MessagePlugin.info('工作室目标详情：持续建设中')">↗</button>
        </div>
        <div class="goal-progress">
          <div class="progress-track"><i style="width: 42%"></i></div>
          <span>42%</span>
        </div>
        <div class="goal-foot"><span>还需准备木料与金币</span><span class="goal-reward">✦ 成就目标</span></div>
      </section>
    </div>

    <footer class="page-footer">
      <span>MarketEra</span><span>一个自由发展的虚拟经济与生活世界</span><span>Web UI · v0.1</span>
    </footer>
  </section>
</template>
