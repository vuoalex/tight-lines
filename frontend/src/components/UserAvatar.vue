<script setup lang="ts">
import { CircleUserRound } from 'lucide-vue-next'

// Default placeholder until avatar uploads arrive.
// Decorative: the handle or display name is always shown next to it.
withDefaults(defineProps<{ size?: number }>(), { size: 48 })
</script>

<template>
  <span class="avatar" :style="{ width: `${size}px`, height: `${size}px` }" aria-hidden="true">
    <CircleUserRound :size="size" :stroke-width="1.5" />
  </span>
</template>

<style scoped>
.avatar {
  display: inline-flex;
  flex-shrink: 0;
  align-items: center;
  justify-content: center;
  color: var(--color-muted);
}
</style>
