<script setup lang="ts">
import { computed } from "vue";
import { CircleAlert } from "lucide-vue-next";

const model = defineModel<string>({ required: true });

const props = withDefaults(
  defineProps<{
    id: string;
    label: string;
    type?: string;
    autocomplete?: string;
    required?: boolean;
    hint?: string;
    errors?: string[];
    /** Render a <textarea> instead of an <input>. */
    multiline?: boolean;
    /** Sets the length limit and shows a "n of max characters" counter. */
    maxlength?: number;
  }>(),
  {
    type: "text",
    autocomplete: undefined,
    required: false,
    hint: undefined,
    errors: () => [],
    multiline: false,
    maxlength: undefined,
  },
);

const hintId = computed(() => `${props.id}-hint`);
const countId = computed(() => `${props.id}-count`);
const errorId = computed(() => `${props.id}-error`);
const invalid = computed(() => props.errors.length > 0);

// Hint, counter and error are all read out with the field. The counter is not a live
// region, so it is not announced on every keystroke.
const describedBy = computed(
  () =>
    [
      props.hint ? hintId.value : null,
      props.maxlength ? countId.value : null,
      invalid.value ? errorId.value : null,
    ]
      .filter(Boolean)
      .join(" ") || undefined,
);

const controlAttrs = computed(() => ({
  id: props.id,
  autocomplete: props.autocomplete,
  required: props.required,
  maxlength: props.maxlength,
  "aria-invalid": invalid.value ? ("true" as const) : undefined,
  "aria-describedby": describedBy.value,
}));
</script>

<template>
  <div class="field">
    <label :for="id">
      {{ label }}
      <span v-if="required" class="field__required">(required)</span>
    </label>
    <textarea v-if="multiline" v-model="model" v-bind="controlAttrs" rows="4"></textarea>
    <input v-else v-model="model" :type="type" v-bind="controlAttrs" />
    <p v-if="hint" :id="hintId" class="field__hint">{{ hint }}</p>
    <p v-if="maxlength" :id="countId" class="field__hint">
      {{ model.length }} of {{ maxlength }} characters
    </p>
    <p v-if="invalid" :id="errorId" class="field__error">
      <CircleAlert :size="16" aria-hidden="true" />
      {{ errors.join(" ") }}
    </p>
  </div>
</template>
