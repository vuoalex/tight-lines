<script setup lang="ts">
import { onMounted, onUnmounted, ref, useTemplateRef, watch } from "vue";
import { RouterLink, useRoute, useRouter } from "vue-router";
import { ChevronDown, LogOut, Settings, ShieldCheck, UserRound } from "lucide-vue-next";
import { useAuthStore, type CurrentUser } from "@/stores/auth";
import UserAvatar from "./UserAvatar.vue";

defineProps<{ user: CurrentUser }>();
const auth = useAuthStore();
const route = useRoute();
const router = useRouter();
const root = useTemplateRef("root");
const trigger = useTemplateRef("trigger");
const open = ref(false);
let pinned = false;

function close() {
  open.value = false;
  pinned = false;
}

function toggle() {
  // A click after hovering keeps the panel open until explicitly dismissed.
  if (pinned) return close();
  pinned = true;
  open.value = true;
}

function leave(event: PointerEvent) {
  if (event.pointerType === "mouse" && !pinned && !root.value?.contains(document.activeElement))
    close();
}

function dismissOutside(event: Event) {
  if (event.target instanceof Node && !root.value?.contains(event.target)) close();
}

function escape(event: KeyboardEvent) {
  if (!open.value || event.key !== "Escape") return;
  if (root.value?.contains(document.activeElement)) trigger.value?.focus();
  close();
}

onMounted(() => {
  document.addEventListener("pointerdown", dismissOutside);
  document.addEventListener("focusin", dismissOutside);
  document.addEventListener("keydown", escape);
});
onUnmounted(() => {
  document.removeEventListener("pointerdown", dismissOutside);
  document.removeEventListener("focusin", dismissOutside);
  document.removeEventListener("keydown", escape);
});
watch(() => route.fullPath, close);

async function onLogout() {
  close();
  await auth.logout();
  if (route.meta.requiresAuth || route.meta.requiresAdmin) {
    await router.replace({ name: "gallery" });
  }
}
</script>

<template>
  <div
    ref="root"
    class="account"
    @pointerenter="open = open || $event.pointerType === 'mouse'"
    @pointerleave="leave"
  >
    <button
      ref="trigger"
      class="trigger"
      type="button"
      :aria-label="`Account for @${user.handle}`"
      :aria-expanded="open"
      aria-controls="account-links"
      @click="toggle"
    >
      <UserAvatar :size="38" :src="auth.avatarUrl" />
      <ChevronDown :size="16" aria-hidden="true" />
    </button>
    <div v-show="open" id="account-links" class="dropdown">
      <div class="panel">
        <RouterLink :to="{ name: 'profile', params: { handle: user.handle } }" @click="close">
          <UserRound :size="19" aria-hidden="true" /> My profile
        </RouterLink>
        <RouterLink :to="{ name: 'settings' }" @click="close">
          <Settings :size="19" aria-hidden="true" /> Settings
        </RouterLink>
        <RouterLink v-if="auth.isAdmin" :to="{ name: 'admin' }" @click="close">
          <ShieldCheck :size="19" aria-hidden="true" /> Moderation
        </RouterLink>
        <button type="button" @click="onLogout">
          <LogOut :size="19" aria-hidden="true" /> Log out
        </button>
      </div>
    </div>
  </div>
</template>

<style scoped>
.account {
  position: relative;
}
button {
  background: transparent;
  cursor: pointer;
  font: inherit;
  color: inherit;
  border: none;
  padding: 0;
}
.trigger {
  display: flex;
  align-items: center;
  justify-content: center;
  min-height: 2.75rem;
  gap: 0.375rem;
  color: var(--color-accent);
  border-radius: 1.5rem;
}
.trigger[aria-expanded="true"] > svg {
  transform: rotate(180deg);
}
/* Padding bridges the gap between the avatar and the panel on hover. */
.dropdown {
  position: absolute;
  top: 100%;
  right: 0;
  width: min(16rem, 90vw);
  padding-top: 0.625rem;
}
.panel {
  background: var(--color-surface);
  border: 1px solid var(--color-divider);
  border-radius: 0.875rem;
  box-shadow: 0 10px 32px rgb(0 42 38 / 14%);
  padding: 0.5rem;
  max-height: calc(100dvh - var(--header-height) - var(--bottom-nav) - 1rem);
  overflow: auto;
}
.panel a,
.panel button {
  display: flex;
  align-items: center;
  gap: 0.75rem;
  padding: 0.625rem 0.75rem;
  min-height: 2.75rem;
  border-radius: 0.5rem;
  text-decoration: none;
  color: var(--color-text);
  font-size: 0.9375rem;
  font-weight: 650;
}
.panel button {
  width: 100%;
  color: var(--color-error);
}
.panel a:is(:hover, [aria-current]) {
  background: var(--color-sage);
}
.panel button:hover {
  background: var(--color-error-bg);
}
</style>
