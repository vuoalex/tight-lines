<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, ref, useTemplateRef, watch } from "vue";
import { RouterLink, useRoute, useRouter } from "vue-router";
import { Lock, Pencil } from "lucide-vue-next";
import PostList from "@/components/PostList.vue";
import UserAvatar from "@/components/UserAvatar.vue";
import ProfileActions, { type ProfileAction } from "@/components/ProfileActions.vue";
import { ApiError } from "@/api/client";
import { getProfile, type Profile } from "@/api/profiles";
import * as social from "@/api/social";
import { useAuthStore } from "@/stores/auth";
import { usePostListsStore } from "@/stores/postLists";

const route = useRoute();
const router = useRouter();
const auth = useAuthStore();
const lists = usePostListsStore();
const handle = computed(() => String(route.params.handle));

const profile = ref<Profile | null>(null);
const state = ref<"loading" | "ready" | "not-found" | "error">("loading");
const busy = ref(false);
const status = ref("");
const errorMessage = ref("");
const heading = useTemplateRef("heading");
// Each successful profile load confirms access again and starts a fresh post list.
const postsVersion = ref(0);
const showPosts = ref(false);
let recheckedProfile = false;
let generation = 0;

const memberSince = computed(() =>
  profile.value?.createdAt
    ? new Intl.DateTimeFormat("en", { dateStyle: "long" }).format(new Date(profile.value.createdAt))
    : null,
);

async function load(current: number) {
  try {
    const result = await getProfile(handle.value);
    if (current !== generation) return;
    // A failed logout request can leave a cookie after the local session is cleared.
    if (!auth.user && (result.isOwner || result.relationship)) {
      state.value = "error";
      return;
    }
    profile.value = result;
    state.value = "ready";
    postsVersion.value++;
    showPosts.value = !result.isRestricted;
    document.title = `@${result.handle} – Tight Lines`;
  } catch (error) {
    if (current !== generation) return;
    profile.value = null;
    state.value = error instanceof ApiError && error.status === 404 ? "not-found" : "error";
  }
}

// Invalidate both reads and pending actions when the viewer or the profile changes.
watch(
  [handle, () => auth.user?.id],
  async () => {
    profile.value = null;
    state.value = "loading";
    busy.value = false;
    status.value = "";
    errorMessage.value = "";
    recheckedProfile = false;
    showPosts.value = false;
    const current = ++generation;
    await load(current);
    if (current !== generation || showPosts.value) return;
    // Back left the focus to a saved list, but this viewer can no longer open it.
    if (lists.takeSaved()) await focusHeadingIfLost();
  },
  { immediate: true },
);
onBeforeUnmount(() => generation++);

async function focusHeadingIfLost() {
  await nextTick();
  if (document.activeElement === document.body) heading.value?.focus();
}

// The viewer probably lost access after the profile loaded, so check the profile again.
// If the posts are still missing after that, leave the next attempt to "Try again" in the list.
async function onPostsNotFound() {
  if (recheckedProfile) {
    recheckedProfile = false;
    return;
  }
  recheckedProfile = true;
  const current = generation;
  showPosts.value = false;
  await load(current);
  if (current === generation) await focusHeadingIfLost();
}

async function act(action: ProfileAction) {
  if (!profile.value?.relationship || busy.value) return;
  const { id, handle } = profile.value;
  const current = generation;
  const actions = {
    follow: () => social.follow(id),
    unfollow: () => social.unfollow(id),
    request: () => social.requestFriend(id),
    accept: () => social.acceptFriend(id),
    decline: () => social.removeFriendship(id, "decline"),
    cancel: () => social.removeFriendship(id, "cancel"),
    unfriend: () => social.removeFriendship(id, "unfriend"),
    block: () => social.block(id),
  };
  busy.value = true;
  errorMessage.value = "";
  status.value = "";
  try {
    await actions[action]();
    if (current !== generation) return;
    if (action === "block") {
      profile.value = null;
      await router.push({ name: "settings", hash: "#blocked-users" });
      return;
    }
    await load(current);
    if (current !== generation || !profile.value) return;
    const messages = {
      follow: `You’re following @${handle}.`,
      unfollow: `You’ve unfollowed @${handle}.`,
      request:
        profile.value.relationship?.friendshipState === "Friends"
          ? "Friend request accepted."
          : "Friend request sent.",
      accept: "Friend request accepted.",
      decline: "Friend request declined.",
      cancel: "Friend request canceled.",
      unfriend: `You’ve unfriended @${handle}.`,
    };
    status.value = messages[action];
  } catch (error) {
    if (current !== generation) return;
    if (error instanceof ApiError && (error.status === 409 || error.status === 404)) {
      errorMessage.value =
        error.status === 409 ? error.title : "This profile is no longer available.";
      await load(current);
    } else {
      errorMessage.value = "Could not update this relationship. Please try again.";
    }
  } finally {
    if (current === generation) {
      busy.value = false;
      await focusHeadingIfLost();
    }
  }
}
</script>

