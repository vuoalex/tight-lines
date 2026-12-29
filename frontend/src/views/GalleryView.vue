<script setup lang="ts">
import { RouterLink } from "vue-router";
import { Images, Plus } from "lucide-vue-next";
import PostList from "@/components/PostList.vue";
import { useAuthStore } from "@/stores/auth";

const auth = useAuthStore();
</script>

<template>
  <div class="gallery">
    <header class="intro">
      <div class="container">
        <h1>Gallery</h1>
        <p>See what other anglers are up to.</p>
      </div>
    </header>
    <div class="container">
      <!-- Start again when someone logs in or out, since blocks change what they may see. -->
      <PostList :key="auth.user?.id" list="/api/gallery" :heading-level="2" photo-grid>
        <template #empty>
          <div class="empty-state">
            <Images :size="44" aria-hidden="true" />
            <h2>No public photos yet</h2>
            <p>
              Share a photo from your next fishing trip. Public photos appear here after review.
            </p>
            <RouterLink v-if="auth.user" class="button" :to="{ name: 'new-post' }">
              <Plus :size="18" aria-hidden="true" />New post
            </RouterLink>
            <RouterLink v-else class="button" :to="{ name: 'register' }">Sign up</RouterLink>
          </div>
        </template>
      </PostList>
    </div>
  </div>
</template>

<style scoped>
.gallery {
  background: var(--color-surface);
  min-height: calc(100dvh - var(--header-height) - var(--bottom-nav) - 1px);
  padding-bottom: 2rem;
}
.container {
  width: min(72rem, 100% - 2 * var(--gutter));
  margin-inline: auto;
}
.intro {
  position: relative;
  display: grid;
  align-items: center;
  background: var(--color-sage);
  min-height: clamp(9rem, 13vw, 11rem);
  margin-bottom: clamp(1.5rem, 3vw, 2.25rem);
  padding-block: 1.75rem;
}
.intro::before {
  content: "";
  position: absolute;
  inset: 0 0 0 auto;
  width: min(67%, 66rem);
  background: url("@/assets/gallery-lake.webp") center 58% / cover;
  mask-image: linear-gradient(to right, transparent, black 45%);
}
.intro .container {
  position: relative;
}
.intro h1 {
  font-size: clamp(2.125rem, 4vw, 3rem);
  margin: 0 0 0.375rem;
  letter-spacing: -0.045em;
}
.intro p {
  margin: 0;
  color: #355952;
  font-size: clamp(1rem, 1.3vw, 1.125rem);
  font-weight: 600;
}
@media (width < 48rem) {
  .intro::before {
    width: 58%;
    background-position: 65% 55%;
    mask-image: linear-gradient(to right, transparent, black 60%);
  }
  .intro p {
    max-width: 46%;
  }
}
@media (width < 30rem) {
  .intro {
    min-height: 0;
    padding-block: 1.25rem;
  }
  .intro p {
    font-size: 0.875rem;
  }
  .intro::before {
    width: 55%;
  }
}
</style>
