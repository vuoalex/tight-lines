<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref, shallowRef, useTemplateRef } from "vue";
import { Flag, History, Images } from "lucide-vue-next";
import { ApiError } from "@/api/client";
import { getQueue, reviewPhoto, type AdminPost, type QueueItem } from "@/api/admin";
import AdminContent from "@/components/AdminContent.vue";
import AdminHistoryEntry from "@/components/AdminHistoryEntry.vue";
import AdminReportGroup from "@/components/AdminReportGroup.vue";
import ModerationDialog, { type ModerationAction } from "@/components/ModerationDialog.vue";

const tabs = [
  {
    path: "images/pending",
    label: "Photo review",
    icon: Images,
    empty: "No photos awaiting review",
  },
  { path: "reports", label: "Reports", icon: Flag, empty: "No open reports" },
  { path: "history", label: "History", icon: History, empty: "No decisions yet" },
] as const;
const tab = shallowRef<(typeof tabs)[number]>(tabs[0]);
const items = shallowRef<QueueItem[]>([]);
const cursor = ref<string | null>(null);
const loading = ref(false);
const error = ref("");
const status = ref("");
const heading = useTemplateRef("heading");
const list = useTemplateRef("list");
const action = shallowRef<ModerationAction | null>(null);
let request: AbortController | undefined;
onBeforeUnmount(() => request?.abort());

async function load() {
  if (loading.value) return;
  request = new AbortController();
  const { signal } = request;
  loading.value = true;
  const retrying = !!error.value;
  error.value = "";
  const previous = items.value.length;
  try {
    const page = await getQueue(tab.value.path, cursor.value, signal);
    if (signal.aborted) return;
    items.value = [...items.value, ...page.items];
    cursor.value = page.nextCursor;
    if (previous || retrying) {
      if (previous) status.value = `${page.items.length} more loaded.`;
      await nextTick();
      const firstNew = list.value?.querySelectorAll("h3")[previous];
      (firstNew ?? heading.value)?.focus();
    }
  } catch (err) {
    if (signal.aborted) return;
    error.value =
      err instanceof ApiError && err.status === 403
        ? "You need admin access to view this page."
        : "Could not load this section. Please try again.";
  } finally {
    if (!signal.aborted) loading.value = false;
  }
}

function selectTab(section: (typeof tabs)[number]) {
  tab.value = section;
  reload();
}

function reload(message = "") {
  request?.abort();
  loading.value = false;
  items.value = [];
  cursor.value = null;
  action.value = null;
  status.value = message;
  void load();
  heading.value?.focus();
}

function stale(code: number) {
  reload(
    code === 404
      ? "This item is no longer available."
      : "This decision no longer applies. Review the latest information.",
  );
}

function decide(post: AdminPost, choice: "approve" | "reject" | "remove") {
  const subject = `post #${post.id} by @${post.author.handle}`;
  const submit = reviewPhoto(post, choice);
  if (choice === "approve") {
    action.value = {
      title: `Approve the photo on ${subject}?`,
      description: "The post will become public and appear in the gallery.",
      label: "Approve photo",
      submit,
    };
  } else if (choice === "reject") {
    action.value = {
      title: `Reject the photo on ${subject}?`,
      description:
        "The post stays visible to its current audience. To hide it from everyone, choose Remove post instead. The author will see your reason and note.",
      reasons: "photo",
      label: "Reject photo",
      submit,
    };
  } else {
    action.value = {
      title: `Remove ${subject}?`,
      description:
        "This hides the entire post from everyone, including its current audience, and closes any reports. Only moderators see this reason and note.",
      label: "Remove post",
      reasons: "content",
      danger: true,
      submit,
    };
  }
}

void load();
</script>

<template>
  <div class="page page--wide">
    <h1>Moderation</h1>
    <div class="tabs" role="group" aria-label="Moderation sections">
      <button
        v-for="section in tabs"
        :key="section.path"
        :aria-pressed="tab.path === section.path"
        @click="selectTab(section)"
      >
        <component :is="section.icon" :size="19" aria-hidden="true" />
        {{ section.label }}
      </button>
    </div>

    <h2 tabindex="-1" ref="heading">{{ tab.label }}</h2>
    <div role="status">
      <p v-if="status" class="notice">{{ status }}</p>
      <p v-if="loading">Loading…</p>
      <p v-else-if="!items.length && !error" class="surface empty-state">{{ tab.empty }}</p>
    </div>
    <div ref="list" class="queue">
      <article
        v-for="item in items"
        :key="('kind' in item ? item.kind : 'photo') + item.id"
        class="surface"
      >
        <AdminReportGroup
          v-if="'openCount' in item"
          :group="item"
          @decide="action = $event"
          @stale="stale"
          @reload="reload()"
        />
        <AdminHistoryEntry
          v-else-if="'targetType' in item"
          :entry="item"
          @decide="action = $event"
        />
        <template v-else>
          <h3 tabindex="-1">Post #{{ item.id }}</h3>
          <AdminContent :target="item" @reload="reload()">
            <div class="social-actions">
              <button class="button" @click="decide(item, 'approve')">Approve photo</button>
              <button class="button button--ghost" @click="decide(item, 'reject')">
                Reject photo
              </button>
              <button class="button button--ghost button--danger" @click="decide(item, 'remove')">
                Remove post
              </button>
            </div>
          </AdminContent>
        </template>
      </article>
    </div>
    <p v-if="error" class="alert" role="alert">{{ error }}</p>
    <button
      v-if="cursor || error"
      class="button button--ghost"
      :aria-disabled="loading"
      @click="load"
    >
      {{ error ? "Try again" : "Load more" }}
    </button>
    <ModerationDialog
      v-if="action"
      :action="action"
      @cancel="action = null"
      @saved="reload('Decision saved.')"
      @stale="stale"
    />
  </div>
</template>

<style scoped>
.tabs {
  display: flex;
  border-bottom: 1px solid var(--color-divider);
  margin-bottom: 1.5rem;
}
.tabs button {
  display: flex;
  flex: 1;
  align-items: center;
  justify-content: center;
  gap: 0.5rem;
  padding: 0.75rem 0.25rem;
  color: var(--color-muted);
  font: inherit;
  font-weight: 700;
  border: none;
  border-bottom: 3px solid transparent;
  background: none;
  cursor: pointer;
}
.tabs button:hover {
  background: var(--color-sage);
}
.tabs [aria-pressed="true"] {
  border-color: var(--color-highlight);
  color: var(--color-accent);
}
.queue {
  display: grid;
  grid-template-columns: minmax(0, 1fr);
  gap: 1rem;
  margin-bottom: 1rem;
}
.notice {
  padding: 0.75rem 1rem;
  background: var(--color-sage);
  border-radius: var(--radius);
}
@media (width < 32rem) {
  .tabs button {
    flex-direction: column;
    font-size: 0.875rem;
  }
}
</style>
