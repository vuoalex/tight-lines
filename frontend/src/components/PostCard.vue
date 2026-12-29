<script lang="ts">
// Back restores these same post objects. Reserve the known height before lazy images reload.
const photoSizes = new WeakMap<Post, { width: number; height: number }>();
</script>

<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, useTemplateRef } from "vue";
import { RouterLink } from "vue-router";
import { postImageUrl, postTitle, type Post } from "@/api/posts";
import PostDetails from "@/components/PostDetails.vue";
import PostByline from "@/components/PostByline.vue";
import PostInteractions from "@/components/PostInteractions.vue";

const props = defineProps<{ post: Post; headingLevel: 2 | 3 }>();

const imageUrl = computed(() => postImageUrl(props.post));
const imageFailed = ref(false);

function rememberPhotoSize(event: Event) {
  const image = event.currentTarget as HTMLImageElement;
  photoSizes.set(props.post, { width: image.naturalWidth, height: image.naturalHeight });
}

const ownerLabel = computed(() => {
  if (!props.post.isOwner) return null;
  if (props.post.imageReviewStatus === "Pending") return "Awaiting review";
  if (props.post.imageReviewStatus === "Rejected") return "Photo rejected";
  return props.post.visibility;
});

// CSS cuts long stories off after a number of lines, so the result depends on the card's width.
const story = useTemplateRef("story");
const truncated = ref(false);
function checkTruncated() {
  if (story.value) truncated.value = story.value.scrollHeight > story.value.clientHeight;
}
const observer = new ResizeObserver(checkTruncated);
onMounted(() => {
  if (!story.value) return;
  // Check at once as well. A restored list needs the final height before it can scroll.
  checkTruncated();
  observer.observe(story.value);
});
onBeforeUnmount(() => observer.disconnect());
</script>

<template>
  <article class="card surface">
    <PostByline :post="post" :post-id="post.id">
      <span v-if="ownerLabel"> · {{ ownerLabel }}</span>
    </PostByline>

    <!-- The heading link covers the card behind the author links and interaction controls. -->
    <div class="card__post">
      <component :is="`h${headingLevel}`" class="card__heading">
        <RouterLink
          :to="{ name: 'post', params: { id: post.id } }"
          class="card__link"
          :data-post-link="post.id"
        >
          <span class="visually-hidden">{{ postTitle(post) }}</span>
        </RouterLink>
      </component>
      <p ref="story" class="story">{{ post.text }}</p>
      <!-- Screen readers already get the full story. -->
      <span v-if="truncated" class="read-more" aria-hidden="true">Read more</span>

      <p v-if="imageUrl && imageFailed" class="photo--failed">
        Photo unavailable. {{ post.imageAltText }}
      </p>
      <img
        v-else-if="imageUrl"
        class="post-photo"
        v-bind="photoSizes.get(post) ?? { width: 4, height: 3 }"
        loading="lazy"
        :src="imageUrl"
        :alt="post.imageAltText ?? 'Post photo'"
        @load="rememberPhotoSize"
        @error="imageFailed = true"
      />
    </div>
    <PostDetails :post="post" />
    <PostInteractions :post="post" />
  </article>
</template>

<style scoped>
.card {
  position: relative;
  isolation: isolate;
  display: flex;
  flex-direction: column;
  gap: 1rem;
  overflow-wrap: anywhere;
}

.card__post {
  display: flex;
  flex-direction: column;
  gap: 0.875rem;
}

.card__heading {
  position: absolute;
  inset: 0;
  margin: 0;
}
.card__link {
  display: block;
  height: 100%;
  border-radius: var(--radius);
}
.card__link:focus-visible {
  outline-offset: -3px;
}

.photo--failed {
  display: grid;
  place-items: center;
  aspect-ratio: 4 / 3;
  background: var(--color-sage);
  margin: 0;
  padding: 1rem;
  text-align: center;
}

.story {
  display: -webkit-box;
  margin: 0;
  overflow: hidden;
  white-space: pre-wrap;
  -webkit-box-orient: vertical;
  -webkit-line-clamp: 6;
  line-clamp: 6;
}

.read-more {
  color: var(--color-accent);
  text-decoration: underline;
}

.card dl {
  margin: 0;
}
</style>
