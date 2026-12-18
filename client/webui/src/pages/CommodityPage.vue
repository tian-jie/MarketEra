<script setup lang="ts">
import { computed } from 'vue'
import { useRoute } from 'vue-router'
import { depthRows, quoteFor } from '../../../minigame/assets/scripts/view'
import MarketCharts from '@/components/MarketCharts.vue'
import OrderForm from '@/components/OrderForm.vue'
import RouteButton from '@/components/RouteButton.vue'
import { itemName, marketPhase, money, refreshMarket, world } from '@/store/world'

const route = useRoute()
const category = computed(() => String(route.params.category))
const sale = computed(() => route.name === 'portfolio-sale')
const quote = computed(() => quoteFor(world.market, category.value))
const displayPrice = (price: number | null) => price === null ? '—' : `${money(price)} G`
const sides = ['buy', 'sell'] as const
</script>

<template>
  <section class="page market-page" :class="{ 'sale-page': sale }">
    <header class="trade-heading">
      <div>
        <RouterLink class="text-link" :to="{ name: sale ? 'assets' : 'market' }">← {{ sale ? '返回我的持仓' : '返回市场' }}</RouterLink>
        <h1>{{ itemName(category) }}{{ sale ? ' · 限价卖出' : ' · 商品详情' }}</h1>
        <p class="muted">主市场 · {{ marketPhase }}</p>
      </div>
      <nav class="trade-actions" aria-label="商品操作">
        <RouteButton v-if="world.username && !sale" :to="{ name: 'orders' }">活动订单</RouteButton>
        <t-button variant="outline" @click="refreshMarket(true)">刷新行情</t-button>
      </nav>
    </header>
    <t-alert v-if="world.marketError" class="trade-error" theme="error" :message="`行情更新失败：${world.marketError}`" role="alert" />
    <p v-if="!quote" class="panel">
      {{ world.marketError ? '暂无可用行情。' : world.market ? '该商品暂无报价或已不在市场。' : '正在加载行情…' }}
    </p>
    <template v-else>
      <section class="panel trade-summary" aria-label="商品报价">
        <h2 v-if="sale">商品报价</h2>
        <div><small>最新价</small><strong>{{ displayPrice(quote.price) }}</strong></div>
        <div><small>参考昨收</small><b>{{ displayPrice(quote.previousClose) }}</b></div>
        <div><small>涨跌停区间</small><b>{{ displayPrice(quote.lowerLimit) }} – {{ displayPrice(quote.upperLimit) }}</b></div>
        <div><small>买一 / 卖一</small><b>{{ displayPrice(quote.bid) }} / {{ displayPrice(quote.ask) }}</b></div>
      </section>
      <div class="trade-detail-grid">
        <MarketCharts v-if="!sale" :key="category" :category="category" />
        <OrderForm :key="`${category}:${sale}:${world.username}`" :category="category" :sale="sale" />
      </div>
      <section v-if="!sale" class="panel" aria-labelledby="market-depth">
        <h2 id="market-depth">五档盘口</h2>
        <div class="trade-depth">
          <table v-for="side in sides" :key="side" class="trade-table">
            <caption>{{ side === 'buy' ? '买盘' : '卖盘' }}</caption>
            <thead><tr><th scope="col">档位</th><th scope="col">价格</th><th scope="col">数量</th></tr></thead>
            <tbody>
              <tr v-for="row in depthRows(quote, side)" :key="row.label">
                <th scope="row">{{ row.label }}</th><td>{{ row.price }}</td><td>{{ row.quantity }}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </section>
    </template>
  </section>
</template>
