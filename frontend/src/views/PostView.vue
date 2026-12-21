<script setup lang="ts">
import { computed, ref, useTemplateRef } from "vue";
import { useRoute, useRouter } from "vue-router";
import { Pencil, Trash2 } from "lucide-vue-next";
import { ApiError } from "@/api/client";
import { deletePost, getPost, type Post } from "@/api/posts";
import PostUnavailable from "@/components/PostUnavailable.vue";
import { usePageSignal } from "@/composables/usePageSignal";
import { pageStatus } from "@/router";
import { useAuthStore } from "@/stores/auth";

const router = useRouter();
const id = Number(useRoute().params.id);
const viewer = useAuthStore().user;
const signal = usePageSignal();
const post = ref<Post | null>(null);
const state = ref<"loading" | "ready" | "unavailable" | "error">("loading");
const imageFailed = ref(false);
const dialog = useTemplateRef("dialog");
const deleteButton = useTemplateRef("deleteButton");
const deleting = ref(false);
const deleteError = ref("");
const conflict = ref(false);
const imageUrl = computed(() => {
  const item = post.value;
  if (!item?.imageUrl) return null;
  return item.isOwner ? `${item.imageUrl}?v=${item.version}` : item.imageUrl;
});

async function load() {
  state.value = "loading";
  deleteError.value = "";
  conflict.value = false;
  imageFailed.value = false;
  post.value = null;
  try {
    const result = await getPost(id, signal);
    if (signal.aborted) return;
    if (result.isOwner && result.author.id !== viewer?.id) {
      state.value = "unavailable";
      return;
    }
    post.value = result;
    state.value = "ready";
  } catch (err) {
    state.value = err instanceof ApiError && err.status === 404 ? "unavailable" : "error";
  }
}

void load();

async function confirmDelete() {
  const current = post.value;
  if (!current?.isOwner || deleting.value) return;
  dialog.value?.close();
  deleting.value = true;
  deleteError.value = "";
  try {
    await deletePost(current, signal);
    if (signal.aborted) return;
    const failure = await router.push({
      name: "profile",
      params: { handle: current.author.handle },
    });
    if (!failure) pageStatus.value = "Post deleted.";
  } catch (err) {
    if (signal.aborted) return;
    if (err instanceof ApiError && err.status === 404) {
      post.value = null;
      state.value = "unavailable";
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

const dateTime = new Intl.DateTimeFormat("en", { dateStyle: "long", timeStyle: "short" });
</script>

<template>
  <article class="page post">
    <h1>Catch post</h1>
    <p v-if="state === 'loading'" role="status">Loading post…</p>
    <PostUnavailable v-else-if="state === 'unavailable'" />
    <div v-else-if="state === 'error'">
      <p class="alert" role="alert">Could not load this post.</p>
      <button class="button" @click="load">Try again</button>
    </div>
    <template v-else-if="post">
      <header>
        <RouterLink :to="{ name: 'profile', params: { handle: post.author.handle } }">
          <strong>{{ post.author.displayName }}</strong> @{{ post.author.handle }}
        </RouterLink>
        <div class="metadata">
          <time :datetime="post.createdAt">{{ dateTime.format(new Date(post.createdAt)) }}</time>
          <span v-if="post.updatedAt"> · Edited</span>
          <span
            v-if="
              post.isOwner &&
              (post.imageReviewStatus === 'Approved' || post.imageReviewStatus === 'NotRequired')
            "
          >
            · {{ post.visibility }}</span
          >
        </div>
      </header>
      <aside v-if="post.isOwner && post.imageReviewStatus === 'Pending'">
        <strong>Awaiting review</strong>
        <p>
          Your profile limits this post to at most your followers and friends. Once approved, anyone
          can see it. Removing the photo makes the post public immediately.
        </p>
      </aside>
      <aside v-else-if="post.isOwner && post.imageReviewStatus === 'Rejected'">
        <strong>Photo rejected</strong>
        <p>
          This post is still restricted. Edit it to replace the photo for review, remove it to
          publish the text, or choose a smaller audience.
        </p>
      </aside>
      <p class="story">{{ post.text }}</p>
      <img
        v-if="imageUrl && !imageFailed"
        :src="imageUrl"
        :alt="post.imageAltText ?? 'Catch photo'"
        @error="imageFailed = true"
      />
      <p v-if="imageFailed" role="alert">Photo unavailable. {{ post.imageAltText }}</p>
      <dl v-if="post.species || post.weight || post.location || post.catchDate">
        <div v-if="post.species">
          <dt>Species</dt>
          <dd>{{ post.species }}</dd>
        </div>
        <div v-if="post.weight">
          <dt>Weight</dt>
          <dd>{{ post.weight }} kg</dd>
        </div>
        <div v-if="post.catchDate">
          <dt>Catch date</dt>
          <dd>
            <time :datetime="post.catchDate">{{ post.catchDate }}</time>
          </dd>
        </div>
        <div v-if="post.location">
          <dt>Location</dt>
          <dd>{{ post.location }}</dd>
        </div>
      </dl>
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
    </template>
  </article>
</template>

<style scoped>
.post {
  max-width: 36rem;
  overflow-wrap: anywhere;
}
.metadata,
dt {
  color: var(--color-muted);
  font-size: 0.875rem;
}
aside {
  background: #eef6ff;
  border-left: 3px solid var(--color-accent);
  margin-top: 1rem;
  padding: 0.875rem;
}
aside p,
dd,
h2 {
  margin: 0;
}
.story {
  white-space: pre-wrap;
}
img {
  display: block;
  width: 100%;
  max-height: 75vh;
  object-fit: contain;
  border-radius: 0.5rem;
}
dl {
  display: grid;
  gap: 1rem;
  grid-template-columns: repeat(auto-fit, minmax(min(12rem, 100%), 1fr));
}
dd {
  font-weight: 600;
}
footer {
  margin-top: 1.5rem;
  padding-top: 1rem;
  border-top: 1px solid #d6dae0;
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
