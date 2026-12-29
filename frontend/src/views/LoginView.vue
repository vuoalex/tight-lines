<script setup lang="ts">
import { reactive } from "vue";
import { RouterLink, useRoute, useRouter } from "vue-router";
import { CircleAlert, LogIn } from "lucide-vue-next";
import FormField from "@/components/FormField.vue";
import { useFormErrors } from "@/composables/useFormErrors";
import { safeRedirect } from "@/router/safeRedirect";
import { useAuthStore } from "@/stores/auth";

const auth = useAuthStore();
const route = useRoute();
const router = useRouter();

const form = reactive({ email: "", password: "", rememberMe: false });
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
  if (!form.email.trim()) errors.email = ["Enter your email address."];
  if (!form.password) errors.password = ["Enter your password."];
  return errors;
}

async function onSubmit() {
  reset();
  fieldErrors.value = validate();

  if (Object.keys(fieldErrors.value).length === 0) {
    try {
      await auth.login({
        email: form.email.trim(),
        password: form.password,
        rememberMe: form.rememberMe,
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
    <h1>Log in</h1>

    <form ref="formRef" class="form" novalidate @submit.prevent="onSubmit">
      <div v-if="formError" ref="alertRef" class="alert" role="alert" tabindex="-1">
        <CircleAlert :size="20" aria-hidden="true" />
        <span>{{ formError }}</span>
      </div>

      <FormField
        id="login-email"
        v-model="form.email"
        label="Email"
        type="email"
        autocomplete="email"
        required
        :errors="errorsFor('email')"
      />
      <FormField
        id="login-password"
        v-model="form.password"
        label="Password"
        type="password"
        autocomplete="current-password"
        required
        :errors="errorsFor('password')"
      />

      <div class="checkbox">
        <input id="login-remember" v-model="form.rememberMe" type="checkbox" />
        <label for="login-remember">Remember me</label>
      </div>

      <button type="submit" class="button" :disabled="auth.loading">
        <LogIn :size="18" aria-hidden="true" />
        {{ auth.loading ? "Logging in…" : "Log in" }}
      </button>
    </form>

    <p>
      No account yet?
      <RouterLink :to="{ name: 'register', query: route.query }">Create one</RouterLink>
    </p>
  </div>
</template>
