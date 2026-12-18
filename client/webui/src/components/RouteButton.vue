<script setup lang="ts">
import type { RouteLocationRaw } from 'vue-router'
import type { TdButtonProps } from 'tdesign-vue-next'

defineProps<{
  to: RouteLocationRaw
  theme?: TdButtonProps['theme']
  variant?: TdButtonProps['variant']
}>()
</script>

<template>
  <RouterLink :to="to" custom v-slot="{ href, navigate }">
    <t-button tag="a" :href="href" :theme="theme" :variant="variant ?? 'outline'" @click="navigate">
      <slot />
    </t-button>
  </RouterLink>
</template>
