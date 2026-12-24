<template>
  <main class="login-page">
    <t-card class="login-card" title="管理员登录" subtitle="使用独立的经济管理凭据">
      <t-alert v-if="error" theme="error" :message="error" class="page-alert" />
      <t-form :data="form" label-align="top" @submit="submit">
        <t-form-item label="用户名" name="username"><t-input v-model="form.username" autocomplete="username" autofocus /></t-form-item>
        <t-form-item label="密码" name="password"><t-input v-model="form.password" type="password" autocomplete="current-password" @enter="submit" /></t-form-item>
        <t-button type="submit" theme="primary" block :loading="busy">登录</t-button>
      </t-form>
    </t-card>
  </main>
</template>
<script setup lang="ts">
import { reactive, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { AdminApiError, api } from '../api'
import { session } from '../session'

const form = reactive({ username: '', password: '' })
const busy = ref(false)
const error = ref('')
const route = useRoute()
const router = useRouter()
async function submit() {
  busy.value = true
  error.value = ''
  try {
    const result = await api.login(form.username, form.password)
    session.username = result.username
    await router.replace(typeof route.query.next === 'string' ? route.query.next : '/rules/catalog')
  } catch (cause) {
    error.value = cause instanceof AdminApiError && cause.status === 401 ? '用户名或密码错误。' : '登录失败，请稍后重试。'
  } finally { busy.value = false }
}
</script>
