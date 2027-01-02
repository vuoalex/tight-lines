<script setup lang="ts">
import { computed, nextTick, ref, useTemplateRef, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import { Pencil, Trash2 } from "lucide-vue-next";
import { ApiError } from "@/api/client";
import { reasonLabels } from "@/api/moderation";
import { deletePost, getPost, postImageUrl, postPhotoAlt, type Post } from "@/api/posts";
import PostDetails from "@/components/PostDetails.vue";
import PostByline from "@/components/PostByline.vue";
import PostDiscussion from "@/components/PostDiscussion.vue";
import PostInteractions from "@/components/PostInteractions.vue";
import PostUnavailable from "@/components/PostUnavailable.vue";
import ReportButton from "@/components/ReportButton.vue";
import { usePageSignal } from "@/composables/usePageSignal";
import { pageStatus } from "@/router";
import { focusComments, focusPageHeading } from "@/router/focusPageHeading";
import { useAuthStore } from "@/stores/auth";
import { useInteractionsStore } from "@/stores/interactions";

const emit = defineEmits<{ deleted: [] }>();
const router = useRouter();
const route = useRoute();
const props = defineProps<{ postId?: number; comments?: boolean }>();
const id = props.postId ?? Number(route.params.id);
const viewer = useAuthStore().user;
const interactions = useInteractionsStore();
const signal = usePageSignal();
let openAtComments = props.postId ? props.comments : route.hash === "#comments";
const post = ref<Post | null>(null);
const state = ref<"loading" | "ready" | "unavailable" | "error">("loading");
const imageFailed = ref(false);
const reportStatus = ref("");
const notice = useTemplateRef("notice");
const dialog = useTemplateRef("dialog");
const deleteButton = useTemplateRef("deleteButton");
const deleting = ref(false);
const deleteError = ref("");
const conflict = ref(false);
const imageUrl = computed(() => (post.value ? postImageUrl(post.value) : null));

async function load() {
  // Keep the discussion mounted during a report refresh so a draft survives.
  if (!post.value) state.value = "loading";
  deleteError.value = "";
  conflict.value = false;
  imageFailed.value = false;
  try {
    const readStart = interactions.startRead();
    const result = await getPost(id, signal);
    if (signal.aborted) return;
    if (result.isOwner && result.author.id !== viewer?.id) {
      state.value = "unavailable";
      return;
    }
    interactions.remember([result], readStart);
    post.value = result;
    state.value = "ready";
    if (openAtComments) {
      openAtComments = false;
      await nextTick();
      focusComments();
    }
  } catch (err) {
    if (signal.aborted) return;
    if (err instanceof ApiError && err.status === 404) showUnavailable();
    else {
      post.value = null;
      state.value = "error";
    }
  }
}

// The post may still be in a saved list. Remove it, so that Back doesn't show it again.
function showUnavailable() {
  post.value = null;
  state.value = "unavailable";
  interactions.markUnavailable(id);
}

// A like, a comment or the liker list can reveal that the post is gone. Focus may disappear with it.
watch(
  () => interactions.unavailableIds.has(id),
  async (gone) => {
    if (!gone || !post.value) return;
    showUnavailable();
    await nextTick();
    if (document.activeElement === document.body) focusPageHeading();
  },
);

void load();

async function afterReport(message: string) {
  reportStatus.value = "";
  await nextTick();
  reportStatus.value = message;
  await nextTick();
  notice.value?.focus();
  await load();
}

async function confirmDelete() {
  const current = post.value;
  if (!current?.isOwner || deleting.value) return;
  dialog.value?.close();
  deleting.value = true;
  deleteError.value = "";
  try {
    await deletePost(current, signal);
    if (signal.aborted) return;
    if (props.postId) {
      interactions.markUnavailable(id);
      emit("deleted");
      return;
    }
    const failure = await router.push({
      name: "profile",
      params: { handle: current.author.handle },
    });
    if (!failure) pageStatus.value = "Post deleted.";
  } catch (err) {
    if (signal.aborted) return;
    if (err instanceof ApiError && err.status === 404) {
      showUnavailable();
    } else if (err instanceof ApiError && err.status === 409) {
      conflict.value = true;
      deleteError.value = "This post changed. Review the latest version before deleting it.";
    } else {
      deleteError.value = "Could not delete this post. Please try again.";
    }
  } finally {
    deleting.value = false;
  }
}
</script>

<template>
  <article class="surface post" :class="{ 'page page--wide': !postId }">
    <h1 v-if="!postId" class="visually-hidden">Post</h1>
    <div ref="notice" role="status" tabindex="-1">{{ reportStatus }}</div>
    <p v-if="state === 'loading'" role="status">Loading post…</p>
    <PostUnavailable v-else-if="state === 'unavailable'" />
    <div v-else-if="state === 'error'">
      <p class="alert" role="alert">Could not load this post.</p>
      <button class="button" @click="load">Try again</button>
    </div>
    <template v-else-if="post">
      <PostByline :post="post">
        <span
          v-if="
            post.isOwner &&
            (post.imageReviewStatus === 'Approved' || post.imageReviewStatus === 'NotRequired')
          "
        >
          · {{ post.visibility }}</span
        >
      </PostByline>
      <aside v-if="post.isOwner && post.imageReviewStatus === 'Pending'">
        <strong>Awaiting review</strong>
        <p>
          Your profile limits this post to at most your followers and friends. Once approved, anyone
          can see it. Saving with text alone makes the post public immediately.
        </p>
      </aside>
      <aside v-else-if="post.isOwner && post.imageReviewStatus === 'Rejected'">
        <strong>Photo rejected</strong>
        <p v-if="post.imageRejection">{{ reasonLabels[post.imageRejection.reason] }}</p>
        <p v-if="post.imageRejection?.note" class="story">{{ post.imageRejection.note }}</p>
        <p>
          This post is still restricted. Edit it to replace the photo for review, publish with text
          alone, or choose a smaller audience.
        </p>
      </aside>
      <p v-if="post.text" class="story">{{ post.text }}</p>
      <img
        v-if="imageUrl && !imageFailed"
        class="post-photo"
        :src="imageUrl"
        :alt="postPhotoAlt(post)"
        @error="imageFailed = true"
      />
      <p v-if="imageFailed" role="alert">Photo unavailable. {{ postPhotoAlt(post) }}</p>
      <PostDetails :post="post" />
      <PostInteractions class="interactions" :post="post" />
      <footer v-if="post.isOwner">
        <p v-if="deleteError" role="alert" class="alert">{{ deleteError }}</p>
        <button v-if="conflict" class="button" @click="load">Reload post</button>
        <div v-else class="social-actions">
          <RouterLink class="button button--ghost" :to="{ name: 'edit-post', params: { id } }"
            ><Pencil :size="16" aria-hidden="true" /> Edit</RouterLink
          >
          <button
            ref="deleteButton"
            class="button button--ghost button--danger"
            :disabled="deleting"
            @click="dialog?.showModal()"
          >
            <Trash2 :size="16" aria-hidden="true" /> Delete
          </button>
        </div>
        <dialog
          ref="dialog"
          aria-labelledby="delete-title"
          aria-describedby="delete-detail"
          @close="deleteButton?.focus()"
        >
          <h2 id="delete-title">Delete this post?</h2>
          <p id="delete-detail">
            This permanently deletes the post{{ post.imageUrl ? " and its photo" : "" }}. You can’t
            undo this.
          </p>
          <div class="social-actions">
            <button class="button button--ghost" autofocus @click="dialog?.close()">Cancel</button>
            <button class="button button--danger" @click="confirmDelete">Delete post</button>
          </div>
        </dialog>
      </footer>
      <ReportButton
        v-else-if="viewer"
        :post-id="post.id"
        :handle="post.author.handle"
        @done="afterReport"
      />
      <PostDiscussion :post="post" />
    </template>
  </article>
</template>

<style scoped>
.post {
  overflow-wrap: anywhere;
}
aside {
  background: var(--color-sage);
  border-left: 3px solid var(--color-accent);
  margin-top: 1rem;
  padding: 0.875rem;
}
aside p,
h2 {
  margin: 0;
}
.story {
  white-space: pre-wrap;
}
.interactions {
  margin-top: 1rem;
}
footer {
  margin-top: 1.5rem;
  padding-top: 1rem;
  border-top: 1px solid var(--color-divider);
}
.button {
  text-decoration: none;
}
dialog {
  width: min(25rem, 90vw);
  border: none;
  border-radius: 0.5rem;
  padding: 1.5rem;
  color: inherit;
}
dialog::backdrop {
  background: rgb(20 30 40 / 45%);
}
</style>
