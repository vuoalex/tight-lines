import { ref, shallowRef } from "vue";
import { ApiError } from "@/api/client";
import type { InteractionSummary } from "@/api/interactions";
import { useInteractionsStore } from "@/stores/interactions";
import { usePageSignal } from "./usePageSignal";

/** Loads the comments or likers of a post, one page at a time. */
export function useInteractionPages<
  Page extends { items: { id: number }[]; nextCursor: string | null },
>(
  postId: number,
  fetchPage: (postId: number, cursor: string | null, signal: AbortSignal) => Promise<Page>,
  getCount: (page: Page) => Partial<InteractionSummary>,
) {
  type Item = Page["items"][number];

  const interactions = useInteractionsStore();
  const signal = usePageSignal();
  const items = shallowRef<Item[]>([]);
  const lastPage = shallowRef<Page | null>(null);
  const loading = ref(false);
  const failed = ref(false);

  /** Returns the added items, or null if nothing was loaded. */
  async function load(): Promise<Item[] | null> {
    if (loading.value) return null;
    loading.value = true;
    try {
      // The count is shared, but this view needs the actual rows after a pending write finishes.
      // The action that started the write handles its errors. A failed write still allows a read.
      const pending = interactions.pendingWrites.get(postId);
      if (pending) {
        await pending.catch(() => undefined);
        if (signal.aborted || interactions.unavailableIds.has(postId)) return null;
      }
      const readStart = interactions.startRead();
      const page = await fetchPage(postId, lastPage.value?.nextCursor ?? null, signal);
      if (signal.aborted) return null;
      interactions.rememberCount(postId, getCount(page), readStart);

      // A comment posted while the first page was loading can be in both.
      const added = page.items.filter(({ id }) => !items.value.some((item) => item.id === id));
      items.value = [...items.value, ...added];
      lastPage.value = page;
      failed.value = false;
      return added;
    } catch (error) {
      if (signal.aborted) return null;
      failed.value = true;
      if (error instanceof ApiError && error.status === 404) interactions.markUnavailable(postId);
      return null;
    } finally {
      loading.value = false;
    }
  }

  return { items, lastPage, loading, failed, signal, load };
}
