<script setup lang="ts">
import { onMounted, useTemplateRef } from "vue";

defineProps<{ action: "Block" | "Unfriend"; handle: string }>();
const emit = defineEmits<{ confirm: []; cancel: [] }>();
const dialog = useTemplateRef("dialog");

onMounted(() => dialog.value?.showModal());

function onClose() {
  if (dialog.value?.returnValue === "confirm") emit("confirm");
  else emit("cancel");
}
</script>

<template>
  <dialog
    ref="dialog"
    aria-labelledby="confirm-title"
    aria-describedby="confirm-detail"
    @close="onClose"
  >
    <h2 id="confirm-title">{{ action }} @{{ handle }}?</h2>
    <p id="confirm-detail" v-if="action === 'Block'">
      Blocking removes follows in both directions, friend requests and friendships. Unblocking won’t
      restore them.
    </p>
    <p id="confirm-detail" v-else>
      You’ll lose access to each other’s friends-only posts. Any follows will stay in place.
    </p>
    <form method="dialog" class="social-actions">
      <button class="button button--ghost" value="cancel" autofocus>Cancel</button>
      <button class="button button--danger" value="confirm">{{ action }}</button>
    </form>
  </dialog>
</template>

<style scoped>
dialog {
  width: min(25rem, 90vw);
  border: 0;
  border-radius: 0.5rem;
  padding: 1.5rem;
  color: var(--color-text);
  overflow-wrap: anywhere;
}

dialog::backdrop {
  background: rgb(20 30 40 / 45%);
}

h2 {
  margin: 0;
  font-size: 1.25rem;
}

form {
  justify-content: flex-end;
}
</style>
