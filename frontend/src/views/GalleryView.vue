<script setup lang="ts">
import { RouterLink } from "vue-router";
import PostList from "@/components/PostList.vue";
import { useAuthStore } from "@/stores/auth";

const auth = useAuthStore();
</script>

<template>
  <div class="page gallery">
    <h1>Public gallery</h1>
    <!-- Start again when someone logs in or out, since blocks change what they may see. -->
    <PostList :key="auth.user?.id" list="/api/gallery" :heading-level="2" photo-grid>
      <template #empty>
        <p>No public catch photos yet.</p>
        <RouterLink v-if="auth.user" class="button" :to="{ name: 'new-post' }">New post</RouterLink>
        <RouterLink v-else class="button" :to="{ name: 'register' }">Register</RouterLink>
      </template>
    </PostList>
  </div>
</template>

<style scoped>
.gallery {
  max-width: 60rem;
}
</style>
