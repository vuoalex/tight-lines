import { nextTick, ref } from "vue";
import {
  createRouter,
  createWebHistory,
  isNavigationFailure,
  NavigationFailureType,
  START_LOCATION,
} from "vue-router";
import GalleryView from "@/views/GalleryView.vue";
import { useAuthStore } from "@/stores/auth";
import { usePostListsStore } from "@/stores/postLists";
import { focusComments, focusPageHeading } from "./focusPageHeading";

declare module "vue-router" {
  interface RouteMeta {
    title: string;
    guestOnly?: boolean;
    requiresAuth?: boolean; //Guests are sent to /login?redirect=...
    requiresAdmin?: boolean;
  }
}

// Announce successful actions that navigate away from the original form.
export const pageStatus = ref("");

// Counts visits to list pages, including selecting the link to the current list.
// App.vue recreates the view on each visit, so every history entry gets its own list.
export const listVisits = ref(0);

// PostList restores scroll positions. Without this, the browser could scroll the old page on Back
// before its position is saved.
history.scrollRestoration = "manual";

const router = createRouter({
  history: createWebHistory(import.meta.env.BASE_URL),
  routes: [
    {
      path: "/",
      name: "gallery",
      component: GalleryView,
      meta: { title: "Public gallery" },
    },
    {
      path: "/feed",
      name: "feed",
      component: () => import("@/views/FeedView.vue"),
      meta: { title: "Your feed", requiresAuth: true },
    },
    {
      path: "/login",
      name: "login",
      component: () => import("@/views/LoginView.vue"),
      meta: { title: "Log in", guestOnly: true },
    },
    {
      path: "/register",
      name: "register",
      component: () => import("@/views/RegisterView.vue"),
      meta: { title: "Create account", guestOnly: true },
    },
    {
      path: "/u/:handle",
      name: "profile",
      component: () => import("@/views/ProfileView.vue"),
      meta: { title: "Profile" },
    },
    {
      path: "/posts/new",
      name: "new-post",
      component: () => import("@/views/PostEditorView.vue"),
      meta: { title: "New post", requiresAuth: true },
    },
    {
      path: "/posts/:id(\\d+)/edit",
      name: "edit-post",
      component: () => import("@/views/PostEditorView.vue"),
      meta: { title: "Edit post", requiresAuth: true },
    },
    {
      path: "/posts/:id(\\d+)",
      name: "post",
      component: () => import("@/views/PostView.vue"),
      meta: { title: "Post" },
    },
    {
      path: "/settings",
      name: "settings",
      component: () => import("@/views/SettingsView.vue"),
      meta: { title: "Settings", requiresAuth: true },
    },
    {
      path: "/admin",
      name: "admin",
      component: () => import("@/views/AdminModerationView.vue"),
      meta: { title: "Moderation", requiresAdmin: true },
    },
    {
      path: "/forbidden",
      name: "forbidden",
      component: () => import("@/views/ForbiddenView.vue"),
      meta: { title: "Access denied" },
    },
  ],
});

router.beforeEach(async (to) => {
  const auth = useAuthStore();
  if (!auth.initialized) await auth.init();

  const needsAuth = to.meta.requiresAuth || to.meta.requiresAdmin;
  if (needsAuth && !auth.isAuthenticated) {
    return { name: "login", query: { redirect: to.fullPath } };
  }
  if (to.meta.requiresAdmin && !auth.isAdmin) {
    return { name: "forbidden" };
  }
  if (to.meta.guestOnly && auth.isAuthenticated) {
    return { name: "feed" };
  }
});

router.afterEach((to, from, failure) => {
  const samePage = isNavigationFailure(failure, NavigationFailureType.duplicated);
  // Still on the old page, for example because a double-click started the navigation again.
  if (failure && !samePage) return;

  pageStatus.value = "";
  document.title = `${to.meta.title} – Tight Lines`;

  if (to.name === "gallery" || to.name === "feed" || to.name === "profile") {
    listVisits.value++;
    // PostList moves focus itself when it restores a list.
    if (usePostListsStore().openPage(to.path, samePage)) return;
  }

  // On the first page load the browser already starts at the top; don't move focus.
  if (from === START_LOCATION) return;
  void nextTick(() => {
    if (to.name === "settings" && to.hash === "#blocked-users") {
      document.getElementById("blocked-users")?.focus();
    } else if (to.hash !== "#comments" || !focusComments()) {
      // A post that is still loading moves focus on to its comments once it has rendered.
      focusPageHeading();
    }
  });
});

export default router;
