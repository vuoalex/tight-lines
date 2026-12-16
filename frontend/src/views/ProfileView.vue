<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import { Lock, Pencil } from 'lucide-vue-next'
import UserAvatar from '@/components/UserAvatar.vue'
import { ApiError } from '@/api/client'
import { getProfile, type Profile } from '@/api/profiles'

const route = useRoute()
const handle = computed(() => String(route.params.handle))

const profile = ref<Profile | null>(null)
const state = ref<'loading' | 'ready' | 'not-found' | 'error'>('loading')

const memberSince = computed(() =>
  profile.value?.createdAt
    ? new Intl.DateTimeFormat('en', { dateStyle: 'long' }).format(new Date(profile.value.createdAt))
    : null,
)

async function load(requested: string) {
  state.value = 'loading'
  profile.value = null
  try {
    const result = await getProfile(requested)
    if (requested !== handle.value) return
    profile.value = result
    state.value = 'ready'
    document.title = `@${result.handle} – Tight Lines`
  } catch (error) {
    if (requested !== handle.value) return
    state.value = error instanceof ApiError && error.status === 404 ? 'not-found' : 'error'
  }
}

// The same component is reused when going from one profile to another.
watch(handle, load, { immediate: true })
</script>

<template>
  <div class="page">
    <div class="profile-header">
      <UserAvatar :size="64" />
      <div>
        <!-- Rendered straight away (with the handle) so route-change focus has a target. -->
        <h1>{{ profile?.displayName ?? `@${handle}` }}</h1>
        <p v-if="profile" class="profile-header__handle">@{{ profile.handle }}</p>
      </div>
    </div>

    <p v-if="state === 'loading'" role="status">Loading profile…</p>

    <template v-else-if="state === 'ready' && profile">
      <p v-if="profile.isRestricted" class="muted">
        <Lock :size="16" aria-hidden="true" />
        This profile is private.
      </p>
      <template v-else>
        <p v-if="profile.bio" class="bio">{{ profile.bio }}</p>
        <p v-else class="muted">No bio yet.</p>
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
    </template>

    <template v-else-if="state === 'not-found'">
      <p>No angler with this handle.</p>
      <p><RouterLink :to="{ name: 'home' }">Go to the home page</RouterLink></p>
    </template>

    <div v-else class="alert" role="alert">
      Could not load this profile. Please try again later.
    </div>
  </div>
</template>

<style scoped>
.profile-header {
  display: flex;
  gap: 1rem;
  align-items: center;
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
