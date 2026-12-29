<script setup lang="ts">
import { reactive } from "vue";
import { RouterLink, useRoute, useRouter } from "vue-router";
import { CircleAlert, UserPlus } from "lucide-vue-next";
import FormField from "@/components/FormField.vue";
import { useFormErrors } from "@/composables/useFormErrors";
import { safeRedirect } from "@/router/safeRedirect";
import { useAuthStore } from "@/stores/auth";

// Keep in sync with RegisterRequest and the Identity options in Program.cs.
const HANDLE_PATTERN = /^[a-zA-Z0-9_-]{3,20}$/;
const HANDLE_HINT = "3–20 characters: letters, numbers, - and _";
const PASSWORD_HINT = "At least 8 characters, including a number and a lowercase letter.";

const auth = useAuthStore();
const route = useRoute();
const router = useRouter();

const form = reactive({ handle: "", email: "", password: "", confirmPassword: "" });
const {
  fieldErrors,
  formError,
  formRef,
  alertRef,
  reset,
  errorsFor,
  setFromError,
  focusFirstError,
} = useFormErrors();

function validate(): Record<string, string[]> {
  const errors: Record<string, string[]> = {};
  const handle = form.handle.trim();

  if (!handle) errors.handle = ["Choose a handle."];
  else if (!HANDLE_PATTERN.test(handle)) errors.handle = [`Handle must be ${HANDLE_HINT}.`];

  if (!form.email.trim()) errors.email = ["Enter your email address."];

  if (!form.password) errors.password = ["Choose a password."];
  else if (form.password.length < 8) errors.password = ["Password must be at least 8 characters."];

  if (!form.confirmPassword) errors.confirmPassword = ["Repeat your password."];
  else if (form.confirmPassword !== form.password)
    errors.confirmPassword = ["Passwords do not match."];

  return errors;
}

async function onSubmit() {
  reset();
  fieldErrors.value = validate();

  if (Object.keys(fieldErrors.value).length === 0) {
    try {
      // confirmPassword is a client-side check only and is never sent.
      await auth.register({
        handle: form.handle.trim(),
        email: form.email.trim(),
        password: form.password,
      });
      await router.replace(safeRedirect(route.query.redirect));
      return;
    } catch (error) {
      setFromError(error);
    }
  }

  await focusFirstError();
}
</script>

<template>
  <div class="page surface auth-page">
    <h1>Create account</h1>

    <form ref="formRef" class="form" novalidate @submit.prevent="onSubmit">
      <div v-if="formError" ref="alertRef" class="alert" role="alert" tabindex="-1">
        <CircleAlert :size="20" aria-hidden="true" />
        <span>{{ formError }}</span>
      </div>

      <FormField
        id="register-handle"
        v-model="form.handle"
        label="Handle"
        autocomplete="username"
        required
        :hint="HANDLE_HINT"
        :errors="errorsFor('handle')"
      />
      <FormField
        id="register-email"
        v-model="form.email"
        label="Email"
        type="email"
        autocomplete="email"
        required
        :errors="errorsFor('email')"
      />
      <FormField
        id="register-password"
        v-model="form.password"
        label="Password"
        type="password"
        autocomplete="new-password"
        required
        :hint="PASSWORD_HINT"
        :errors="errorsFor('password')"
      />
      <FormField
        id="register-confirm-password"
        v-model="form.confirmPassword"
        label="Confirm password"
        type="password"
        autocomplete="new-password"
        required
        :errors="errorsFor('confirmPassword')"
      />

      <button type="submit" class="button" :disabled="auth.loading">
        <UserPlus :size="18" aria-hidden="true" />
        {{ auth.loading ? "Creating account…" : "Create account" }}
      </button>
    </form>

    <p>
      Already have an account?
      <RouterLink :to="{ name: 'login', query: route.query }">Log in</RouterLink>
    </p>
  </div>
</template>
