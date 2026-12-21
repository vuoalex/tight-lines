<script setup lang="ts">
import { useTemplateRef, watch } from "vue";

const file = defineModel<File | null>({ required: true });
defineProps<{
  id: string;
  label: string;
  error?: string;
  required?: boolean;
}>();
const input = useTemplateRef("input");

watch(file, (value) => {
  if (!value && input.value) input.value.value = "";
});
</script>

<template>
  <div class="field">
    <label :for="id">
      {{ label }}
      <span v-if="required" class="field__required">(required)</span>
    </label>
    <input
      :id="id"
      ref="input"
      type="file"
      accept="image/jpeg,image/png,image/webp"
      :required="required"
      :aria-invalid="error ? 'true' : undefined"
      :aria-describedby="`${id}-hint ${id}-error`"
      @change="file = input?.files?.[0] ?? null"
    />
    <p :id="`${id}-hint`" class="field__hint">
      Accepts JPEG, PNG or WebP up to 5 MiB and 24 megapixels.
    </p>
    <p :id="`${id}-error`" class="field__error" role="alert">{{ error }}</p>
  </div>
</template>

<style scoped>
input {
  width: 100%;
}
</style>
