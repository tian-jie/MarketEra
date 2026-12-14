<script setup lang="ts">
import { computed } from 'vue'
import { MessagePlugin } from 'tdesign-vue-next'
import { money, world } from '@/store/world'

const balanceText = computed(() => `${money(world.balance)} G`)
</script>

<template>
  <section class="page placeholder-page">
    <div class="placeholder-card">
      <div class="placeholder-illustration">▦</div>
      <div class="eyebrow">ASSETS & STORAGE</div>
      <h1>资产与仓库</h1>
      <p>管理金币、商品库存、耐久物品与长期资产。</p>
      <div class="asset-placeholder">
        <span>可用金币 <b>{{ balanceText }}</b></span>
        <span>商品种类 <b>5 类</b></span>
        <span>仓库使用 <b>38%</b></span>
      </div>
      <button class="button button-primary" @click="MessagePlugin.info('资产详情页将在后续原型中补充')">
        查看全部资产
      </button>
    </div>
  </section>
</template>
