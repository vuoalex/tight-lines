<script setup lang="ts">
import { computed, ref } from "vue";
import { CircleAlert } from "lucide-vue-next";
import type { PostComment } from "@/api/interactions";
import type { Post } from "@/api/posts";
import FormField from "@/components/FormField.vue";
import { useFormErrors } from "@/composables/useFormErrors";
import { usePageSignal } from "@/composables/usePageSignal";
import { useInteractionsStore } from "@/stores/interactions";

const props = defineProps<{ post: Post }>();
const emit = defineEmits<{ added: [comment: PostComment] }>();

const interactions = useInteractionsStore();
const signal = usePageSignal();
const body = ref("");
const saving = ref(false);
const pending = computed(() => interactions.pendingWrites.has(props.post.id));
const {
  fieldErrors,
  formError,
  formRef,
  alertRef,
  reset,
  errorsFor,
  setFromError,
  focusFirstError,
} = useFormErrors();

async function onSubmit() {
  if (pending.value) return;
  reset();
  if (!body.value.trim()) {
    fieldErrors.value = { body: ["Write a comment."] };
    await focusFirstError();
    return;
  }

  const submitted = body.value;
  saving.value = true;
  try {
    const comment = await interactions.addComment(props.post, submitted);
    if (signal.aborted || !comment) return;
    // Keep anything written while the comment was being saved.
    if (body.value === submitted) body.value = "";
    emit("added", comment);
  } catch (error) {
    if (signal.aborted) return;
    setFromError(error);
    await focusFirstError();
  } finally {
    saving.value = false;
  }
}
</script>

<template>
  <form ref="formRef" class="form" novalidate @submit.prevent="onSubmit">
    <div v-if="formError" ref="alertRef" class="alert" role="alert" tabindex="-1">
      <CircleAlert :size="20" aria-hidden="true" />
      <span>{{ formError }}</span>
    </div>
    <FormField
      id="comment-body"
      v-model="body"
      label="Your comment"
      multiline
      required
      :maxlength="1000"
      hint="Anyone who can see this post can see your name and comment, even if your profile is private. The post owner can change who sees the post later."
      :errors="errorsFor('body')"
    />
    <!-- aria-disabled keeps focus on the button while it saves. -->
    <button type="submit" class="button" :aria-disabled="pending">
      {{ saving ? "Posting…" : "Post comment" }}
    </button>
  </form>
</template>

<style scoped>
.button {
  justify-self: start;
}
</style>
