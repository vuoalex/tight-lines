<script setup lang="ts">
import {
  nextTick,
  onBeforeUnmount,
  onMounted,
  provide,
  ref,
  shallowRef,
  useTemplateRef,
  watch,
} from "vue";
import { useRouter } from "vue-router";
import { ApiError } from "@/api/client";
import { getPostPage, type PostListPath } from "@/api/feeds";
import type { Post } from "@/api/posts";
import { openPostKey } from "./PostLink.vue";
import PostDialog from "./PostDialog.vue";
import GalleryCard from "@/components/GalleryCard.vue";
import PostCard from "@/components/PostCard.vue";
import { usePageSignal } from "@/composables/usePageSignal";
import { focusPageHeading } from "@/router/focusPageHeading";
import { useInteractionsStore } from "@/stores/interactions";
import { usePostListsStore } from "@/stores/postLists";

// Back shows the saved list for that history entry. Otherwise the list starts from the first page.
// Give this component a new key to clear it and start again.
const props = defineProps<{ list: PostListPath; headingLevel: 2 | 3; photoGrid?: boolean }>();
const emit = defineEmits<{ notFound: [] }>();

const interactions = useInteractionsStore();
const lists = usePostListsStore();
const listId = lists.currentId;
const changeCount = lists.changeCount;
const saved = lists.takeSaved();

const signal = usePageSignal();
const posts = shallowRef<Post[]>(saved?.posts ?? []);
const nextCursor = ref<string | null>(saved?.nextCursor ?? null);
const loading = ref(false);
const loaded = ref(saved !== null);
const failed = ref(saved?.failed ?? false);
const status = ref("");
const cards = useTemplateRef("cards");
const moreButton = useTemplateRef("moreButton");
const end = useTemplateRef("end");

const selected = ref<{ id: number; comments: boolean } | null>(null);
provide(openPostKey, (id, comments) => {
  selected.value = { id, comments };
});

function closePost() {
  const id = selected.value?.id;
  selected.value = null;
  if (id && !findPostLink(id)) focusPageHeading({ preventScroll: true });
}

async function load(manual: boolean) {
  if (loading.value) return;
  loading.value = true;
  status.value = "";
  try {
    const readStart = interactions.startRead();
    const page = await getPostPage(props.list, nextCursor.value, signal);
    if (signal.aborted) return;
    interactions.remember(page.items, readStart);

    const isFirstPage = !loaded.value;
    // The button disappears with the last page. Check before that whether it has focus.
    const buttonHadFocus = document.activeElement === moreButton.value;
    posts.value = [...posts.value, ...page.items];
    nextCursor.value = page.nextCursor;
    loaded.value = true;
    failed.value = false;
    if (!isFirstPage) status.value = describe(page.items.length);

    if (manual || (buttonHadFocus && !page.nextCursor)) {
      await nextTick();
      const firstNewPost = page.items[0];
      if (firstNewPost) findPostLink(firstNewPost.id)?.focus();
      else end.value?.focus();
    }
  } catch (error) {
    if (signal.aborted) return;
    failed.value = true;
    if (error instanceof ApiError && error.status === 404) {
      // The profile is no longer available to this viewer, so remove what was already loaded.
      posts.value = [];
      nextCursor.value = null;
      loaded.value = false;
      emit("notFound");
    }
  } finally {
    loading.value = false;
  }
}

function describe(count: number) {
  if (count === 0) return "You’ve reached the end.";
  return count === 1 ? "1 more post loaded." : `${count} more posts loaded.`;
}

function findPostLink(id: number | null) {
  return cards.value?.querySelector<HTMLElement>(`[data-post-link="${id}"]`);
}

// A like or the liker list can reveal that a post is gone. Runs before the card disappears, while it may still have focus.
watch(
  () => posts.value.find((post) => interactions.unavailableIds.has(post.id)),
  async (gone) => {
    if (!gone) return;
    const card = findPostLink(gone.id)?.closest("article");
    const hadFocus = card?.contains(document.activeElement);
    const next = posts.value[posts.value.indexOf(gone) + 1];
    posts.value = posts.value.filter((post) => post !== gone);
    status.value = "This post is no longer available.";
    if (!hadFocus) return;

    await nextTick();
    if (next) findPostLink(next.id)?.focus();
    else focusPageHeading();
  },
);

// Load the next page shortly before the button scrolls into view.
const observer = new IntersectionObserver(
  (entries) => {
    if (entries.some((entry) => entry.isIntersecting)) void load(false);
  },
  { rootMargin: "600px 0px" },
);
// Observing again reports the current position, so a short page is followed by the next one.
watch(
  [moreButton, nextCursor, failed],
  () => {
    observer.disconnect();
    if (moreButton.value && nextCursor.value && !failed.value) observer.observe(moreButton.value);
  },
  { flush: "post" },
);
onBeforeUnmount(() => observer.disconnect());

// Save the list just before another page replaces it, while its scroll position is still known.
const stopSaving = useRouter().beforeResolve((to, from) => {
  // Back must load fresh data if something changed after this list was loaded.
  if (!loaded.value || lists.changeCount !== changeCount) return;
  lists.save({
    id: listId,
    path: from.path,
    posts: posts.value,
    nextCursor: nextCursor.value,
    failed: failed.value,
    scrollTop: window.scrollY,
    openedPostId: to.name === "post" ? Number(to.params.id) : null,
  });
});
onBeforeUnmount(stopSaving);

onMounted(async () => {
  if (!saved) return load(false);

  // Wait until the cards have their final height.
  await nextTick();
  window.scrollTo(0, saved.scrollTop);
  const openedLink = findPostLink(saved.openedPostId);
  if (openedLink) openedLink.focus({ preventScroll: true });
  else focusPageHeading({ preventScroll: true });
});
</script>

<template>
  <div>
    <div v-if="posts.length" ref="cards" class="posts" :class="{ 'posts--grid': photoGrid }">
      <template v-for="post in posts" :key="post.id">
        <GalleryCard v-if="photoGrid" :post="post" />
        <PostCard v-else :post="post" :heading-level="headingLevel" />
      </template>
    </div>

    <PostDialog v-if="selected" v-bind="selected" @close="closePost" />

    <p v-if="loading && !loaded && !failed" role="status">Loading posts…</p>
    <p v-if="failed && !loading" class="alert" role="alert">
      {{ loaded ? "Could not load more posts." : "Could not load posts." }}
    </p>
    <!-- aria-disabled keeps focus on the button while it loads. -->
    <button
      v-if="nextCursor || failed"
      ref="moreButton"
      type="button"
      class="button button--ghost more"
      :aria-disabled="loading"
      @click="load(true)"
    >
      {{ loading ? "Loading…" : failed ? "Try again" : "Load more" }}
    </button>

    <div v-if="loaded && !nextCursor" ref="end" tabindex="-1">
      <p v-if="posts.length" class="end">You’ve reached the end.</p>
      <slot v-else name="empty" />
    </div>
    <p class="visually-hidden" role="status">{{ status }}</p>
  </div>
</template>

<style scoped>
.posts {
  display: grid;
  grid-template-columns: minmax(0, 1fr);
  gap: 1.25rem;
}

/* One column on phones and up to three on a full-width page. */
.posts--grid {
  grid-template-columns: repeat(auto-fill, minmax(min(19rem, 100%), 1fr));
}

.more {
  display: flex;
  margin: 1.25rem auto 0;
}

.end {
  margin-top: 1.25rem;
  color: var(--color-muted);
  text-align: center;
}
</style>
