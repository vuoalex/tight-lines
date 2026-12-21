<script setup lang="ts">
import { onMounted, ref } from "vue";
import { Activity } from "lucide-vue-next";
import { getHealth, type HealthResponse } from "@/api/client";

const health = ref<HealthResponse | null>(null);
const error = ref<string | null>(null);
const loading = ref(true);

onMounted(async () => {
  try {
    health.value = await getHealth();
  } catch (e) {
    error.value = e instanceof Error ? e.message : "Unknown error";
  } finally {
    loading.value = false;
  }
});
</script>

<template>
  <div class="home">
    <h1>Tight Lines</h1>
    <section aria-labelledby="health-heading">
      <h2 id="health-heading"><Activity :size="18" aria-hidden="true" /> API health</h2>
      <p role="status" aria-live="polite">
        <template v-if="loading">Checking…</template>
        <template v-else-if="health">
          Status: <strong>{{ health.status }}</strong
          >, database:
          <strong>{{ health.database }}</strong>
        </template>
        <template v-else>Unavailable: {{ error }}</template>
      </p>
    </section>
  </div>
</template>

<style scoped>
.home {
  max-width: 40rem;
  margin: 3rem auto;
  padding: 0 1rem;
  font-family: system-ui, sans-serif;
}

h2 {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  font-size: 1.125rem;
}
</style>
