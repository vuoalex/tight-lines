<script setup lang="ts">
import { ref } from "vue";
import { RouterLink } from "vue-router";
import { ApiError } from "@/api/client";
import { acceptFriend, getRequests, removeFriendship, type SocialUser } from "@/api/social";
import { useSocialList } from "@/composables/useSocialList";

const { data, loading, failed, saving, status, section, load, rememberRow } =
  useSocialList(getRequests);
const errorMessage = ref("");
const lists = [
  { direction: "incoming", label: "Incoming" },
  { direction: "outgoing", label: "Outgoing" },
] as const;

async function respond(user: SocialUser, action: "accept" | "decline" | "cancel") {
  if (saving.value || loading.value) return;
  const restoreFocus = rememberRow();
  saving.value = true;
  status.value = "";
  errorMessage.value = "";
  try {
    if (action === "accept") await acceptFriend(user.id);
    else await removeFriendship(user.id, action);
    status.value = {
      accept: `You’re now friends with @${user.handle}.`,
      decline: `Declined the request from @${user.handle}.`,
      cancel: `Canceled the request to @${user.handle}.`,
    }[action];
    await load();
  } catch (error) {
    if (error instanceof ApiError && (error.status === 409 || error.status === 404)) {
      errorMessage.value = "This request is no longer available. Check the updated list.";
      await load();
    } else {
      errorMessage.value = "Could not update the request. Please try again.";
    }
  } finally {
    saving.value = false;
    await restoreFocus();
  }
}
</script>

<template>
  <section ref="section" class="social-section" aria-labelledby="friend-requests">
    <h2 id="friend-requests" tabindex="-1">Friend requests</h2>
    <p role="status">{{ loading ? "Loading requests…" : status }}</p>
    <p v-if="errorMessage" class="alert" role="alert">{{ errorMessage }}</p>
    <template v-if="failed">
      <p class="alert" role="alert">Could not load friend requests.</p>
      <button type="button" class="button button--ghost retry" @click="load">Try again</button>
    </template>
    <template v-else-if="data">
      <div v-for="{ direction, label } in lists" :key="direction">
        <h3>{{ label }}</h3>
        <p v-if="!data[direction].length" class="social-empty">No {{ direction }} requests.</p>
        <ul v-else class="social-list">
          <li v-for="user in data[direction]" :key="user.id">
            <RouterLink :to="{ name: 'profile', params: { handle: user.handle } }">
              <template v-if="user.displayName !== user.handle">{{ user.displayName }} </template>
              @{{ user.handle }}
            </RouterLink>
            <div class="social-actions">
              <template v-if="direction === 'incoming'">
                <button
                  class="button"
                  type="button"
                  :disabled="saving"
                  :aria-label="`Accept request from @${user.handle}`"
                  @click="respond(user, 'accept')"
                >
                  Accept
                </button>
                <button
                  class="button button--ghost"
                  type="button"
                  :disabled="saving"
                  :aria-label="`Decline request from @${user.handle}`"
                  @click="respond(user, 'decline')"
                >
                  Decline
                </button>
              </template>
              <button
                v-else
                class="button button--ghost"
                type="button"
                :disabled="saving"
                :aria-label="`Cancel request to @${user.handle}`"
                @click="respond(user, 'cancel')"
              >
                Cancel request
              </button>
            </div>
          </li>
        </ul>
      </div>
    </template>
  </section>
</template>
