<script lang="ts">
import type { InjectionKey } from "vue";

export const openPostKey: InjectionKey<(id: number, comments: boolean) => void> =
  Symbol("openPost");
</script>

<script setup lang="ts">
import { computed, inject } from "vue";
import { RouterLink, useRouter } from "vue-router";

const props = defineProps<{ postId: number; comments?: boolean }>();
const router = useRouter();
const to = computed(() => ({
  name: "post",
  params: { id: props.postId },
  hash: props.comments ? "#comments" : "",
}));
const open = inject(openPostKey, null);

function activate(event: MouseEvent) {
  // Leave modified clicks and the link context menu to the browser.
  if (event.button || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
  event.preventDefault();
  open?.(props.postId, !!props.comments);
}
</script>

<template>
  <a v-if="open" :href="router.resolve(to).href" aria-haspopup="dialog" @click="activate">
    <slot />
  </a>
  <RouterLink v-else :to="to"><slot /></RouterLink>
</template>
