<script setup lang="ts">
import { computed, ref } from "vue";
import { RouterLink } from "vue-router";
import PostLink from "./PostLink.vue";
import { Heart, MessageCircle } from "lucide-vue-next";
import { postImageUrl, postPhotoAlt, type Post } from "@/api/posts";
import { useInteractionsStore } from "@/stores/interactions";
import RelativeTime from "./RelativeTime.vue";
import AuthorAvatar from "./AuthorAvatar.vue";

const props = defineProps<{ post: Post }>();
const interactions = useInteractionsStore();
const summary = computed(() => interactions.get(props.post));
const imageFailed = ref(false);
const fillFrame = ref(false);
const imageUrl = computed(() => postImageUrl(props.post));
function fitPhoto(event: Event) {
  const image = event.currentTarget as HTMLImageElement;
  const ratio = image.naturalWidth / image.naturalHeight;
  // Only crop near-landscape previews. Show the whole catch for unusual aspect ratios.
  fillFrame.value = ratio >= 4 / 3 && ratio <= 1.9;
}

const title = computed(() => {
  const { species, weight, text, imageAltText } = props.post;
  if (species) return weight ? `${species} · ${weight} kg` : species;
  const caption = text.trim() || imageAltText?.trim() || "Photo";
  const characters = Array.from(caption);
  return characters.length > 60 ? characters.slice(0, 60).join("").trimEnd() + "…" : caption;
});
</script>

<template>
  <article>
    <img
      v-if="imageUrl && !imageFailed"
      class="photo"
      :class="{ 'photo--fill': fillFrame }"
      :src="imageUrl"
      loading="lazy"
      :alt="postPhotoAlt(post)"
      @load="fitPhoto"
      @error="imageFailed = true"
    />
    <p v-else class="photo failed">Photo unavailable. {{ postPhotoAlt(post) }}</p>
    <div class="caption">
      <AuthorAvatar :author="post.author" :size="38" />
      <div class="details">
        <h2>
          <PostLink class="post-link" :post-id="post.id" :data-post-link="post.id">
            {{ title }}<span class="visually-hidden"> by @{{ post.author.handle }}</span>
          </PostLink>
        </h2>
        <div class="byline">
          <RouterLink
            class="handle"
            :to="{ name: 'profile', params: { handle: post.author.handle } }"
          >
            @{{ post.author.handle }}
          </RouterLink>
          <span aria-hidden="true">·</span>
          <RelativeTime :datetime="post.createdAt" :post-id="post.id" short />
        </div>
      </div>
      <div class="counts">
        <span
          ><Heart :size="18" aria-hidden="true" />{{ summary.likeCount }}
          <span class="visually-hidden">{{ summary.likeCount === 1 ? "like" : "likes" }}</span>
        </span>
        <span
          ><MessageCircle :size="18" aria-hidden="true" />{{ summary.commentCount }}
          <span class="visually-hidden">{{
            summary.commentCount === 1 ? "comment" : "comments"
          }}</span>
        </span>
      </div>
    </div>
  </article>
</template>

<style scoped>
article {
  position: relative;
  min-width: 0;
  container-type: inline-size;
}
.photo {
  display: block;
  width: 100%;
  aspect-ratio: 8 / 5;
  border-radius: var(--radius);
  object-fit: contain;
  background: var(--color-sage);
}
.photo--fill {
  object-fit: cover;
}
.failed {
  display: grid;
  place-items: center;
  padding: 1rem;
  margin: 0;
  overflow-wrap: anywhere;
}
.caption,
.byline,
.counts,
.counts > span {
  display: flex;
  align-items: center;
}
.caption {
  padding: 0.75rem 0.25rem 0;
  gap: 0.625rem;
}
.details {
  min-width: 0;
  flex: 1;
}
h2 {
  margin: 0 0 0.2rem;
  font-size: 1rem;
  letter-spacing: -0.015em;
  line-height: 1.4;
}
a {
  text-decoration: none;
  color: inherit;
}
.post-link::after {
  content: "";
  position: absolute;
  inset: 0;
  border-radius: var(--radius);
}
.post-link:focus-visible::after {
  outline: 3px solid var(--color-accent);
  outline-offset: 3px;
}
a:hover {
  text-decoration: underline;
}
.byline {
  color: var(--color-muted);
  font-size: 0.84375rem;
  gap: 0.375rem;
}
.handle {
  /* Keep the profile link above the stretched post link. */
  position: relative;
  overflow: hidden;
  white-space: nowrap;
  text-overflow: ellipsis;
}
.counts {
  gap: 0.875rem;
  font-size: 0.875rem;
  font-weight: 650;
  flex-wrap: wrap;
  max-width: 40%;
  overflow-wrap: anywhere;
}
.counts > span {
  gap: 0.3125rem;
}
@container (width < 20rem) {
  .counts {
    flex-direction: column;
    align-items: start;
    gap: 0.25rem;
  }
}
</style>
