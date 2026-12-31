<script setup lang="ts">
import { onMounted, provide, useTemplateRef } from "vue";
import { X } from "lucide-vue-next";
import PostView from "@/views/PostView.vue";
import { focusComments } from "@/router/focusPageHeading";
import { openPostKey } from "./PostLink.vue";

defineProps<{ id: number; comments: boolean }>();
defineEmits<{ close: [] }>();
const dialog = useTemplateRef("dialog");
onMounted(() => dialog.value?.showModal());
provide(openPostKey, () => focusComments());
</script>

<template>
  <dialog
    class="post-dialog"
    ref="dialog"
    aria-labelledby="post-title"
    @close="$emit('close')"
    @click.self="dialog?.close()"
  >
    <header>
      <h2 id="post-title">Catch details</h2>
      <button type="button" aria-label="Close post" autofocus @click="dialog?.close()">
        <X :size="22" aria-hidden="true" />
      </button>
    </header>
    <div class="content">
      <PostView :post-id="id" :comments="comments" @deleted="dialog?.close()" />
    </div>
  </dialog>
</template>

<style scoped>
:global(html:has(dialog.post-dialog[open])) {
  overflow: hidden;
}
dialog {
  width: min(var(--reading-width), 100% - 1.5rem);
  max-width: none;
  max-height: 92dvh;
  padding: 0;
  border: 0;
  border-radius: var(--radius);
  background: var(--color-surface);
  color: inherit;
  box-shadow: 0 1rem 4rem rgb(0 30 25 / 25%);
}
dialog[open] {
  display: flex;
  flex-direction: column;
}
dialog::backdrop {
  background: rgb(9 30 28 / 62%);
}
header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 0.5rem var(--gutter);
  border-bottom: 1px solid var(--color-divider);
}
h2 {
  margin: 0;
  font-size: 1.125rem;
}
button {
  display: grid;
  place-items: center;
  width: 2.75rem;
  height: 2.75rem;
  border: none;
  border-radius: 50%;
  color: var(--color-accent);
  background: var(--color-sage);
  cursor: pointer;
}
button:hover {
  background: var(--color-divider);
}
.content {
  overflow: auto;
  overscroll-behavior: contain;
}
.content .post {
  border: none;
}
.content :deep(.post-photo) {
  max-height: 55dvh;
  object-fit: contain;
}
</style>
