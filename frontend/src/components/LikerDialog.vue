<script setup lang="ts">
import { computed, nextTick, onMounted, ref, useId, useTemplateRef } from "vue";
import { RouterLink } from "vue-router";
import { X } from "lucide-vue-next";
import { getLikers } from "@/api/interactions";
import UserAvatar from "@/components/UserAvatar.vue";
import { useInteractionPages } from "@/composables/useInteractionPages";

const props = defineProps<{ postId: number }>();
const emit = defineEmits<{ close: [] }>();

const {
  items: people,
  lastPage,
  loading,
  failed,
  load,
} = useInteractionPages(props.postId, getLikers, ({ likeCount }) => ({ likeCount }));
const titleId = useId();
const dialog = useTemplateRef("dialog");
const title = useTemplateRef("title");
const status = ref("");

const names = new Intl.ListFormat("en-GB", { type: "conjunction" });
const summary = computed(() => {
  const total = lastPage.value?.likeCount ?? 0;
  if (total === 0) return "Nobody likes this post yet.";
  const named = people.value.slice(0, 2).map((person) => person.displayName);
  if (named.length === 0) return `${total} ${total === 1 ? "person" : "people"} liked this post.`;
  // Everyone not named here, whether their name is in the list below or hidden.
  const others = total - named.length;
  if (others > 0) named.push(`${others} ${others === 1 ? "other" : "others"}`);
  return `${names.format(named)} liked this post.`;
});
const anonymous = computed(() => {
  const count = lastPage.value?.anonymousCount ?? 0;
  if (count === 0) return "";
  return count === 1
    ? "1 person’s name isn’t visible to you."
    : `${count} people’s names aren’t visible to you.`;
});

onMounted(() => {
  dialog.value?.showModal();
  void load();
});

async function loadMore() {
  status.value = "";
  const added = await load();
  if (!added) return;
  status.value = added.length === 1 ? "1 more name loaded." : `${added.length} more names loaded.`;
  await nextTick();
  const first = dialog.value?.querySelector<HTMLElement>(`[data-person="${added[0]?.id}"]`);
  (first ?? title.value)?.focus();
}
</script>

<template>
  <dialog ref="dialog" :aria-labelledby="titleId" @close="emit('close')">
    <header>
      <h2 :id="titleId" ref="title" tabindex="-1">Likes</h2>
      <button type="button" class="close" aria-label="Close" autofocus @click="dialog?.close()">
        <X :size="20" aria-hidden="true" />
      </button>
    </header>

    <template v-if="lastPage">
      <p>{{ summary }}</p>
      <p v-if="anonymous" class="anonymous">{{ anonymous }}</p>
      <ul v-if="people.length" class="social-list">
        <li v-for="person in people" :key="person.id">
          <RouterLink
            class="person"
            :data-person="person.id"
            :to="{ name: 'profile', params: { handle: person.handle } }"
          >
            <UserAvatar :size="32" :src="person.avatarUrl" />
            <span>
              <strong>{{ person.displayName }}</strong> @{{ person.handle }}
            </span>
          </RouterLink>
        </li>
      </ul>
    </template>
    <p v-else-if="loading && !failed" role="status">Loading likes…</p>

    <p v-if="failed && !loading" class="alert" role="alert">
      {{ lastPage ? "Could not load more names." : "Could not load who liked this post." }}
    </p>
    <!-- aria-disabled keeps focus on the button while it loads. -->
    <button
      v-if="lastPage?.nextCursor || failed"
      type="button"
      class="button button--ghost"
      :aria-disabled="loading"
      @click="loadMore"
    >
      {{ loading ? "Loading…" : failed ? "Try again" : "Load more" }}
    </button>
    <p class="visually-hidden" role="status">{{ status }}</p>
  </dialog>
</template>

<style scoped>
dialog {
  width: min(25rem, 90vw);
  max-height: 80vh;
  border: 0;
  border-radius: 0.5rem;
  padding: 1.5rem;
  color: var(--color-text);
  overflow-wrap: anywhere;
}

dialog::backdrop {
  background: rgb(20 30 40 / 45%);
}

header {
  display: flex;
  align-items: center;
  justify-content: space-between;
}

h2 {
  margin: 0;
  font-size: 1.25rem;
}

.close {
  display: inline-grid;
  place-items: center;
  width: 2.75rem;
  height: 2.75rem;
  margin-right: -0.75rem;
  border: 0;
  border-radius: 50%;
  background: transparent;
  color: inherit;
  cursor: pointer;
}

.close:hover {
  background: var(--color-sage);
}

.anonymous {
  color: var(--color-muted);
}

.person {
  display: flex;
  gap: 0.625rem;
  align-items: center;
}
</style>
