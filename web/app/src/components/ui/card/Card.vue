<script setup lang="ts">
import type { HTMLAttributes } from 'vue';
import { cn } from '@/lib/utils';

// shadcn-vue names the file in one word; lint wants a component's name in two.
defineOptions({ name: 'UiCard' });

const props = defineProps<{
  class?: HTMLAttributes['class'];
}>();
</script>

<template>
  <div
    data-slot="card"
    :class="
      cn('bg-card text-card-foreground flex flex-col gap-6 rounded-xl border py-6 shadow-elevation-1', props.class)
    "
  >
    <slot />
  </div>
</template>
