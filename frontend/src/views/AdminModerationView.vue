<script setup lang="ts">
import { onMounted, ref } from "vue";
import { pingAdmin } from "@/api/admin";

// Placeholder until the moderation sprint; the ping proves the server-side Admin check.
const status = ref<"checking" | "ok" | "failed">("checking");

onMounted(async () => {
  try {
    await pingAdmin();
    status.value = "ok";
  } catch {
    status.value = "failed";
  }
});
</script>

<template>
  <div class="page">
    <h1>Moderation</h1>
    <p role="status">
      <template v-if="status === 'checking'">Checking admin access…</template>
      <template v-else-if="status === 'ok'">Admin access confirmed.</template>
      <template v-else>Could not confirm admin access.</template>
    </p>
    <p>Moderation tools arrive in a later sprint.</p>
  </div>
</template>
