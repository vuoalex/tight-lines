import { onBeforeUnmount } from "vue";

/** Cancel requests tied to this page, including the token step before an upload. */
export function usePageSignal() {
  const controller = new AbortController();
  onBeforeUnmount(() => controller.abort());
  return controller.signal;
}
