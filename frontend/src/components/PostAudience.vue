<script setup lang="ts">
import { computed } from "vue";
import { Users } from "lucide-vue-next";
import type { VisibilityLevel } from "@/api/profiles";
import type { OwnPost } from "@/api/posts";

const audience = defineModel<VisibilityLevel | "">({ required: true });
const props = defineProps<{
  profile: VisibilityLevel | null;
  original: OwnPost | null;
  replacing: boolean;
  removing: boolean;
  error?: string;
}>();

const descriptions = {
  Private: "Only you can see this post.",
  Friends: "You and your friends can see this post.",
  Followers: "You, your followers and your friends can see this post.",
  Public: "Anyone can see a published post, even if your profile is Private.",
};

const review = computed(() => {
  if (audience.value !== "Public" || props.removing) return null;
  if (props.replacing) return "Pending";
  if (!props.original?.imageUrl) return null;
  return props.original.visibility === "Public" ? props.original.imageReviewStatus : "Pending";
});

const temporaryAudience = computed(() => {
  if (!props.profile) return "Your profile limits access to at most your followers and friends.";
  const level = props.profile === "Public" ? "Followers" : props.profile;
  return descriptions[level];
});
</script>

<template>
  <div class="field">
    <label for="post-visibility"
      ><Users :size="16" aria-hidden="true" /> Who can see this post?
      <span class="field__required">(required)</span></label
    >
    <select
      id="post-visibility"
      v-model="audience"
      required
      aria-describedby="audience-info audience-error"
      :aria-invalid="error ? 'true' : undefined"
    >
      <option value="" disabled>Choose an audience</option>
      <option v-for="(_, level) in descriptions" :key="level" :value="level">
        {{ level }}
      </option>
    </select>
    <div id="audience-info" class="field__hint" aria-live="polite">
      <template v-if="review === 'Pending' || review === 'Rejected'">
        <strong v-if="review === 'Rejected'"
          >The photo will stay rejected. Replace it for a new review.</strong
        >
        <strong v-else-if="replacing && original?.imageReviewStatus === 'Approved'">
          Replacing this photo takes the whole post out of public view during review.
        </strong>
        <strong v-else>The entire post will be limited during photo review.</strong>
        {{ temporaryAudience }} After approval, anyone can see it, even if your profile is Private.
      </template>
      <template v-else-if="audience === 'Public' && removing">
        Removing the photo makes the remaining text and catch details public immediately, even if
        your profile is Private.
      </template>
      <template v-else-if="audience">{{ descriptions[audience] }}</template>
    </div>
    <p id="audience-error" class="field__error" role="alert">{{ error }}</p>
  </div>
</template>

<style scoped>
select {
  font: inherit;
  padding: 0.5rem;
  border: 1px solid var(--color-border);
  border-radius: 4px;
  background: white;
  color: inherit;
}
label svg {
  vertical-align: middle;
}
</style>
