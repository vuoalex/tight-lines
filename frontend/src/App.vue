<script setup lang="ts">
import { RouterView } from 'vue-router'
import AppNavbar from '@/components/AppNavbar.vue'
</script>

<template>
  <a class="skip-link" href="#main">Skip to content</a>
  <AppNavbar />
  <main id="main" tabindex="-1">
    <RouterView />
  </main>
</template>
