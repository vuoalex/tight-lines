<script setup lang="ts">
import { computed, ref, useTemplateRef } from "vue";
import { RouterLink } from "vue-router";
import { Heart, MessageCircle } from "lucide-vue-next";
import { postTitle, type Post } from "@/api/posts";
import LikerDialog from "@/components/LikerDialog.vue";
import { useAuthStore } from "@/stores/auth";
import { useInteractionsStore } from "@/stores/interactions";

const props = defineProps<{ post: Post }>();

const auth = useAuthStore();
const interactions = useInteractionsStore();
const summary = computed(() => interactions.get(props.post));
const pending = computed(() => interactions.pendingWrites.has(props.post.id));
const error = ref("");
const showLikers = ref(false);
const root = useTemplateRef("root");
const likeCountButton = useTemplateRef("likeCountButton");
const likes = computed(
  () => `${summary.value.likeCount} ${summary.value.likeCount === 1 ? "like" : "likes"}`,
);

function closeLikers() {
  showLikers.value = false;
  // The last like can disappear while the dialog is open, and the button with it.
  (likeCountButton.value ?? root.value?.querySelector<HTMLElement>("button, a"))?.focus();
}

async function toggleLike() {
  if (pending.value) return;
  const liked = !summary.value.likedByMe;
  error.value = "";
  try {
    await interactions.setLiked(props.post, liked);
  } catch {
    error.value = `Could not ${liked ? "like" : "unlike"} this post. Please try again.`;
  }
}
</script>

<template>
  <div ref="root" class="interactions">
    <div class="actions">
      <div class="likes">
        <!-- Keep the heart and the list of likers independently focusable. -->
        <button
          v-if="auth.isAuthenticated"
          type="button"
          class="like"
          :aria-label="`Like ${postTitle(post)}`"
          :aria-pressed="summary.likedByMe"
          :aria-disabled="pending"
          @click="toggleLike"
        >
          <Heart
            :size="20"
            :fill="summary.likedByMe ? 'currentColor' : 'none'"
            aria-hidden="true"
          />
        </button>
        <RouterLink
          v-else
          class="like"
          :to="{ name: 'login', query: { redirect: `/posts/${post.id}` } }"
          :aria-label="`Log in to like ${postTitle(post)}`"
          title="Log in to like"
        >
          <Heart :size="20" aria-hidden="true" />
        </RouterLink>
        <button
          v-if="summary.likeCount"
          ref="likeCountButton"
          type="button"
          class="like-count"
          aria-haspopup="dialog"
          :aria-label="`${likes} for ${postTitle(post)}`"
          title="See who liked this post"
          @click="showLikers = true"
        >
          {{ summary.likeCount }}
        </button>
        <span v-else class="like-count">0<span class="visually-hidden"> likes</span></span>
      </div>
      <RouterLink
        class="comments"
        :to="{ name: 'post', params: { id: post.id }, hash: '#comments' }"
      >
        <MessageCircle :size="20" aria-hidden="true" />
        {{ summary.commentCount }}
        <span class="visually-hidden"
          >{{ summary.commentCount === 1 ? "comment" : "comments" }} on {{ postTitle(post) }}</span
        >
      </RouterLink>
    </div>
    <p v-if="error" class="alert" role="alert">{{ error }}</p>
    <LikerDialog v-if="showLikers" :post-id="post.id" @close="closeLikers" />
  </div>
</template>

<style scoped>
.interactions {
  font-size: 0.9375rem;
  font-weight: 650;
  font-variant-numeric: tabular-nums;
}

.actions {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  width: fit-content;
  max-width: 100%;
  gap: 0.5rem;
}

.likes,
.comments,
.like,
.like-count {
  display: flex;
  align-items: center;
  min-height: 2.75rem;
  color: var(--color-accent);
  border-radius: 999px;
  text-decoration: none;
}

.likes,
.comments {
  /* Only these two controls sit above the card link. */
  position: relative;
  z-index: 1;
  min-width: 5.5rem;
  justify-content: center;
}

.comments {
  gap: 0.5rem;
  padding: 0 1rem;
}

button {
  background: transparent;
  border: 0;
  font: inherit;
  cursor: pointer;
}

.like,
.like-count {
  flex: 1 1 auto;
  padding: 0 0.25rem;
}

.like {
  justify-content: end;
  padding-left: 1rem;
}
.like-count {
  justify-content: start;
  padding-right: 1rem;
}

/* With zero likes the entire pill can toggle the heart. */
.likes:has(span.like-count) .like::after {
  content: "";
  position: absolute;
  inset: 0;
}

.likes:hover,
.comments:hover {
  background: var(--color-sage);
}

button.like-count:hover {
  text-decoration: underline;
}

.like[aria-pressed="true"] {
  color: var(--color-error);
}

.like[aria-disabled="true"] {
  opacity: 0.7;
  cursor: progress;
}

.alert {
  margin: 0.5rem 0 0;
}
</style>
