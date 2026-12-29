<script setup lang="ts">
import { nextTick, ref } from "vue";
import { ApiError } from "@/api/client";
import { getProfile, removeAvatar, uploadAvatar } from "@/api/profiles";
import { usePageSignal } from "@/composables/usePageSignal";
import { useAuthStore } from "@/stores/auth";
import ImageField from "./ImageField.vue";
import UserAvatar from "./UserAvatar.vue";

const props = defineProps<{ handle: string; initialUrl: string | null }>();
const auth = useAuthStore();
const signal = usePageSignal();
const url = ref(props.initialUrl);
const file = ref<File | null>(null);
const busy = ref(false);
const error = ref("");
const status = ref("");

function clearMessages() {
  status.value = "";
  error.value = "";
}

async function save(remove: boolean) {
  if (busy.value) return;
  clearMessages();
  if (!remove && !file.value) {
    error.value = "Choose an avatar to upload.";
    document.getElementById("avatar-file")?.focus();
    return;
  }

  busy.value = true;
  try {
    if (remove) await removeAvatar(signal);
    else if (file.value) await uploadAvatar(file.value, signal);
    if (signal.aborted) return;
    file.value = null;
    status.value = remove ? "Avatar removed." : "Avatar uploaded.";
    const profile = await getProfile(props.handle, signal);
    if (signal.aborted) return;
    url.value = profile.avatarUrl ? `${profile.avatarUrl}?v=${Date.now()}` : null;
    auth.setAvatar(url.value);
  } catch (err) {
    if (signal.aborted) return;
    if (status.value) {
      error.value = "Could not refresh the avatar. Reload to see the change.";
    } else if (err instanceof ApiError && err.status === 413) {
      error.value = "Choose a file up to 5 MiB.";
    } else {
      error.value =
        (err instanceof ApiError && err.fieldErrors.image?.[0]) ||
        "Could not update your avatar. Try again.";
    }
  } finally {
    busy.value = false;
    if (error.value || remove) {
      await nextTick();
      if (!signal.aborted) document.getElementById("avatar-file")?.focus();
    }
  }
}
</script>

<template>
  <section class="social-section" aria-labelledby="avatar-heading">
    <h2 id="avatar-heading">Avatar</h2>
    <div class="social-actions">
      <UserAvatar :size="64" :src="url" />
      <strong>@{{ handle }}</strong>
    </div>
    <p>Your avatar is public, even if your profile is Private.</p>
    <form class="form" novalidate @submit.prevent="save(false)">
      <fieldset :disabled="busy">
        <ImageField
          id="avatar-file"
          v-model="file"
          label="New avatar"
          required
          :error="error"
          @update:model-value="clearMessages"
        />
        <div class="social-actions">
          <button class="button" type="submit">Upload avatar</button>
          <button v-if="url" class="button button--ghost" type="button" @click="save(true)">
            Remove avatar
          </button>
        </div>
      </fieldset>
    </form>
    <p role="status">{{ busy ? "Updating avatar…" : status }}</p>
  </section>
</template>

<style scoped>
fieldset {
  display: grid;
  min-width: 0;
  padding: 0;
  margin: 0;
  border: none;
  gap: 0.75rem;
}
</style>
