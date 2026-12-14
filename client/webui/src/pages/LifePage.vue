<script setup lang="ts">
import { MessagePlugin } from 'tdesign-vue-next'
</script>

<template>
  <section class="page placeholder-page">
    <div class="placeholder-card">
      <div class="placeholder-illustration">♡</div>
      <div class="eyebrow">LIFE QUALITY</div>
      <h1>我的生活</h1>
      <p>生活水平不只由财富决定，也来自舒适、关系、成长与创造。</p>
      <div class="life-placeholder-grid">
        <span>⌂<b>居住</b><small>温馨小屋</small></span>
        <span>♨<b>饮食</b><small>基础保障</small></span>
        <span>✧<b>成长</b><small>专业制造</small></span>
        <span>♡<b>关系</b><small>自由探索</small></span>
      </div>
      <button class="button button-primary" @click="MessagePlugin.info('生活成长系统将在后续原型中补充')">
        查看生活档案
      </button>
    </div>
  </section>
</template>
