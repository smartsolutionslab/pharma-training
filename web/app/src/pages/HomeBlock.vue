<script setup lang="ts">
import { useId } from 'vue';

// One of the start page's blocks by role (#614): a card headed by what it shows, busy while its answer is on its way,
// with the pages it leads to below its content.
defineOptions({ name: 'HomeBlock' });

defineProps<{
  title: string;
  /** While the block's answer is on its way: it shows skeletons, and says it is busy. */
  busy: boolean;
}>();

defineSlots<{ default: () => unknown; links: () => unknown }>();

const headingId = useId();
</script>

<template>
  <section
    :aria-labelledby="headingId"
    :aria-busy="busy"
    class="flex min-w-0 flex-col gap-4 rounded-xl border bg-card p-6 text-card-foreground shadow-elevation-1"
  >
    <h2 :id="headingId" class="text-body font-semibold">{{ title }}</h2>
    <slot />
    <p class="mt-auto flex flex-wrap gap-x-4 gap-y-2 text-body">
      <slot name="links" />
    </p>
  </section>
</template>
