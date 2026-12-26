import { ref, shallowRef, watch } from "vue";
import { defineStore } from "pinia";
import type { Post } from "@/api/posts";
import { useAuthStore } from "./auth";

const MAX_SAVED_LISTS = 5;

interface SavedList {
  id: string;
  /** The page the list belongs to, such as `/feed` or `/u/alice`. */
  path: string;
  posts: Post[];
  nextCursor: string | null;
  failed: boolean;
  scrollTop: number;
  openedPostId: number | null;
}

/**
 * Remembers recently visited lists, in memory only, so that Back can show them again.
 * The list on screen is not in here. It is saved when leaving the page.
 */
export const usePostListsStore = defineStore("postLists", () => {
  const auth = useAuthStore();
  /** Least recently visited first. */
  const savedLists = shallowRef<SavedList[]>([]);
  /** Links the list on screen to its browser history entry. */
  const currentId = ref("");
  /** Goes up on every clear, so a list can tell that it was loaded before the latest change. */
  const changeCount = ref(0);
  let nextNumber = 1;

  /**
   * Call on every visit to a list page, while its history entry is current.
   * Returns true if the list that belongs to this entry can be restored.
   */
  function openPage(path: string, refresh: boolean) {
    const id: unknown = history.state?.listId;
    const saved = savedLists.value.find((list) => list.id === id && list.path === path);
    if (saved && !refresh) {
      currentId.value = saved.id;
      return true;
    }

    // History entries survive a page reload but this store does not. The time keeps IDs unique.
    currentId.value = `${Date.now()}-${nextNumber++}`;
    history.replaceState({ ...history.state, listId: currentId.value }, "");
    return false;
  }

  /** Hands over the saved list for the current page once. Later lists on the page start fresh. */
  function takeSaved() {
    const saved = savedLists.value.find((list) => list.id === currentId.value) ?? null;
    if (saved) savedLists.value = savedLists.value.filter((list) => list !== saved);
    return saved;
  }

  function save(list: SavedList) {
    const others = savedLists.value.filter((other) => other.id !== list.id);
    savedLists.value = [...others, list].slice(-MAX_SAVED_LISTS);
  }

  /** Removes a post that is no longer available. The other posts and the cursor still work. */
  function removePost(id: number) {
    savedLists.value = savedLists.value.map((list) => ({
      ...list,
      posts: list.posts.filter((post) => post.id !== id),
    }));
  }

  function clear() {
    savedLists.value = [];
    changeCount.value++;
  }

  // Run at once, so nothing can restore the previous member's lists in between.
  watch(() => auth.user?.id, clear, { flush: "sync" });

  return { savedLists, currentId, changeCount, openPage, takeSaved, save, removePost, clear };
});
