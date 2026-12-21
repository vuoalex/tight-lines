<script setup lang="ts">
import { ref } from "vue";
import { Ban, UserPlus } from "lucide-vue-next";
import type { Relationship } from "@/api/social";
import ConfirmRelationship from "./ConfirmRelationship.vue";

defineProps<{ handle: string; relationship: Relationship; busy: boolean }>();
export type ProfileAction =
  "follow" | "unfollow" | "request" | "cancel" | "accept" | "decline" | "unfriend" | "block";
const emit = defineEmits<{ act: [action: ProfileAction] }>();
const confirmation = ref<"Block" | "Unfriend" | null>(null);

function confirm() {
  emit("act", confirmation.value === "Block" ? "block" : "unfriend");
  confirmation.value = null;
}
</script>

<template>
  <p v-if="relationship.friendshipState === 'IncomingPending'">
    @{{ handle }} sent you a friend request.
  </p>
  <p v-else-if="relationship.friendshipState === 'Friends'">You’re friends.</p>

  <div class="social-actions">
    <button
      v-if="relationship.isFollowing"
      type="button"
      class="button button--ghost"
      :disabled="busy"
      @click="emit('act', 'unfollow')"
    >
      Unfollow
    </button>
    <button
      v-else-if="relationship.canFollow"
      type="button"
      class="button"
      :disabled="busy"
      @click="emit('act', 'follow')"
    >
      Follow
    </button>

    <button
      v-if="relationship.friendshipState === 'None'"
      type="button"
      class="button button--ghost"
      :disabled="busy"
      @click="emit('act', 'request')"
    >
      <UserPlus :size="18" aria-hidden="true" /> Add friend
    </button>
    <template v-else-if="relationship.friendshipState === 'IncomingPending'">
      <button type="button" class="button" :disabled="busy" @click="emit('act', 'accept')">
        Accept
      </button>
      <button
        type="button"
        class="button button--ghost"
        :disabled="busy"
        @click="emit('act', 'decline')"
      >
        Decline
      </button>
    </template>
    <button
      v-else-if="relationship.friendshipState === 'OutgoingPending'"
      type="button"
      class="button button--ghost"
      :disabled="busy"
      @click="emit('act', 'cancel')"
    >
      Cancel request
    </button>
    <button
      v-else-if="relationship.friendshipState === 'Friends'"
      type="button"
      class="button button--ghost"
      :disabled="busy"
      @click="confirmation = 'Unfriend'"
    >
      Unfriend
    </button>

    <button
      type="button"
      class="button button--danger button--ghost"
      :disabled="busy"
      @click="confirmation = 'Block'"
    >
      <Ban :size="16" aria-hidden="true" /> Block
    </button>
  </div>
  <ConfirmRelationship
    v-if="confirmation"
    :action="confirmation"
    :handle="handle"
    @cancel="confirmation = null"
    @confirm="confirm"
  />
</template>
