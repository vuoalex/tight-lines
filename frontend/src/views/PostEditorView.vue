<script setup lang="ts">
import { computed, reactive, ref, useTemplateRef, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import { Camera, Fish, Save } from "lucide-vue-next";
import { ApiError } from "@/api/client";
import { getPost, savePost, type OwnPost, type PostDraft } from "@/api/posts";
import { getProfile, type VisibilityLevel } from "@/api/profiles";
import FormField from "@/components/FormField.vue";
import ImageField from "@/components/ImageField.vue";
import PostAudience from "@/components/PostAudience.vue";
import PostUnavailable from "@/components/PostUnavailable.vue";
import { useFormErrors } from "@/composables/useFormErrors";
import { usePageSignal } from "@/composables/usePageSignal";
import { pageStatus } from "@/router";
import { useAuthStore } from "@/stores/auth";
import { usePostListsStore } from "@/stores/postLists";

const route = useRoute();
const router = useRouter();
const user = useAuthStore().user;
const lists = usePostListsStore();
const signal = usePageSignal();
const id = route.params.id ? Number(route.params.id) : null;
const original = ref<OwnPost | null>(null);
const profile = ref<VisibilityLevel | null>(null);
const profileFailed = ref(false);
const state = ref<"loading" | "ready" | "unavailable" | "error">(id === null ? "ready" : "loading");
const saving = ref(false);
const conflict = ref(false);
const catchDetails = useTemplateRef("catchDetails");
const draft = reactive<PostDraft>({
  text: "",
  species: "",
  weight: "",
  location: "",
  eventDate: "",
  imageAltText: "",
  visibility: "",
});
const {
  formRef,
  alertRef,
  fieldErrors,
  formError,
  errorsFor,
  reset,
  setFromError,
  focusFirstError,
} = useFormErrors();

const file = ref<File | null>(null);
const removing = ref(false);
const preview = ref("");
const imageFailed = ref(false);
const imageUrl = computed(() => {
  if (file.value) return preview.value;
  if (removing.value || !original.value?.imageUrl) return "";
  return `${original.value.imageUrl}?v=${original.value.version}`;
});
const hasImage = computed(() => !!file.value || !!imageUrl.value);
const descriptionHint = computed(() => {
  const hint =
    "Help people who can’t see the photo. For example, “A campfire by a lake at sunset.”";
  if (draft.visibility === "Public" && !draft.text.trim() && !draft.species.trim()) {
    return hint + " The gallery will use this description as the caption.";
  }
  return hint;
});

watch(file, (photo, _, onCleanup) => {
  preview.value = "";
  if (!photo || photo.size > 5 * 1024 * 1024) return;
  const url = URL.createObjectURL(photo);
  preview.value = url;
  onCleanup(() => URL.revokeObjectURL(url));
});
watch(imageUrl, () => {
  imageFailed.value = false;
});

function changePhoto(photo: File | null, remove = false) {
  // A replacement needs its own photo description.
  draft.imageAltText = photo ? "" : (original.value?.imageAltText ?? "");
  file.value = photo;
  removing.value = remove;
  if (hasImage.value && !draft.text.trim()) delete fieldErrors.value.text;
  delete fieldErrors.value.image;
  delete fieldErrors.value.imageAltText;
  if (!photo) document.getElementById("post-image")?.focus();
}

async function loadProfile(handle: string) {
  try {
    const result = await getProfile(handle, signal);
    if (signal.aborted) return;
    profile.value = result.profileVisibility;
    if (id === null && !draft.visibility) draft.visibility = profile.value ?? "";
    profileFailed.value = !profile.value;
  } catch {
    profileFailed.value = true;
  }
}

async function loadPost(postId: number) {
  try {
    const post = await getPost(postId, signal);
    if (signal.aborted) return;
    if (!post.isOwner || post.author.id !== user?.id) {
      state.value = "unavailable";
      return;
    }
    original.value = post;
    draft.text = post.text;
    draft.visibility = post.visibility;
    draft.species = post.species ?? "";
    draft.weight = post.weight?.toString() ?? "";
    draft.location = post.location ?? "";
    draft.eventDate = post.eventDate ?? "";
    draft.imageAltText = post.imageAltText ?? "";
    state.value = "ready";
  } catch (err) {
    if (err instanceof ApiError && err.status === 404) {
      state.value = "unavailable";
      lists.removePost(postId);
    } else {
      state.value = "error";
    }
  }
}

if (user) {
  void loadProfile(user.handle);
  if (id !== null) void loadPost(id);
}

function validate() {
  const errors: Record<string, string[]> = {};
  if (!hasImage.value && !draft.text.trim()) errors.text = ["Write a few words or add a photo."];
  if (!draft.visibility) errors.visibility = ["Choose who can see this post."];
  if (file.value && file.value.size > 5 * 1024 * 1024)
    errors.image = ["Choose a file up to 5 MiB."];
  if (hasImage.value && !draft.imageAltText.trim())
    errors.imageAltText = ["Describe what’s in the photo."];
  const date = formRef.value?.querySelector<HTMLInputElement>("#post-date");
  if (date?.validity.badInput) {
    errors.eventDate = ["Enter a complete date."];
  } else if (draft.eventDate && new Date(draft.eventDate + "T00:00:00") > new Date()) {
    errors.eventDate = ["Choose today or an earlier date."];
  }
  return errors;
}

async function submit() {
  if (saving.value || conflict.value) return;
  reset();
  fieldErrors.value = validate();
  if (Object.keys(fieldErrors.value).length) return focusFirstError();
  saving.value = true;
  try {
    const saved = await savePost(
      { ...draft, imageAltText: hasImage.value ? draft.imageAltText : "" },
      original.value,
      file.value,
      removing.value,
      signal,
    );
    if (signal.aborted) return;
    const failure = await router.push({ name: "post", params: { id: saved.id } });
    if (!failure) pageStatus.value = original.value ? "Changes saved." : "Post created.";
    return;
  } catch (err) {
    if (signal.aborted) return;
    if (err instanceof ApiError && err.status === 409) {
      conflict.value = true;
      formError.value =
        "This post changed while you were editing. Reloading the latest version will discard your draft.";
    } else if (err instanceof ApiError && err.status === 404) {
      state.value = "unavailable";
    } else if (err instanceof ApiError && err.status === 413) {
      fieldErrors.value.image = ["Choose a file up to 5 MiB."];
    } else {
      setFromError(err);
    }
  } finally {
    saving.value = false;
  }
  // Reveal any invalid catch field before moving focus to it.
  if (catchDetails.value && (fieldErrors.value.species || fieldErrors.value.weight)) {
    catchDetails.value.open = true;
  }
  await focusFirstError();
}

function reload() {
  window.location.reload();
}
</script>

<template>
  <div class="page page--wide surface">
    <h1>{{ id === null ? "New post" : "Edit post" }}</h1>
    <p v-if="state === 'loading'" role="status">Loading post…</p>
    <PostUnavailable v-else-if="state === 'unavailable'" />
    <p v-else-if="state === 'error'" class="alert" role="alert">
      Could not load this post. Please try again.
    </p>
    <form v-else-if="user" ref="formRef" class="form" novalidate @submit.prevent="submit">
      <div v-if="formError" ref="alertRef" class="alert" role="alert" tabindex="-1">
        {{ formError }}
        <button v-if="conflict" type="button" class="button button--ghost" @click="reload">
          Discard draft and reload
        </button>
      </div>
      <fieldset class="fields" :disabled="saving">
        <FormField
          id="post-text"
          v-model="draft.text"
          label="What would you like to share?"
          :required="!hasImage"
          :hint="hasImage ? 'Optional with a photo.' : 'You can add a photo instead.'"
          multiline
          :maxlength="2000"
          :errors="errorsFor('text')"
        />

        <section aria-labelledby="photo-heading">
          <h2 id="photo-heading">
            <Camera :size="20" aria-hidden="true" /> Photo
            <span class="field__required">(optional)</span>
          </h2>
          <img
            v-if="imageUrl && !imageFailed"
            :key="imageUrl"
            :src="imageUrl"
            :alt="draft.imageAltText.trim() || 'Photo preview'"
            @error="imageFailed = true"
          />
          <p v-if="imageFailed" role="alert">Photo preview unavailable.</p>
          <ImageField
            id="post-image"
            :model-value="file"
            :label="original?.imageUrl ? 'Choose a replacement' : 'Choose a photo'"
            :error="errorsFor('image').join(' ')"
            @update:model-value="changePhoto"
          />
          <div v-if="file || original?.imageUrl" class="social-actions">
            <button
              v-if="file"
              type="button"
              class="button button--ghost"
              @click="changePhoto(null)"
            >
              Undo selection
            </button>
            <button
              v-if="original?.imageUrl && !removing"
              type="button"
              class="button button--ghost"
              @click="changePhoto(null, true)"
            >
              Remove photo
            </button>
            <template v-if="removing">
              <span role="status">Photo will be removed.</span>
              <button type="button" class="button button--ghost" @click="changePhoto(null)">
                Undo removal
              </button>
            </template>
          </div>
          <FormField
            v-if="hasImage"
            id="post-alt"
            v-model="draft.imageAltText"
            label="Describe your photo"
            :hint="descriptionHint"
            required
            :maxlength="250"
            :errors="errorsFor('imageAltText')"
          />
        </section>

        <section aria-label="Date and location" class="pair">
          <FormField
            id="post-date"
            v-model="draft.eventDate"
            label="Date"
            type="date"
            hint="When did this happen?"
            :errors="errorsFor('eventDate')"
          />
          <FormField
            id="post-location"
            v-model="draft.location"
            label="Location"
            hint="Everyone who can see this post can read this location."
            :maxlength="120"
            :errors="errorsFor('location')"
          />
        </section>

        <details ref="catchDetails" :open="!!(original?.species || original?.weight)">
          <summary>
            <Fish :size="20" aria-hidden="true" /> Catch details
            <span class="field__required">(optional)</span>
          </summary>
          <div class="pair">
            <FormField
              id="post-species"
              v-model="draft.species"
              label="Species"
              :maxlength="80"
              :errors="errorsFor('species')"
            />
            <FormField
              id="post-weight"
              v-model="draft.weight"
              label="Weight (kg)"
              hint="Up to 3 decimals, e.g. 2.375"
              :errors="errorsFor('weight')"
            />
          </div>
        </details>

        <section aria-label="Sharing">
          <p v-if="profileFailed" class="field__hint" role="alert">
            Could not load your profile. Check your audience before saving.
          </p>
          <PostAudience
            v-model="draft.visibility"
            :profile="profile"
            :original="original"
            :replacing="!!file"
            :removing="removing"
            :error="errorsFor('visibility').join(' ')"
          />
          <div class="social-actions">
            <button class="button" type="submit" :disabled="conflict">
              <Save :size="18" aria-hidden="true" />
              {{ saving ? "Saving…" : original ? "Save changes" : "Create post" }}
            </button>
            <RouterLink
              :to="
                original
                  ? { name: 'post', params: { id: original.id } }
                  : { name: 'profile', params: { handle: user.handle } }
              "
              >Cancel</RouterLink
            >
          </div>
        </section>
      </fieldset>
    </form>
  </div>
</template>

<style scoped>
.fields,
section,
.pair {
  display: grid;
  gap: 1rem;
  min-width: 0;
}
.pair {
  align-items: start;
}
.fields {
  margin: 0;
  padding: 0;
  border: none;
}
section,
details {
  border-top: 1px solid var(--color-divider);
  padding-top: 1rem;
}
summary {
  cursor: pointer;
  font-size: 1.125rem;
  font-weight: 700;
}
summary svg {
  vertical-align: middle;
  margin-right: 0.25rem;
}
details .pair {
  margin-top: 1rem;
}
h2 {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  font-size: 1.125rem;
  margin: 0;
}
img {
  width: 100%;
  max-height: 22rem;
  object-fit: contain;
  background: var(--color-page);
}
.alert {
  flex-wrap: wrap;
}
@media (min-width: 32rem) {
  .pair {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}
</style>
