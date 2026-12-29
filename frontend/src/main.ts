import { createApp } from "vue";
import { createPinia } from "pinia";

import "@fontsource-variable/manrope";
import "./assets/base.css";
import App from "./App.vue";
import router from "./router";
import { setChangeHandler, setUnauthorizedHandler } from "./api/client";
import { useAuthStore } from "./stores/auth";
import { usePostListsStore } from "./stores/postLists";

const app = createApp(App);
const pinia = createPinia();

app.use(pinia);
app.use(router);

// Session expired mid-use: drop the local user and leave protected pages.
setUnauthorizedHandler(() => {
  useAuthStore(pinia).clearSession();

  const current = router.currentRoute.value;
  if (current.meta.requiresAuth || current.meta.requiresAdmin) {
    void router.replace({ name: "login", query: { redirect: current.fullPath } });
  }
});

// Any change can affect any list. Clearing them all is simpler and safer than working out which.
setChangeHandler(() => usePostListsStore(pinia).clear());

app.mount("#app");
