<script setup lang="ts">
import { CircleUserRound } from "lucide-vue-next";
import { ref, watch } from "vue";

// Decorative: the handle or display name is always shown next to it.
const props = withDefaults(defineProps<{ size?: number; src?: string | null }>(), {
  size: 48,
  src: null,
});
const failed = ref(false);
watch(
  () => props.src,
  () => {
    failed.value = false;
  },
);
</script>

<template>
  <span class="avatar" :style="{ width: `${size}px`, height: `${size}px` }" aria-hidden="true">
    <img
      v-if="src && !failed"
      :key="src"
      :src="src"
      alt=""
      :width="size"
      :height="size"
      @error="failed = true"
    />
    <CircleUserRound v-else :size="size" :stroke-width="1.5" />
  </span>
</template>

<style scoped>
.avatar img {
  object-fit: cover;
  border-radius: 50%;
}

.avatar {
  display: inline-flex;
  flex-shrink: 0;
  align-items: center;
  justify-content: center;
  color: var(--color-muted);
  background: var(--color-sage);
  border-radius: 50%;
}
</style>
