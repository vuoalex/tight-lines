<script setup lang="ts">
import { RouterLink } from "vue-router";
</script>

<template>
  <div class="page">
    <h1>Access denied</h1>
    <p>You don't have permission to view this page.</p>
    <p><RouterLink :to="{ name: 'gallery' }">Browse the gallery</RouterLink></p>
  </div>
</template>
