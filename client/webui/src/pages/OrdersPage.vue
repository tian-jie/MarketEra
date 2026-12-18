<script setup lang="ts">
import { watch } from 'vue'
import { formatGameHour, orderStatusName, sideName } from '../../../minigame/assets/scripts/view'
import { cancelOrder, itemName, money, refreshAccount, refreshMarket, world } from '@/store/world'

function refresh() {
  return Promise.all([refreshAccount(), refreshMarket(true)])
}

watch(() => world.username, () => { void refreshAccount() }, { immediate: true })
</script>

<template>
  <section class="page market-page">
    <header class="trade-heading">
      <div>
        <RouterLink class="text-link" :to="{ name: 'market' }">← 返回市场</RouterLink>
        <h1>活动订单</h1>
      </div>
      <t-button v-if="world.username" variant="outline" :disabled="world.busy" @click="refresh">刷新订单</t-button>
    </header>
    <section class="panel">
      <t-empty v-if="!world.username" class="empty-state" description="登录后查看活动订单。" />
      <template v-else>
        <t-alert v-if="world.ordersError" theme="error" :message="`活动订单更新失败：${world.ordersError}`" role="alert" />
        <t-alert v-if="world.orderError" theme="error" :message="world.orderError" role="alert" />
        <t-alert v-if="world.lastOrder?.status === 'cancelled'" theme="success"
          :message="`订单 #${world.lastOrder.id} 已取消未成交余量。`" role="status" />
        <t-empty v-if="!world.orders?.length" class="empty-state"
          :description="world.orders ? '暂无活动订单。' : world.ordersError ? '暂无可用订单。' : '正在加载订单…'" />
        <div v-else class="trade-list">
          <article v-for="order in world.orders" :key="order.id" class="trade-row">
            <div>
              <b>#{{ order.id }} · {{ sideName[order.side] }} {{ itemName(order.category) }}</b>
              <small>{{ formatGameHour(order.hour) }} · {{ orderStatusName[order.status] }}</small>
              <small>限价 {{ money(order.limitPrice) }} G · 未成交 {{ order.remaining }} / {{ order.quantity }} 件</small>
            </div>
            <t-button theme="danger" variant="outline" :aria-label="`撤销订单 #${order.id}`"
              :disabled="world.busy || !!world.ordersError || !!world.marketError || !world.market"
              @click="cancelOrder(order.id)">撤单</t-button>
          </article>
        </div>
      </template>
    </section>
  </section>
</template>
