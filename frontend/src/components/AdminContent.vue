<script setup lang="ts">
import { ref } from "vue";
import type { ReportDetails } from "@/api/admin";
import { postPhotoAlt } from "@/api/posts";
import PostDetails from "./PostDetails.vue";
import RelativeTime from "./RelativeTime.vue";

defineProps<{ target: ReportDetails["target"] }>();
defineEmits<{ reload: [] }>();
const image = ref<"loading" | "ready" | "failed">("loading");
</script>

<template>
  <div class="content">
    <strong>{{ target.author.displayName }}</strong> @{{ target.author.handle }} ·
    <RelativeTime :datetime="target.createdAt" />
    <span v-if="'version' in target">
      · Version {{ target.version }}{{ target.updatedAt ? " · Edited" : "" }}</span
    >
    <span v-if="'postId' in target"> · On post #{{ target.postId }}</span>
    <p v-if="target.text" class="body">{{ target.text }}</p>
    <template v-if="'version' in target">
      <p class="audience">
        <strong>{{ target.visibility }}</strong>
        <template v-if="target.imageReviewStatus !== 'NotRequired'">
          · Photo {{ target.imageReviewStatus.toLowerCase() }}
        </template>
        <span v-if="target.isBanned || target.moderationStatus !== 'Active'">
          · Currently hidden</span
        >
        <span
          v-else-if="
            target.imageReviewStatus === 'Pending' || target.imageReviewStatus === 'Rejected'
          "
        >
          · Only the author and, depending on their profile, followers and friends can see this
          post.
        </span>
      </p>
      <template v-if="target.imageUrl">
        <img
          v-if="image !== 'failed'"
          class="post-photo"
          loading="lazy"
          :src="target.imageUrl"
          :alt="postPhotoAlt(target)"
          @load="image = 'ready'"
          @error="image = 'failed'"
        />
        <p v-if="image === 'loading'" role="status">Loading photo…</p>
        <div v-if="image === 'failed'">
          <p role="alert" class="alert">Photo unavailable. The post may have changed.</p>
          <button class="button button--ghost" @click="$emit('reload')">Reload queue</button>
        </div>
        <p v-if="target.imageAltText" class="body">{{ target.imageAltText }}</p>
      </template>
      <PostDetails :post="target" />
    </template>
  </div>
  <slot name="reports" />
  <slot v-if="!('imageUrl' in target) || !target.imageUrl || image === 'ready'" />
</template>

<style scoped>
.content {
  margin-bottom: 1rem;
}
.body {
  white-space: pre-wrap;
}
.audience {
  background: var(--color-sage);
  border-radius: 0.5rem;
  padding: 0.75rem;
  font-size: 0.9375rem;
}
.post-photo {
  max-height: 65dvh;
  object-fit: contain;
}
</style>
