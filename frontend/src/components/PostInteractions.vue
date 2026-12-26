<script setup lang="ts">
import { computed, ref } from "vue";
import { RouterLink } from "vue-router";
import { Heart } from "lucide-vue-next";
import { postTitle, type Post } from "@/api/posts";
import { useAuthStore } from "@/stores/auth";
import { useInteractionsStore } from "@/stores/interactions";

const props = defineProps<{ post: Post }>();

const auth = useAuthStore();
const interactions = useInteractionsStore();
const summary = computed(() => interactions.get(props.post));
const pending = computed(() => interactions.pendingIds.has(props.post.id));
const error = ref("");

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
  <div class="interactions">
    <!-- aria-disabled keeps focus on the button while it saves. -->
    <button
      v-if="auth.isAuthenticated"
      type="button"
      class="like"
      :aria-label="`Like ${postTitle(post)}`"
      :aria-pressed="summary.likedByMe"
      :aria-disabled="pending"
      @click="toggleLike"
    >
      <Heart :size="22" :fill="summary.likedByMe ? 'currentColor' : 'none'" aria-hidden="true" />
    </button>
    <span>{{ summary.likeCount }} {{ summary.likeCount === 1 ? "like" : "likes" }}</span>
    <span>
      {{ summary.commentCount }} {{ summary.commentCount === 1 ? "comment" : "comments" }}
    </span>
    <RouterLink
      v-if="!auth.isAuthenticated"
      :to="{ name: 'login', query: { redirect: `/posts/${post.id}` } }"
    >
      Log in to like<span class="visually-hidden"> {{ postTitle(post) }}</span>
    </RouterLink>
    <p v-if="error" class="alert" role="alert">{{ error }}</p>
  </div>
</template>

<style scoped>
.interactions {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem 1rem;
  align-items: center;
}

.like {
  display: inline-grid;
  place-items: center;
  width: 2.75rem;
  height: 2.75rem;
  margin: 0 -0.5rem 0 -0.625rem;
  border: 0;
  border-radius: 50%;
  background: transparent;
  color: var(--color-muted);
  cursor: pointer;
}

.like:hover {
  background: #eef1f4;
}

.like[aria-pressed="true"] {
  color: var(--color-error);
}

.like[aria-disabled="true"] {
  opacity: 0.7;
  cursor: progress;
}

.alert {
  flex-basis: 100%;
  margin: 0;
}
</style>
