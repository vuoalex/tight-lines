import { nextTick, onMounted, ref, shallowRef } from "vue";

// Requests and blocks load independently. A failed refresh must not leave stale actions available.
export function useSocialList<T>(fetchList: () => Promise<T>) {
  const data = shallowRef<T | null>(null);
  const loading = ref(false);
  const failed = ref(false);
  const saving = ref(false);
  const status = ref("");
  const section = ref<HTMLElement | null>(null);

  async function load() {
    loading.value = true;
    failed.value = false;
    try {
      data.value = await fetchList();
    } catch {
      data.value = null;
      failed.value = true;
    } finally {
      loading.value = false;
    }
  }

  // Capture the neighboring row before disabling the buttons makes the browser drop focus.
  function rememberRow() {
    const row = document.activeElement?.closest("li");
    const neighbor = row?.nextElementSibling ?? row?.previousElementSibling;
    return async () => {
      await nextTick();
      if (document.activeElement !== document.body || !section.value) return;
      const target = neighbor?.isConnected
        ? neighbor.querySelector("button")
        : (section.value.querySelector<HTMLElement>("li button, .retry") ??
          section.value.querySelector("h2"));
      target?.focus();
    };
  }

  onMounted(load);
  return { data, loading, failed, saving, status, section, load, rememberRow };
}
