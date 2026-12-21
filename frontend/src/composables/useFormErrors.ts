import { nextTick, ref } from "vue";
import { ApiError } from "@/api/client";

/**
 * Shared error state for forms: field errors, a form-level alert, and focus management
 * (alert first, otherwise the first invalid field) after a failed submit.
 * Bind `formRef` to the <form> and `alertRef` to the alert element in the template.
 */
export function useFormErrors() {
  const fieldErrors = ref<Record<string, string[]>>({});
  const formError = ref<string | null>(null);
  const formRef = ref<HTMLFormElement | null>(null);
  const alertRef = ref<HTMLElement | null>(null);

  function reset() {
    fieldErrors.value = {};
    formError.value = null;
  }

  function errorsFor(field: string): string[] {
    return fieldErrors.value[field] ?? [];
  }

  function setFromError(error: unknown) {
    if (!(error instanceof ApiError)) {
      fieldErrors.value = {};
      formError.value = "Something went wrong. Please try again.";
      return;
    }

    const { "": formLevel = [], ...fields } = error.fieldErrors;
    fieldErrors.value = fields;

    if (formLevel.length > 0) {
      formError.value = formLevel.join(" ");
    } else {
      // Pure field errors are announced through the fields themselves.
      formError.value = Object.keys(fields).length > 0 ? null : error.title;
    }
  }

  async function focusFirstError() {
    await nextTick();
    if (formError.value) {
      alertRef.value?.focus();
      return;
    }
    formRef.value?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
  }

  return {
    fieldErrors,
    formError,
    formRef,
    alertRef,
    reset,
    errorsFor,
    setFromError,
    focusFirstError,
  };
}
