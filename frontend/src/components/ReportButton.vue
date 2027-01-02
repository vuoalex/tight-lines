<script setup lang="ts">
import { ref } from "vue";
import { Flag } from "lucide-vue-next";
import { reportContent } from "@/api/moderation";
import ModerationDialog, { type ModerationAction } from "./ModerationDialog.vue";

const props = defineProps<{ postId: number; commentId?: number; handle: string }>();
const emit = defineEmits<{ done: [message: string] }>();
const open = ref(false);
const item = props.commentId ? "comment" : "post";
const action: ModerationAction = {
  title: `Report ${item} by @${props.handle}`,
  description:
    "Moderators will review your report. We won’t share your name or note with the author.",
  label: "Send report",
  reasons: "content",
  async submit(explanation, signal) {
    if (!explanation) throw new Error("A report needs a reason.");
    await reportContent(props.postId, props.commentId, explanation, signal);
  },
};

function finish(message: string) {
  open.value = false;
  emit("done", message);
}
</script>

<template>
  <button type="button" class="report" @click="open = true">
    <Flag :size="16" aria-hidden="true" /> Report {{ item }}
    <span class="visually-hidden">by @{{ handle }}</span>
  </button>
  <ModerationDialog
    v-if="open"
    :action="action"
    @cancel="open = false"
    @saved="finish('Report sent. Thank you.')"
    @stale="finish('This ' + item + ' is no longer available.')"
  />
</template>

<style scoped>
.report {
  display: inline-flex;
  align-items: center;
  gap: 0.375rem;
  min-height: 2rem;
  padding: 0;
  border: 0;
  background: transparent;
  color: var(--color-muted);
  font: inherit;
  font-size: 0.875rem;
  cursor: pointer;
}
.report:hover {
  text-decoration: underline;
}
</style>
