<script setup lang="ts">
import { RouterLink } from 'vue-router';

// A link from a start page block to a page of the app, as the start page writes its links.
defineOptions({ name: 'HomeLink' });

defineProps<{ to: string }>();
defineSlots<{ default: () => unknown }>();
</script>

<template>
  <RouterLink :to="to" class="text-primary underline underline-offset-4">
    <slot />
  </RouterLink>
</template>
