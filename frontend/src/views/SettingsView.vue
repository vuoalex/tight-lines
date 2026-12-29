<script setup lang="ts">
import { onMounted, onUnmounted, reactive, ref, useTemplateRef } from "vue";
import { CircleAlert, Save } from "lucide-vue-next";
import FormField from "@/components/FormField.vue";
import FriendRequests from "@/components/FriendRequests.vue";
import BlockedUsers from "@/components/BlockedUsers.vue";
import AvatarSettings from "@/components/AvatarSettings.vue";
import { usePageSignal } from "@/composables/usePageSignal";
import { getProfile, updateMyProfile, type VisibilityLevel } from "@/api/profiles";
import { useFormErrors } from "@/composables/useFormErrors";
import { useAuthStore } from "@/stores/auth";

// Keep in sync with UpdateProfileRequest.
const DISPLAY_NAME_MAX = 32;
const BIO_MAX = 500;

const VISIBILITY_OPTIONS: {
  value: VisibilityLevel;
  label: string;
  description: string;
  hint?: string;
}[] = [
  {
    value: "Public",
    label: "Public",
    description: "Anyone, including visitors without an account.",
  },
  {
    value: "Followers",
    label: "Followers",
    description: "Your followers and friends.",
    hint: "Anyone can follow you without approval.",
  },
  {
    value: "Friends",
    label: "Friends",
    description: "Only your friends.",
  },
  {
    value: "Private",
    label: "Private",
    description: "Only you.",
    hint: "Existing followers stay, but new people can’t follow you. Your posts keep their own visibility.",
  },
];

const auth = useAuthStore();
const signal = usePageSignal();
const avatarUrl = ref<string | null>(null);
const requestsVersion = ref(0);
const page = useTemplateRef("page");

// The profile and request sections can expand after navigation to the blocked list.
// Keep its heading in view until the user moves focus elsewhere.
const observer = new ResizeObserver(() => {
  const focused = document.activeElement;
  if (focused?.id === "blocked-users") focused.scrollIntoView();
});
onUnmounted(() => observer.disconnect());

const form = reactive({ displayName: "", bio: "", profileVisibility: "Public" as VisibilityLevel });
const loadState = ref<"loading" | "ready" | "error">("loading");
const saving = ref(false);
const statusMessage = ref("");
const {
  fieldErrors,
  formError,
  formRef,
  alertRef,
  reset,
  errorsFor,
  setFromError,
  focusFirstError,
} = useFormErrors();

onMounted(async () => {
  if (page.value) observer.observe(page.value);
  if (!auth.user) return;

  try {
    const profile = await getProfile(auth.user.handle, signal);
    avatarUrl.value = profile.avatarUrl;
    form.displayName = profile.displayName;
    form.bio = profile.bio ?? "";
    form.profileVisibility = profile.profileVisibility ?? "Public";
    loadState.value = "ready";
  } catch {
    loadState.value = "error";
  }
});

function validate(): Record<string, string[]> {
  const errors: Record<string, string[]> = {};

  if (!form.displayName.trim()) errors.displayName = ["Enter a display name."];

  return errors;
}

async function onSubmit() {
  reset();
  statusMessage.value = "";
  fieldErrors.value = validate();

  if (Object.keys(fieldErrors.value).length === 0) {
    saving.value = true;
    try {
      const saved = await updateMyProfile({
        displayName: form.displayName.trim(),
        bio: form.bio.trim() || null,
        profileVisibility: form.profileVisibility,
      });
      if (signal.aborted) return;
      form.displayName = saved.displayName;
      form.bio = saved.bio ?? "";
      auth.setDisplayName(saved.displayName);
      statusMessage.value = "Profile saved.";
      return;
    } catch (error) {
      setFromError(error);
    } finally {
      saving.value = false;
    }
  }

  await focusFirstError();
}
</script>

<template>
  <div ref="page" class="page page--wide surface">
    <h1>Settings</h1>

    <section aria-labelledby="profile-settings-heading">
      <h2 id="profile-settings-heading">Profile</h2>

      <p v-if="loadState === 'loading'" role="status">Loading your profile…</p>
      <div v-else-if="loadState === 'error'" class="alert" role="alert">
        Could not load your profile. Please try again later.
      </div>

      <form v-else ref="formRef" class="form" novalidate @submit.prevent="onSubmit">
        <div v-if="formError" ref="alertRef" class="alert" role="alert" tabindex="-1">
          <CircleAlert :size="20" aria-hidden="true" />
          <span>{{ formError }}</span>
        </div>

        <FormField
          id="settings-display-name"
          v-model="form.displayName"
          label="Display name"
          autocomplete="nickname"
          required
          :maxlength="DISPLAY_NAME_MAX"
          :errors="errorsFor('displayName')"
        />
        <FormField
          id="settings-bio"
          v-model="form.bio"
          label="Bio"
          multiline
          :maxlength="BIO_MAX"
          :errors="errorsFor('bio')"
        />

        <fieldset class="radio-group">
          <legend>Who can see your profile?</legend>
          <div v-for="option in VISIBILITY_OPTIONS" :key="option.value" class="radio-option">
            <input
              :id="`visibility-${option.value}`"
              v-model="form.profileVisibility"
              type="radio"
              name="profileVisibility"
              :value="option.value"
              :aria-describedby="`visibility-${option.value}-description`"
            />
            <label :for="`visibility-${option.value}`">{{ option.label }}</label>
            <p :id="`visibility-${option.value}-description`" class="field__hint">
              {{ option.description }}
              <span v-if="option.hint && form.profileVisibility === option.value">
                {{ option.hint }}
              </span>
            </p>
          </div>
          <p class="field__hint">
            Profile visibility also affects who can see Public posts with pending or rejected
            photos.
          </p>
          <p v-if="errorsFor('profileVisibility').length" class="field__error">
            {{ errorsFor("profileVisibility").join(" ") }}
          </p>
        </fieldset>

        <button type="submit" class="button" :disabled="saving">
          <Save :size="18" aria-hidden="true" />
          {{ saving ? "Saving…" : "Save profile" }}
        </button>

        <!-- Always in the DOM so screen readers announce the message when it appears. -->
        <p role="status" class="status">{{ statusMessage }}</p>
      </form>
    </section>

    <AvatarSettings
      v-if="loadState === 'ready' && auth.user"
      :handle="auth.user.handle"
      :initial-url="avatarUrl"
    />

    <!-- A new block also removes pending requests in either direction. -->
    <FriendRequests :key="requestsVersion" />
    <BlockedUsers @blocked="requestsVersion++" />
  </div>
</template>

<style scoped>
.radio-group {
  display: grid;
  gap: 0.75rem;
  margin: 0;
  padding: 0.75rem 1rem 1rem;
  border: 1px solid var(--color-border);
  border-radius: 0.625rem;
  min-width: 0;
}

.radio-group legend {
  padding: 0 0.25rem;
  font-weight: 600;
}

.radio-option {
  display: grid;
  grid-template-columns: auto 1fr;
  column-gap: 0.5rem;
  align-items: center;
}

.radio-option label {
  cursor: pointer;
  font-weight: 700;
}
.radio-option .field__hint {
  grid-column: 2;
}

.radio-option .field__hint span {
  display: block;
}

.status {
  min-height: 1.5em;
  margin: 0;
}
</style>
