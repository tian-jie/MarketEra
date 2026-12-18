<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import type { MarketChart } from '../../../minigame/assets/scripts/api'
import {
  dailyCandleChange, dailyCandleSelection, dailyChart, formatHourOfDay, formatSignedPercent,
  formatTurnoverScale, intradayChart, percentScale, turnoverLabels, type ChartTab,
} from '../../../minigame/assets/scripts/view'
import { describeError, money, readMarketChart, world } from '@/store/world'

const props = defineProps<{ category: string }>()
const chart = ref<MarketChart | null>(null)
const chartError = ref('')
const tab = ref<ChartTab>('daily')
const selectedDay = ref<number>()
const hoveredDay = ref<number>()
const day = computed(() => Math.floor((world.market?.hour ?? 0) / 24))

watch(() => world.market, async (_, __, onCleanup) => {
  let current = true
  onCleanup(() => { current = false })
  if (chart.value && chart.value.day < day.value) chart.value = null
  try {
    const data = await readMarketChart(props.category)
    if (!current) return
    if (data.day < day.value) {
      chartError.value = '暂未取得当前游戏日的图表。'
      return
    }
    chart.value = data
    chartError.value = ''
  } catch (error) {
    if (current) chartError.value = describeError(error)
  }
}, { immediate: true })

const daily = computed(() => tab.value === 'daily' ? dailyChart(chart.value?.candles ?? []) : null)
const intraday = computed(() => tab.value === 'intraday' && chart.value
  ? intradayChart(chart.value.intraday, chart.value.previousClose) : null)
const plot = computed(() => daily.value ?? intraday.value)
const selected = computed(() => dailyCandleSelection(chart.value?.candles ?? [], selectedDay.value))
const change = computed(() => chart.value && selected.value
  ? dailyCandleChange(selected.value.candle, chart.value.day, chart.value.previousClose) : null)
const reference = computed(() => tab.value === 'daily' ? change.value?.previousClose : chart.value?.previousClose)
const percentTicks = computed(() => plot.value && reference.value && reference.value > 0
  ? percentScale(plot.value.min, plot.value.max, reference.value) : [])
const labels = computed(() => turnoverLabels(tab.value === 'daily' ? selected.value?.candle.turnover : chart.value?.turnover))
const hoveredCandle = computed(() => chart.value?.candles.find((candle) => candle.day === hoveredDay.value))
const hoveredChangePercent = computed(() => chart.value && hoveredCandle.value
  ? dailyCandleChange(hoveredCandle.value, chart.value.day, chart.value.previousClose).percent : null)
const hoveredTurnoverLabels = computed(() => turnoverLabels(hoveredCandle.value?.turnover))
const hoverCandle = (index: number) => { hoveredDay.value = chart.value?.candles[index]?.day }
const clearHover = () => { hoveredDay.value = undefined }
watch(tab, clearHover)
const x = (fraction: number) => 400 * fraction
const priceY = (fraction: number) => 114 - 108 * fraction
const turnoverY = (fraction: number) => 60 - 56 * fraction
</script>

