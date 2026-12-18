<script setup lang="ts">
import RouteButton from '@/components/RouteButton.vue'
import { computed, watch } from 'vue'
import { tradePageSize } from '../../../minigame/assets/scripts/api'
import { formatAverageCost, formatGameHour, formatSignedMoney, formatSignedPercent, sideName } from '../../../minigame/assets/scripts/view'
import { assetValue, itemName, money, refreshAccount, refreshTrades, sellAvailable, world } from '@/store/world'

const inventory = computed(() => world.living?.inventory.filter(({ quantity }) => quantity > 0) ?? [])
const signedGold = (fen: number | null) => fen === null ? '—' : `${formatSignedMoney(fen)} G`
watch(() => world.username, (username) => { if (username) void refreshTrades() }, { immediate: true })
</script>

<template>
  <section class="page market-page">
    <header class="trade-heading">
      <div>
        <h1>资产与仓库</h1>
      </div>
      <RouteButton :to="{ name: 'market' }">前往市场</RouteButton>
    </header>
    <div class="panel trade-summary" aria-label="资产概览">
      <div><small>可用金币</small><strong>{{ world.living ? `${money(world.living.availableCash)} G` : '—' }}</strong></div>
      <div><small>资产估值</small><strong>{{ assetValue === null ? '—' : `${money(assetValue)} G` }}</strong></div>
    </div>
    <div class="panel">
      <t-empty v-if="!world.living" class="empty-state" :description="world.username ? '暂无仓库数据' : '登录后查看仓库'" />
      <template v-else>
        <h2>商品库存</h2>
        <p v-if="!inventory.length">暂无库存</p>
        <div v-for="stock in inventory" :key="stock.item" class="inventory-row">
          <b>{{ itemName(stock.item) }}</b>
          <span>{{ stock.quantity }} 件 · 可用 {{ stock.availableQuantity }} 件</span>
        </div>
        <h2>独立耐久物品</h2>
        <p v-if="!world.living.assets.length">暂无独立耐久物品</p>
        <div v-for="asset in world.living.assets" :key="asset.id" class="inventory-row">
          <b>{{ itemName(asset.item) }} #{{ asset.id }}</b>
          <span>{{ asset.remainingHours }} / {{ asset.designHours }} 小时耐久</span>
        </div>
      </template>
    </div>
    <template v-if="world.username">
      <section class="panel" aria-labelledby="holdings-heading">
        <header class="trade-heading">
          <h2 id="holdings-heading">我的持仓</h2>
          <t-button variant="outline" :disabled="world.busy" @click="refreshAccount">刷新持仓</t-button>
        </header>
        <t-alert v-if="world.portfolioError" theme="error" :message="`持仓更新失败：${world.portfolioError}`" role="alert" />
        <t-empty v-if="!world.portfolio?.holdings.length" class="empty-state"
          :description="world.portfolio ? '暂无市场持仓。' : world.portfolioError ? '暂无可用持仓。' : '正在加载持仓…'" />
        <div v-else class="trade-list">
          <article v-for="holding in world.portfolio.holdings" :key="holding.category" class="trade-row">
            <div>
              <b>{{ itemName(holding.category) }} · {{ holding.quantity }} 件</b>
              <small>可卖 {{ sellAvailable(holding.category) ?? '—' }} 件 · 市值 {{ money(holding.marketValue) }} G</small>
              <small>平均成本 {{ formatAverageCost(holding.averageCost) }} · 未实现盈亏
                {{ signedGold(holding.unrealizedPnl) }}（{{ formatSignedPercent(holding.unrealizedPnlPercent) }}）</small>
            </div>
            <RouteButton v-if="!world.busy && sellAvailable(holding.category)" theme="primary"
              :to="{ name: 'portfolio-sale', params: { category: holding.category } }">卖出</RouteButton>
            <t-button v-else variant="outline" disabled>卖出</t-button>
          </article>
        </div>
      </section>
      <section class="panel" aria-labelledby="trades-heading">
        <header class="trade-heading">
          <h2 id="trades-heading">成交记录</h2>
          <t-button variant="outline" :disabled="world.tradesBusy || world.busy" @click="refreshTrades()">刷新成交</t-button>
        </header>
        <t-alert v-if="world.tradesError" theme="error" :message="`成交记录更新失败：${world.tradesError}`" role="alert" />
        <p v-if="world.tradesBusy" role="status">正在加载成交记录…</p>
        <t-empty v-else-if="world.trades && !world.trades.trades.length" class="empty-state" description="暂无成交记录。" />
        <div v-if="world.trades" class="trade-list">
          <article v-for="(trade, index) in world.trades.trades" :key="`${world.tradesOffset}:${index}`" class="trade-row">
            <div>
              <b>{{ sideName[trade.side] }} {{ itemName(trade.category) }} · {{ trade.quantity }} 件</b>
              <small>{{ formatGameHour(trade.hour) }} · 单价 {{ money(trade.price) }} G</small>
              <small>成交额 {{ money(trade.total) }} G · 手续费 {{ trade.fee === null ? '—' : `${money(trade.fee)} G` }}</small>
              <small v-if="trade.side === 'sell'">已实现盈亏 {{ signedGold(trade.realizedPnl) }}</small>
            </div>
          </article>
          <div class="trade-actions">
            <t-button variant="outline" :disabled="world.tradesBusy || world.busy || !world.tradesOffset"
              @click="refreshTrades(Math.max(0, world.tradesOffset - tradePageSize))">上一页</t-button>
            <span v-if="world.trades.trades.length">第 {{ world.tradesOffset + 1 }}–{{ world.tradesOffset + world.trades.trades.length }} 笔</span>
            <t-button variant="outline" :disabled="world.tradesBusy || world.busy || world.trades.nextOffset === null"
              @click="world.trades.nextOffset !== null && refreshTrades(world.trades.nextOffset)">下一页</t-button>
          </div>
        </div>
      </section>
    </template>
  </section>
</template>
