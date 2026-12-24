<template><main class="not-found"><t-empty type="fail" title="页面不存在" description="该管理路由未定义。"><template #action><t-button @click="router.push('/rules/catalog')">返回管理首页</t-button></template></t-empty></main></template>
<script setup lang="ts">import { useRouter } from 'vue-router'; const router = useRouter()</script>
