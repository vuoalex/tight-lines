<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, useTemplateRef } from "vue";
import { RouterLink } from "vue-router";
import { postImageUrl, postTitle, type Post } from "@/api/posts";
import PostDetails from "@/components/PostDetails.vue";
import PostByline from "@/components/PostByline.vue";
import PostInteractions from "@/components/PostInteractions.vue";

// The gallery shows only the photo, heading and author. Other lists show the full card.
const props = defineProps<{ post: Post; headingLevel: 2 | 3; photoOnly: boolean }>();

const imageUrl = computed(() => postImageUrl(props.post));
const imageFailed = ref(false);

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
  <article class="card" :class="{ 'card--photo': photoOnly }">
    <PostByline v-if="!photoOnly" :post="post">
      <span v-if="ownerLabel"> · {{ ownerLabel }}</span>
    </PostByline>

    <!-- The heading link stretches over this whole area, so the photo needs no second link. -->
    <div class="card__post">
      <component :is="`h${headingLevel}`" class="card__heading">
        <RouterLink
          :to="{ name: 'post', params: { id: post.id } }"
          class="card__link"
          :data-post-link="post.id"
        >
          {{ postTitle(post) }}
        </RouterLink>
      </component>
      <p v-if="imageUrl && imageFailed" class="photo photo--failed">
        Photo unavailable. {{ post.imageAltText }}
      </p>
      <img
        v-else-if="imageUrl"
        class="photo"
        loading="lazy"
        :src="imageUrl"
        :alt="post.imageAltText ?? 'Post photo'"
        @error="imageFailed = true"
      />
      <template v-if="!photoOnly">
        <p ref="story" class="story">{{ post.text }}</p>
        <!-- Screen readers already get the full story. -->
        <span v-if="truncated" class="read-more" aria-hidden="true">Read more</span>
      </template>
    </div>

    <template v-if="!photoOnly">
      <PostDetails :post="post" />
      <PostInteractions :post="post" />
    </template>
    <RouterLink
      v-else
      class="card__author"
      :to="{ name: 'profile', params: { handle: post.author.handle } }"
    >
      @{{ post.author.handle }}
    </RouterLink>
  </article>
</template>

<style scoped>
.card {
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
  padding: 1rem;
  border: 1px solid #d6dae0;
  border-radius: 0.5rem;
  overflow-wrap: anywhere;
}

.card__post {
  position: relative;
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
}

/* Lead with the photo while the heading still comes first for screen readers. */
.card--photo .card__post {
  flex-direction: column-reverse;
}

.card__heading {
  margin: 0;
  font-size: 1.125rem;
}

.card__link::after {
  content: "";
  position: absolute;
  inset: 0;
}

/* One box size for every photo, so nothing jumps while they load. */
.photo {
  width: 100%;
  aspect-ratio: 4 / 3;
  object-fit: contain;
  border-radius: 0.25rem;
  background: #eef1f4;
}

.photo--failed {
  display: grid;
  place-items: center;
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
