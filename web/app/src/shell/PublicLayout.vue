<script setup lang="ts">
import { RouterView } from 'vue-router';
import AppLogo from '@/shell/AppLogo.vue';
import LanguageSwitch from '@/shell/LanguageSwitch.vue';

// The layout of a public page (#54), which anyone opens, signed in or not: a header with the app's logo and the
// language group above the page, and none of the shell, so nothing asks the host who the user is or for their
// pharmacies.
</script>

<template>
  <div class="flex min-h-svh flex-col bg-background">
    <header class="flex h-12 shrink-0 items-center justify-between gap-2 border-b bg-glass px-4 backdrop-blur-md">
      <AppLogo />
      <LanguageSwitch />
    </header>
    <RouterView />
  </div>
</template>