<template>
  <section class="panel trade-chart" aria-labelledby="market-chart">
    <header class="trade-heading">
      <h2 id="market-chart">价格走势</h2>
      <div class="trade-actions" aria-label="图表类型">
        <t-button :theme="tab === 'daily' ? 'primary' : 'default'" variant="outline" :aria-pressed="tab === 'daily'" @click="tab = 'daily'">日 K</t-button>
        <t-button :theme="tab === 'intraday' ? 'primary' : 'default'" variant="outline" :aria-pressed="tab === 'intraday'" @click="tab = 'intraday'">当日分时</t-button>
      </div>
    </header>
    <t-alert v-if="chartError" theme="error" :message="`走势更新失败：${chartError}`" role="alert" />
    <p v-else-if="!chart" class="muted">正在加载走势…</p>
    <p v-else-if="!plot" class="muted">{{ tab === 'daily' ? '暂无日 K 成交数据。' : '暂无当日分时数据。' }}</p>
    <template v-if="plot">
      <div v-if="daily && selected" class="trade-actions">
        <t-button variant="outline" :disabled="selected.previousDay === undefined" @click="selectedDay = selected.previousDay">前一根</t-button>
        <b>第 {{ selected.candle.day + 1 }} 天 · {{ formatSignedPercent(change?.percent ?? null) }}</b>
        <t-button variant="outline" :disabled="selected.nextDay === undefined" @click="selectedDay = selected.nextDay">后一根</t-button>
      </div>
      <p v-if="daily && selected" class="muted">
        开 {{ money(selected.candle.open) }} · 高 {{ money(selected.candle.high) }} ·
        低 {{ money(selected.candle.low) }} · 收 {{ money(selected.candle.close) }} G
      </p>
      <p v-else-if="intraday" class="muted">
        {{ formatHourOfDay(intraday.latest.hour) }} · {{ money(intraday.latest.price) }} G · {{ formatSignedPercent(intraday.latestChangePercent) }}
      </p>
      <div class="trade-plot candle-price-plot">
        <div class="trade-axis">
          <span>{{ money(plot.max) }} G</span>
          <span v-if="plot.min !== plot.max">{{ money(plot.min) }} G</span>
        </div>
        <svg viewBox="0 0 400 120" preserveAspectRatio="none" role="img" :aria-label="daily ? '日 K 价格图' : '当日分时价格图'">
          <g v-if="daily">
            <g v-for="(bar, index) in daily.bars" :key="index" :class="`candle-${bar.direction}`"
              :opacity="(hoveredCandle ? chart?.candles[index]?.day === hoveredDay : index === selected?.index) ? 1 : 0.65"
              @mouseenter="hoverCandle(index)" @mouseleave="clearHover">
              <rect class="candle-hit-area" :x="x(bar.x - 0.5 / daily.slots)" :width="x(1 / daily.slots)" height="120" />
              <line :x1="x(bar.x)" :x2="x(bar.x)" :y1="priceY(bar.high)" :y2="priceY(bar.low)" />
              <rect :x="x(bar.x) - Math.min(7, 100 / daily.slots)" :width="Math.min(14, 200 / daily.slots)"
                :y="priceY(Math.max(bar.open, bar.close))" :height="Math.max(1.5, Math.abs(priceY(bar.open) - priceY(bar.close)))" />
            </g>
          </g>
          <g v-else-if="intraday" class="intraday-line">
            <line v-if="intraday.previousCloseY !== null" class="previous-close" x1="0" x2="400"
              :y1="priceY(intraday.previousCloseY)" :y2="priceY(intraday.previousCloseY)" />
            <g v-for="(point, index) in intraday.points" :key="index">
              <line v-if="point.joinsPrevious" :x1="x(intraday.points[index - 1].x)" :y1="priceY(intraday.points[index - 1].y)"
                :x2="x(point.x)" :y2="priceY(point.y)" />
              <circle :cx="x(point.x)" :cy="priceY(point.y)" r="2" />
            </g>
          </g>
        </svg>
        <div v-if="daily && hoveredCandle" class="candle-hover-tooltip" role="tooltip">
          <b>第 {{ hoveredCandle.day + 1 }} 天成交明细</b>
          <span>开 {{ money(hoveredCandle.open) }} G · 高 {{ money(hoveredCandle.high) }} G</span>
          <span>低 {{ money(hoveredCandle.low) }} G · 收 {{ money(hoveredCandle.close) }} G</span>
          <span>涨跌幅 {{ formatSignedPercent(hoveredChangePercent) }}</span>
          <span>成交量 {{ hoveredCandle.volume == null || !Number.isSafeInteger(hoveredCandle.volume) ? '—' : `${hoveredCandle.volume} 件` }}</span>
          <span>成交额（G）</span>
          <span class="legend-buy">{{ hoveredTurnoverLabels.buy }}</span>
          <span class="legend-sell">{{ hoveredTurnoverLabels.sell }}</span>
          <span class="legend-auction">{{ hoveredTurnoverLabels.auction }}</span>
        </div>
        <div class="trade-axis">
          <span v-for="tick in [...percentTicks].reverse()" :key="tick.y">{{ tick.label }}</span>
        </div>
      </div>
      <div class="trade-plot">
        <div class="trade-axis">
          <span v-if="plot.turnover.hasKnown">{{ formatTurnoverScale(plot.turnover.max) }} G</span>
          <span v-if="plot.turnover.max">0</span>
        </div>
        <svg v-if="plot.turnover.hasKnown" viewBox="0 0 400 64" preserveAspectRatio="none" role="img" aria-label="分项成交额柱图">
          <g v-for="(bar, index) in plot.turnover.bars" :key="index"
            @mouseenter="daily && hoverCandle(index)" @mouseleave="clearHover">
            <rect v-if="daily" class="candle-hit-area" :x="x(bar.x - 0.5 / daily.slots)"
              :width="x(1 / daily.slots)" height="64" />
            <rect v-for="segment in bar.segments ?? []" :key="segment.kind" :class="`turnover-${segment.kind}`"
              :x="x(bar.x - plot.turnover.width / 2)" :width="x(plot.turnover.width)"
              :y="turnoverY(segment.end)" :height="turnoverY(segment.start) - turnoverY(segment.end)" />
            <line v-if="bar.segments === null" class="previous-close" :x1="x(bar.x) - 3" :x2="x(bar.x) + 3" y1="60" y2="60" />
          </g>
        </svg>
        <p v-else class="muted">成交额数据不可用。</p>
      </div>
      <div class="trade-chart-time">
        <template v-if="daily"><span>第 {{ daily.first.day + 1 }} 天</span><span v-if="daily.latest !== daily.first">第 {{ daily.latest.day + 1 }} 天</span></template>
        <span v-for="tick in intraday?.ticks" :key="tick.hour" :style="{ left: `${tick.x * 100}%` }">{{ formatHourOfDay(tick.hour) }}</span>
      </div>
      <div class="trade-actions trade-legend"><span class="legend-buy">{{ labels.buy }}</span><span class="legend-sell">{{ labels.sell }}</span><span class="legend-auction">{{ labels.auction }}</span></div>
    </template>
  </section>
</template>