<template>
  <div class="page page--wide">
    <div class="surface profile-summary">
      <div class="profile-header">
        <UserAvatar :size="80" :src="profile?.avatarUrl" />
        <div>
          <!-- Rendered straight away (with the handle) so route-change focus has a target. -->
          <h1 ref="heading" tabindex="-1">{{ profile?.displayName ?? `@${handle}` }}</h1>
          <p v-if="profile" class="profile-header__handle">@{{ profile.handle }}</p>
        </div>
      </div>

      <p v-if="state === 'loading'" role="status">Loading profile…</p>

      <template v-else-if="state === 'ready' && profile">
        <p v-if="profile.isRestricted" class="muted">
          <Lock :size="16" aria-hidden="true" />
          This profile is restricted.
        </p>
        <template v-else>
          <p v-if="profile.bio?.trim()" class="bio">{{ profile.bio }}</p>
          <p v-if="memberSince && profile.createdAt" class="muted">
            Member since <time :datetime="profile.createdAt">{{ memberSince }}</time>
          </p>
        </template>

        <p v-if="profile.isOwner">
          <RouterLink :to="{ name: 'settings' }" class="button button--ghost">
            <Pencil :size="16" aria-hidden="true" />
            Edit profile
          </RouterLink>
        </p>
        <ProfileActions
          v-else-if="profile.relationship"
          :relationship="profile.relationship"
          :handle="profile.handle"
          :busy="busy"
          @act="act"
        />
      </template>
      <template v-else-if="state === 'not-found'">
        <p>No user found with this handle.</p>
        <p><RouterLink :to="{ name: 'gallery' }">Browse the gallery</RouterLink></p>
      </template>
      <div v-else class="alert" role="alert">
        Could not load this profile. Please try again later.
      </div>
      <p v-if="errorMessage" class="alert" role="alert">{{ errorMessage }}</p>
      <p role="status">{{ status }}</p>
    </div>
    <section
      v-if="state === 'ready' && profile && showPosts"
      class="posts-section"
      aria-labelledby="posts-heading"
    >
      <h2 id="posts-heading">Posts</h2>
      <PostList
        :key="postsVersion"
        :list="`/api/profiles/${encodeURIComponent(profile.handle)}/posts`"
        :heading-level="3"
        @not-found="onPostsNotFound"
      >
        <template #empty>
          <template v-if="profile.isOwner">
            <p>You haven’t posted yet.</p>
            <RouterLink class="button" :to="{ name: 'new-post' }">New post</RouterLink>
          </template>
          <p v-else>No posts to show.</p>
        </template>
      </PostList>
    </section>
  </div>
</template>
<style scoped>
.profile-summary > p:last-child:empty {
  margin: 0;
}
.posts-section {
  margin-top: 1.5rem;
}

.profile-header {
  display: flex;
  gap: 1rem;
  align-items: center;
  overflow-wrap: anywhere;
}

.profile-header h1 {
  margin: 0;
}

.profile-header__handle {
  margin: 0;
  color: var(--color-muted);
}

.bio {
  white-space: pre-line;
}

.muted {
  display: flex;
  gap: 0.375rem;
  align-items: center;
  color: var(--color-muted);
}

.button {
  text-decoration: none;
}
</style>
