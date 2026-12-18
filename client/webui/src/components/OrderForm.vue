<script setup lang="ts">
import { computed, ref } from 'vue'
import type { OrderTerms, Side } from '../../../minigame/assets/scripts/api'
import { errorMessage, orderStatusName, parseLimitPrice, parseQuantity, quoteFor, sideName } from '../../../minigame/assets/scripts/view'
import { itemName, money, orderValidation, placeOrder, sellAvailable, world } from '@/store/world'

const props = defineProps<{ category: string; sale: boolean }>()
const side = ref<Side>(props.sale ? 'sell' : 'buy')
const price = ref('')
const quantity = ref('')
const review = ref<OrderTerms | null>(null)
const inputError = ref('')
const submitted = ref(false)
const available = computed(() => sellAvailable(props.category))
const blocked = computed(() => world.busy || !!world.marketError || (side.value === 'sell' && !available.value))

function edit() {
  review.value = null
  inputError.value = ''
  submitted.value = false
}

function reviewOrder() {
  edit()
  const limitPrice = parseLimitPrice(price.value)
  const count = parseQuantity(quantity.value)
  if (limitPrice === undefined || count === undefined) {
    inputError.value = errorMessage('invalid_input')
    return
  }
  const terms = { category: props.category, side: side.value, limitPrice, quantity: count }
  const error = orderValidation(terms)
  if (error) inputError.value = errorMessage(error)
  else review.value = terms
}

async function confirm() {
  const terms = review.value
  if (!terms || world.busy) return
  review.value = null
  submitted.value = true
  await placeOrder(terms)
  if (world.lastOrder) {
    price.value = ''
    quantity.value = ''
  }
}

async function submitAtLimit(targetSide: Side) {
  edit()
  const count = parseQuantity(quantity.value)
  if (count === undefined) {
    inputError.value = errorMessage('invalid_input')
    return
  }
  const quote = quoteFor(world.market, props.category)
  if (!quote || world.marketError) {
    inputError.value = errorMessage('market_unavailable')
    return
  }
  const limitPrice = targetSide === 'buy' ? quote.upperLimit : quote.lowerLimit
  price.value = (limitPrice / 100).toFixed(2)
  const terms = { category: props.category, side: targetSide, limitPrice, quantity: count }
  const error = orderValidation(terms)
  if (error) {
    inputError.value = errorMessage(error)
    return
  }
  submitted.value = true
  await placeOrder(terms)
  if (world.lastOrder) {
    price.value = ''
    quantity.value = ''
  }
}
</script>

<template>
  <section class="panel trade-ticket" aria-labelledby="order-heading">
    <h2 id="order-heading">{{ sale ? '限价卖单' : '限价委托' }}</h2>
    <t-empty v-if="!world.username" class="empty-state" description="登录后可提交限价单。" />
    <template v-else>
      <form class="trade-form" @submit.prevent="reviewOrder">
        <label v-if="!sale">方向
          <select v-model="side" class="field-input" :disabled="world.busy" @change="edit">
            <option value="buy">买入</option><option value="sell">卖出</option>
          </select>
        </label>
        <p class="muted">
          <template v-if="side === 'sell'">可卖数量：{{ available === null ? '—' : `${available} 件` }}</template>
          <template v-else>可用金币：{{ world.portfolio && !world.portfolioError ? `${money(world.portfolio.availableCash)} G` : '—' }}</template>
        </p>
        <t-alert v-if="side === 'sell' && available === null" theme="warning" message="暂无可用持仓数据，请刷新后再试。" role="status" />
        <label>限价（金币）
          <input v-model="price" class="field-input" inputmode="decimal" :disabled="world.busy" required @input="edit">
        </label>
        <label>数量（件）
          <input v-model="quantity" class="field-input" inputmode="numeric" :disabled="world.busy" required @input="edit">
        </label>
        <div class="trade-actions">
          <t-button v-if="side === 'buy'" type="button" variant="outline" :disabled="blocked || !!review" @click="submitAtLimit('buy')">以涨停价买入</t-button>
          <t-button v-else type="button" variant="outline" :disabled="blocked || !!review" @click="submitAtLimit('sell')">以跌停价卖出</t-button>
          <t-button type="submit" theme="primary" :variant="review ? 'outline' : 'base'" :disabled="blocked || !!review">核对订单</t-button>
        </div>
      </form>
      <section v-if="review" class="trade-review" aria-label="待确认订单">
        <h3>请核对委托</h3>
        <p>确认{{ sideName[review.side] }} {{ itemName(review.category) }} {{ review.quantity }} 件，限价 {{ money(review.limitPrice) }} G / 件。</p>
        <div class="trade-actions">
          <t-button theme="primary" :disabled="world.busy" @click="confirm">确认下单</t-button>
          <t-button variant="outline" @click="edit">返回修改</t-button>
        </div>
      </section>
      <t-alert v-if="inputError || (submitted && world.orderError)" theme="error" role="alert" :message="inputError || world.orderError" />
      <t-alert v-if="submitted && world.lastOrder" theme="info" role="status"
        :message="`订单 #${world.lastOrder.id}：${orderStatusName[world.lastOrder.status]}，未成交 ${world.lastOrder.remaining} 件。`" />
      <p class="muted">闭市委托为预约单；提交不代表成交。</p>
    </template>
  </section>
</template>
