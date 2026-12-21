import { createApp } from "vue";
import { createPinia } from "pinia";

import "./assets/base.css";
import App from "./App.vue";
import router from "./router";
import { setUnauthorizedHandler } from "./api/client";
import { useAuthStore } from "./stores/auth";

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

app.mount("#app");
