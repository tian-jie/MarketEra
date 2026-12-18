<script setup lang="ts">
import RouteButton from '@/components/RouteButton.vue'
import { formatSignedPercent } from '../../../minigame/assets/scripts/view'
import { itemEmoji, itemName, marketPhase, money, refreshMarket, world } from '@/store/world'
</script>

<template>
  <section class="page market-page">
    <header class="trade-heading">
      <div>
        <h1>交易市场</h1>
        <p class="muted">主市场 · {{ marketPhase }}</p>
      </div>
      <nav class="trade-actions" aria-label="市场操作">
        <RouteButton v-if="world.username" :to="{ name: 'orders' }">活动订单</RouteButton>
        <RouteButton v-if="world.username" :to="{ name: 'assets' }">我的持仓</RouteButton>
        <t-button variant="outline" @click="refreshMarket(true)">刷新行情</t-button>
      </nav>
    </header>
    <section class="panel" aria-label="商品行情">
      <h2>商品行情</h2>
      <t-alert v-if="world.marketError" theme="error" :message="`行情更新失败：${world.marketError}`" role="alert" />
      <t-empty v-if="!world.market?.quotes.length" class="empty-state"
        :description="world.market ? '暂无市场报价。' : world.marketError ? '暂无可用行情。' : '正在加载行情…'" />
      <div v-else class="trade-list">
        <RouterLink v-for="quote in world.market.quotes" :key="quote.category" class="trade-quote"
          :to="{ name: 'commodity', params: { category: quote.category } }">
          <span class="trade-product"><span aria-hidden="true">{{ itemEmoji(quote.category) }}</span><b>{{ itemName(quote.category) }}</b></span>
          <span><b>{{ money(quote.price) }} G</b><small>较昨收 {{ formatSignedPercent(quote.previousClose > 0
            ? (quote.price - quote.previousClose) * 100 / quote.previousClose : null) }}</small></span>
          <span aria-hidden="true">→</span>
        </RouterLink>
      </div>
    </section>
  </section>
</template>
