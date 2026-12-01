<script setup lang="ts">
import type { HTMLAttributes } from 'vue';
import { cn } from '@/lib/utils';

// shadcn-vue names the file in one word; lint wants a component's name in two.
defineOptions({ name: 'UiCardDescription' });

const props = defineProps<{
  class?: HTMLAttributes['class'];
}>();
</script>

<template>
  <p data-slot="card-description" :class="cn('text-caption text-muted-foreground', props.class)">
    <slot />
  </p>
</template>
