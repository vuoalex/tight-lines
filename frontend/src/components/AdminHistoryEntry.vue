<script setup lang="ts">
import { reverseAction, type HistoryEntry } from "@/api/admin";
import { reasonLabels } from "@/api/moderation";
import type { ModerationAction } from "./ModerationDialog.vue";

const props = defineProps<{ entry: HistoryEntry }>();
const emit = defineEmits<{ decide: [action: ModerationAction] }>();
const labels = {
  ApprovePhoto: "Approved photo",
  RejectPhoto: "Rejected photo",
  Dismiss: "Dismissed reports",
  Remove: "Removed content",
  Ban: "Banned author",
  Reopen: "Reopened reports",
  ReturnToReview: "Returned photo to review",
  Restore: "Restored content",
  Unban: "Unbanned author",
};
const reversals = {
  ReturnToReview: {
    label: "Return to review",
    description:
      "The post will be restricted to its temporary audience and any rejection feedback will be cleared.",
  },
  Restore: {
    label: "Restore",
    description: "Normal visibility rules will apply again. Resolved reports stay closed.",
  },
  Unban: {
    label: "Unban",
    description: "This member can log in again. Removed posts and comments stay hidden.",
  },
};

function reverse() {
  const { reversal, targetType, targetId } = props.entry;
  if (!reversal) return;
  const { label, description } = reversals[reversal];
  emit("decide", {
    title: `${label} · ${targetType} #${targetId}?`,
    label,
    description,
    submit: reverseAction(props.entry, reversal),
  });
}
</script>

<template>
  <h3 tabindex="-1">{{ labels[entry.kind] }} · {{ entry.targetType }} #{{ entry.targetId }}</h3>
  <p>
    @{{ entry.admin.handle }} ·
    <time :datetime="entry.createdAt">{{ new Date(entry.createdAt).toLocaleString() }}</time>
    · Action #{{ entry.id }}
    <span v-if="entry.reversesActionId"> · Reverses #{{ entry.reversesActionId }}</span>
  </p>
  <strong v-if="entry.reason">{{ reasonLabels[entry.reason] }}</strong>
  <p v-if="entry.note" class="note">{{ entry.note }}</p>
  <div v-if="entry.reversal && (entry.reversal !== 'ReturnToReview' || entry.version !== null)">
    <button class="button button--ghost" @click="reverse">
      {{ reversals[entry.reversal].label }}
    </button>
  </div>
</template>

<style scoped>
.note {
  white-space: pre-wrap;
}
button {
  margin-top: 0.5rem;
}
</style>
