<script lang="ts">
import { computed, onMounted, onUnmounted, ref } from "vue";

// Share one clock across all visible posts and comments.
const now = ref(Date.now());
let subscribers = 0;
let timer: number;
const long = new Intl.RelativeTimeFormat("en");
const short = new Intl.RelativeTimeFormat("en", { style: "short" });
const absolute = new Intl.DateTimeFormat("en", { dateStyle: "long", timeStyle: "short" });
</script>

<script setup lang="ts">
import { RouterLink } from "vue-router";

const props = defineProps<{ datetime: string; short?: boolean; postId?: number }>();
const published = computed(() => new Date(props.datetime));
const label = computed(() => {
  const format = props.short ? short : long;
  const minutes = Math.floor((now.value - published.value.getTime()) / 60_000);
  if (minutes < 1) return "Just now";
  if (minutes < 60) return format.format(-minutes, "minute");
  if (minutes < 1440) return format.format(-Math.floor(minutes / 60), "hour");
  const days = Math.floor(minutes / 1440);
  if (days < 7) return format.format(-days, "day");
  if (days < 30) return format.format(-Math.floor(days / 7), "week");
  if (days < 365) return format.format(-Math.min(11, Math.floor(days / 30)), "month");
  return format.format(-Math.floor(days / 365), "year");
});

onMounted(() => {
  if (++subscribers === 1) {
    now.value = Date.now();
    timer = window.setInterval(() => (now.value = Date.now()), 60_000);
  }
});
onUnmounted(() => {
  if (--subscribers === 0) window.clearInterval(timer);
});
</script>

<template>
  <!-- Keep the exact date hoverable above the stretched link without adding a tab stop. -->
  <RouterLink v-if="postId" :to="{ name: 'post', params: { id: postId } }" tabindex="-1">
    <time :datetime="datetime" :title="absolute.format(published)">{{ label }}</time>
  </RouterLink>
  <time v-else :datetime="datetime" :title="absolute.format(published)">{{ label }}</time>
</template>

<style scoped>
a {
  position: relative;
  z-index: 1;
  flex-shrink: 0;
  color: inherit;
  text-decoration: none;
}
</style>
