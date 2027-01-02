<script setup lang="ts">
import { onMounted, ref, useTemplateRef } from "vue";
import { ApiError } from "@/api/client";
import { reasonLabels, type Explanation, type Reason } from "@/api/moderation";
import FormField from "./FormField.vue";
import { usePageSignal } from "@/composables/usePageSignal";

export interface ModerationAction {
  title: string;
  description: string;
  label: string;
  reasons?: "content" | "photo";
  danger?: boolean;
  submit: (explanation: Explanation | undefined, signal: AbortSignal) => Promise<void>;
}

const props = defineProps<{ action: ModerationAction }>();
const emit = defineEmits<{ cancel: []; saved: []; stale: [status: number] }>();
const signal = usePageSignal();
const dialog = useTemplateRef("dialog");
const choices: Reason[] =
  props.action.reasons === "photo"
    ? ["Inappropriate", "Unrelated", "Spam", "Other"]
    : ["Spam", "Harassment", "Inappropriate", "Misleading", "Other"];
const reason = ref<Reason | "">("");
const note = ref("");
const saving = ref(false);
const error = ref("");

onMounted(() => dialog.value?.showModal());

function cancel() {
  if (saving.value) return;
  dialog.value?.close();
  emit("cancel");
}

async function submit() {
  if (saving.value) return;
  if (reason.value === "Other" && !note.value.trim()) {
    error.value = "Add a note explaining why you chose Other.";
    return;
  }
  saving.value = true;
  error.value = "";
  try {
    const explanation = reason.value
      ? { reason: reason.value, note: note.value.trim() || null }
      : undefined;
    await props.action.submit(explanation, signal);
    if (signal.aborted) return;
    dialog.value?.close();
    emit("saved");
  } catch (err) {
    if (signal.aborted) return;
    if (err instanceof ApiError && (err.status === 404 || err.status === 409)) {
      dialog.value?.close();
      emit("stale", err.status);
    } else if (err instanceof ApiError && err.status === 400) {
      error.value = Object.values(err.fieldErrors).flat().join(" ") || err.message;
    } else if (err instanceof ApiError && err.status === 403) {
      error.value = "You don’t have permission to do this.";
    } else {
      error.value = "Could not save your decision. Please try again.";
    }
  } finally {
    saving.value = false;
  }
}
</script>

<template>
  <dialog
    ref="dialog"
    aria-labelledby="action-title"
    aria-describedby="action-description"
    @cancel.prevent="cancel"
  >
    <h2 id="action-title">{{ action.title }}</h2>
    <p id="action-description">{{ action.description }}</p>
    <form class="form" @submit.prevent="submit">
      <template v-if="action.reasons">
        <div class="field">
          <label for="reason">Reason <span class="field__required">(required)</span></label>
          <select id="reason" v-model="reason" required autofocus>
            <option value="" disabled>Choose a reason</option>
            <option v-for="choice in choices" :key="choice" :value="choice">
              {{ reasonLabels[choice] }}
            </option>
          </select>
        </div>
        <FormField
          id="note"
          v-model="note"
          label="Note"
          multiline
          :maxlength="500"
          :required="reason === 'Other'"
        />
      </template>
      <p v-if="error" class="alert" role="alert">{{ error }}</p>
      <div class="social-actions">
        <button
          type="button"
          class="button button--ghost"
          :autofocus="!action.reasons"
          :disabled="saving"
          @click="cancel"
        >
          Cancel
        </button>
        <button class="button" :class="{ 'button--danger': action.danger }" :disabled="saving">
          {{ saving ? "Saving…" : action.label }}
        </button>
      </div>
    </form>
  </dialog>
</template>

<style scoped>
dialog {
  width: min(30rem, 94vw);
  border: none;
  border-radius: var(--radius);
  padding: var(--gutter);
  color: inherit;
  overflow-wrap: anywhere;
}
dialog::backdrop {
  background: rgb(9 30 28 / 55%);
}
.social-actions {
  justify-content: flex-end;
}
</style>
