<script setup lang="ts">
import { computed, nextTick, ref, shallowRef, useTemplateRef } from "vue";
import { RouterLink } from "vue-router";
import { Trash2 } from "lucide-vue-next";
import { getComments, type PostComment } from "@/api/interactions";
import type { Post } from "@/api/posts";
import CommentForm from "@/components/CommentForm.vue";
import PostByline from "@/components/PostByline.vue";
import ReportButton from "@/components/ReportButton.vue";
import { useInteractionPages } from "@/composables/useInteractionPages";
import { useAuthStore } from "@/stores/auth";
import { useInteractionsStore } from "@/stores/interactions";

const props = defineProps<{ post: Post }>();

const auth = useAuthStore();
const interactions = useInteractionsStore();
const {
  items: comments,
  lastPage,
  loading,
  failed,
  signal,
  load,
} = useInteractionPages(props.post.id, getComments, ({ commentCount }) => ({ commentCount }));
const pending = computed(() => interactions.pendingWrites.has(props.post.id));
const status = ref("");
const reportStatus = ref("");
const heading = useTemplateRef("heading");
const list = useTemplateRef("list");
const dialog = useTemplateRef("dialog");
/** The comment in the confirmation dialog. */
const selected = shallowRef<PostComment | null>(null);
const failedDeleteId = ref<number | null>(null);

void load();

const findComment = (id: number | undefined) =>
  list.value?.querySelector<HTMLElement>(`[data-comment="${id}"]`);

/** Clear the message first, so that the same one is announced again. */
async function announce(message: string) {
  status.value = "";
  await nextTick();
  status.value = message;
}

async function loadMore() {
  const isFirstPage = !lastPage.value;
  const added = await load();
  if (!added) return;
  const noun = added.length === 1 ? "comment" : "comments";
  await announce(`${added.length} ${isFirstPage ? "" : "more "}${noun} loaded.`);
  (findComment(added[0]?.id) ?? heading.value)?.focus();
}

async function onAdded(comment: PostComment) {
  // The first page may have included it already.
  if (!comments.value.some(({ id }) => id === comment.id)) {
    comments.value = [comment, ...comments.value];
  }
  await announce("Comment posted.");
}

async function afterReport(message: string) {
  // The reported comment may now be hidden. Reload without losing the draft.
  comments.value = [];
  lastPage.value = null;
  heading.value?.focus();
  reportStatus.value = "";
  await nextTick();
  reportStatus.value = message;
  await load();
}

function askToDelete(comment: PostComment) {
  if (pending.value || !dialog.value) return;
  selected.value = comment;
  dialog.value.returnValue = "";
  dialog.value.showModal();
}

async function onDialogClose() {
  const comment = selected.value;
  if (!comment) return;
  findComment(comment.id)?.querySelector("button")?.focus();
  if (dialog.value?.returnValue === "delete") await remove(comment);
}

async function remove(comment: PostComment) {
  failedDeleteId.value = null;
  try {
    const result = await interactions.deleteComment(props.post, comment.id);
    if (signal.aborted || !result) return;

    const hadFocus = findComment(comment.id)?.contains(document.activeElement);
    const index = comments.value.findIndex(({ id }) => id === comment.id);
    const nearby = comments.value[index + 1] ?? comments.value[index - 1];
    comments.value = comments.value.filter(({ id }) => id !== comment.id);
    await announce(
      result === "deleted" ? "Comment deleted." : "This comment is no longer available.",
    );
    if (hadFocus) (findComment(nearby?.id) ?? heading.value)?.focus();
  } catch {
    if (!signal.aborted) failedDeleteId.value = comment.id;
  }
}
</script>

<template>
  <section class="discussion" aria-labelledby="comments">
    <!-- Links to #comments move focus here. -->
    <h2 id="comments" ref="heading" tabindex="-1">Comments</h2>
    <div role="status">{{ reportStatus }}</div>

    <CommentForm v-if="auth.isAuthenticated" :post="post" @added="onAdded" />
    <p v-else>
      <RouterLink :to="{ name: 'login', query: { redirect: `/posts/${post.id}#comments` } }">
        Log in to comment
      </RouterLink>
    </p>

    <ul v-if="comments.length" ref="list">
      <li v-for="comment in comments" :key="comment.id" tabindex="-1" :data-comment="comment.id">
        <PostByline :post="comment" />
        <p class="body">{{ comment.body }}</p>
        <p v-if="failedDeleteId === comment.id" class="alert" role="alert">
          Could not delete this comment. Please try again.
        </p>
        <div class="social-actions">
          <button
            v-if="comment.canDelete"
            type="button"
            class="delete"
            :aria-disabled="pending"
            @click="askToDelete(comment)"
          >
            <Trash2 :size="16" aria-hidden="true" /> Delete<span class="visually-hidden">
              comment by {{ comment.author.displayName }}</span
            >
          </button>
          <ReportButton
            v-if="auth.user && comment.author.id !== auth.user.id && !loading"
            :post-id="post.id"
            :comment-id="comment.id"
            :handle="comment.author.handle"
            @done="afterReport"
          />
        </div>
      </li>
    </ul>
    <p v-else-if="lastPage && !lastPage.nextCursor" class="social-empty">No comments yet.</p>

    <p v-if="loading && !lastPage && !failed" role="status">Loading comments…</p>
    <p v-if="failed && !loading" class="alert" role="alert">
      {{ lastPage ? "Could not load more comments." : "Could not load comments." }}
    </p>
    <button
      v-if="lastPage?.nextCursor || failed"
      type="button"
      class="button button--ghost"
      :aria-disabled="loading"
      @click="loadMore"
    >
      {{ loading ? "Loading…" : failed ? "Try again" : "Load more" }}
    </button>
    <p class="visually-hidden" role="status">{{ status }}</p>

    <dialog
      ref="dialog"
      aria-labelledby="delete-comment-title"
      aria-describedby="delete-comment-detail"
      @close="onDialogClose"
    >
      <h2 id="delete-comment-title">Delete this comment?</h2>
      <p id="delete-comment-detail">
        This permanently deletes the comment by {{ selected?.author.displayName }}. You can’t undo
        this.
      </p>
      <form method="dialog" class="social-actions">
        <button class="button button--ghost" value="cancel" autofocus>Cancel</button>
        <button class="button button--danger" value="delete">Delete comment</button>
      </form>
    </dialog>
  </section>
</template>

<style scoped>
.discussion {
  margin-top: 1.5rem;
  padding-top: 1rem;
  border-top: 1px solid var(--color-divider);
}

h2 {
  margin: 0 0 0.75rem;
  font-size: 1.25rem;
  scroll-margin-top: 1rem;
}

ul {
  margin: 1.25rem 0;
  padding: 0;
  list-style: none;
}

li {
  padding-block: 1rem;
  border-top: 1px solid var(--color-divider);
}

.body {
  margin: 0.5rem 0;
  white-space: pre-wrap;
}

.social-empty {
  margin-top: 1.25rem;
}

.delete {
  display: inline-flex;
  gap: 0.375rem;
  align-items: center;
  min-height: 1.5rem;
  padding: 0;
  border: 0;
  background: transparent;
  color: var(--color-error);
  font: inherit;
  font-size: 0.875rem;
  text-decoration: underline;
  cursor: pointer;
}

.delete[aria-disabled="true"] {
  opacity: 0.7;
  cursor: progress;
}

dialog {
  width: min(25rem, 90vw);
  border: 0;
  border-radius: 0.5rem;
  padding: 1.5rem;
  color: var(--color-text);
}

dialog::backdrop {
  background: rgb(20 30 40 / 45%);
}
</style>
