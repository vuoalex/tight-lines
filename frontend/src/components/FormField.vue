<script setup lang="ts">
import { computed } from 'vue'
import { CircleAlert } from 'lucide-vue-next'

const model = defineModel<string>({ required: true })

const props = withDefaults(
  defineProps<{
    id: string
    label: string
    type?: string
    autocomplete?: string
    required?: boolean
    hint?: string
    errors?: string[]
  }>(),
  { type: 'text', autocomplete: undefined, required: false, hint: undefined, errors: () => [] },
)

const hintId = computed(() => `${props.id}-hint`)
const errorId = computed(() => `${props.id}-error`)
const invalid = computed(() => props.errors.length > 0)

// Hint and error are both announced with the field.
const describedBy = computed(
  () =>
    [props.hint ? hintId.value : null, invalid.value ? errorId.value : null]
      .filter(Boolean)
      .join(' ') || undefined,
)
</script>

<template>
  <div class="field">
    <label :for="id">
      {{ label }}
      <span v-if="required" class="field__required">(required)</span>
    </label>
    <input
      :id="id"
      v-model="model"
      :type="type"
      :autocomplete="autocomplete"
      :required="required"
      :aria-invalid="invalid ? 'true' : undefined"
      :aria-describedby="describedBy"
    />
    <p v-if="hint" :id="hintId" class="field__hint">{{ hint }}</p>
    <p v-if="invalid" :id="errorId" class="field__error">
      <CircleAlert :size="16" aria-hidden="true" />
      {{ errors.join(' ') }}
    </p>
  </div>
</template>
