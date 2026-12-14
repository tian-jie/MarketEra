<script setup lang="ts">
import { MessagePlugin } from 'tdesign-vue-next'
</script>

<template>
  <section class="page placeholder-page">
    <div class="placeholder-card">
      <div class="placeholder-illustration">↗</div>
      <div class="eyebrow">PLAYER-DRIVEN ECONOMY</div>
      <h1>交易市场</h1>
      <p>真实玩家参与的商品交易、价格发现与市场行情。</p>
      <div class="placeholder-stats">
        <span>主市场 <b>休市中</b></span>
        <span>下一次开市 <b>06:00</b></span>
      </div>
      <button class="button button-primary" @click="MessagePlugin.info('交易市场交互将在下一版原型中补充')">
        进入交易市场
      </button>
      <small>当前原型重点展示主页与生产中心。</small>
    </div>
  </section>
</template>
