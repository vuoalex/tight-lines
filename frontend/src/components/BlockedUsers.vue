<script setup lang="ts">
import { ref } from "vue";
import { Ban } from "lucide-vue-next";
import { ApiError } from "@/api/client";
import { blockByHandle, getBlocks, unblock, type SocialUser } from "@/api/social";
import { useFormErrors } from "@/composables/useFormErrors";
import { useSocialList } from "@/composables/useSocialList";
import ConfirmRelationship from "./ConfirmRelationship.vue";
import FormField from "./FormField.vue";

const emit = defineEmits<{ blocked: [] }>();
const { data, loading, failed, saving, status, section, load, rememberRow } =
  useSocialList(getBlocks);
const {
  formRef,
  alertRef,
  formError,
  fieldErrors,
  errorsFor,
  focusFirstError,
  setFromError,
  reset,
} = useFormErrors();
const handle = ref("");
const confirming = ref("");
const unblockError = ref("");

async function askToBlock() {
  if (saving.value || loading.value || confirming.value) return;
  reset();
  status.value = "";
  unblockError.value = "";
  const target = handle.value.trim().replace(/^@/, "");
  if (!/^[a-zA-Z0-9_-]{3,20}$/.test(target)) {
    fieldErrors.value.handle = [
      "Enter a handle of 3 to 20 letters, numbers, hyphens, or underscores.",
    ];
    await focusFirstError();
    return;
  }
  confirming.value = target;
}

async function confirmBlock() {
  const target = confirming.value;
  confirming.value = "";
  saving.value = true;
  try {
    await blockByHandle(target);
    handle.value = "";
    status.value = `Blocked @${target}.`;
    emit("blocked");
    await load();
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) {
      fieldErrors.value.handle = ["No user found with this handle."];
    } else {
      setFromError(error);
    }
    await focusFirstError();
    return;
  } finally {
    saving.value = false;
  }
  if (document.activeElement === document.body) formRef.value?.querySelector("input")?.focus();
}

async function removeBlock(user: SocialUser) {
  if (saving.value || loading.value) return;
  const restoreFocus = rememberRow();
  saving.value = true;
  status.value = "";
  unblockError.value = "";
  try {
    await unblock(user.id);
    status.value = `Unblocked @${user.handle}.`;
    await load();
  } catch (error) {
    if (error instanceof ApiError && (error.status === 404 || error.status === 409)) {
      unblockError.value = "This block has changed. Check the updated list.";
      await load();
    } else {
      unblockError.value = "Could not unblock this user. Please try again.";
    }
  } finally {
    saving.value = false;
    await restoreFocus();
  }
}
</script>

<template>
  <section ref="section" class="social-section" aria-labelledby="blocked-users">
    <h2 id="blocked-users" tabindex="-1">Blocked users</h2>
    <p>Block someone by handle even if you can’t open their profile.</p>

    <form ref="formRef" class="form" novalidate @submit.prevent="askToBlock">
      <div v-if="formError" ref="alertRef" class="alert" role="alert" tabindex="-1">
        {{ formError }}
      </div>
      <FormField
        id="block-handle"
        v-model="handle"
        label="Handle"
        required
        autocomplete="off"
        hint="Enter a handle with or without @."
        :errors="errorsFor('handle')"
      />
      <button
        class="button button--danger button--ghost"
        type="submit"
        :disabled="saving || loading"
      >
        <Ban :size="16" aria-hidden="true" /> Block
      </button>
    </form>

    <ConfirmRelationship
      v-if="confirming"
      action="Block"
      :handle="confirming"
      @cancel="confirming = ''"
      @confirm="confirmBlock"
    />

    <p role="status">{{ loading ? "Loading blocked users…" : status }}</p>
    <p v-if="unblockError" class="alert" role="alert">{{ unblockError }}</p>
    <template v-if="failed">
      <p class="alert" role="alert">Could not load blocked users.</p>
      <button type="button" class="button button--ghost retry" :disabled="saving" @click="load">
        Try again
      </button>
    </template>
    <template v-else-if="data">
      <p v-if="!data.length" class="social-empty">You haven’t blocked anyone.</p>
      <ul v-else class="social-list">
        <li v-for="user in data" :key="user.id">
          <span>
            <template v-if="user.displayName !== user.handle">{{ user.displayName }} </template>
            @{{ user.handle }}
          </span>
          <button
            type="button"
            class="button button--ghost"
            :disabled="saving"
            :aria-label="`Unblock @${user.handle}`"
            @click="removeBlock(user)"
          >
            Unblock
          </button>
        </li>
      </ul>
    </template>
  </section>
</template>

<style scoped>
form > button {
  justify-self: start;
}
</style>
