<script setup lang="ts">
import { Card, CardContent, CardFooter } from '@/components/ui/card';
import CourseThumbnail from './CourseThumbnail.vue';

defineOptions({ name: 'CourseCard' });

// One course on a card, the same in the catalog, the course step and my courses (ADR 0052): its picture (or the
// placeholder), its title as the card's level-3 heading, its description as plain text clipped to three lines only to
// the eye, and the surface's own meta and actions in the footer. The card is opaque content, never glass. A class given
// to it (an overdue course's border, a chosen course's ring) goes on the card.
defineProps<{
  title: string;
  /** Plain text (ADR 0051), shown as text, never as markup; none for a version stored without one. */
  description: string | null;
  thumbnailUrl: string | null;
  /** When the answer carrying the thumbnail URL was received (the query's dataUpdatedAt). */
  receivedAt: number;
}>();

defineSlots<{
  'title-adornment'?: () => unknown;
  meta?: () => unknown;
  actions?: () => unknown;
}>();
</script>

<template>
  <Card class="h-full gap-0 overflow-hidden rounded-lg py-0">
    <CourseThumbnail :url="thumbnailUrl" :received-at="receivedAt" />
    <CardContent class="flex flex-1 flex-col gap-2 px-4 pt-4">
      <div class="flex items-start justify-between gap-2">
        <h3 class="text-body font-semibold break-words">{{ title }}</h3>
        <slot name="title-adornment" />
      </div>
      <p v-if="description !== null" class="text-body line-clamp-3 whitespace-pre-line text-muted-foreground">
        {{ description }}
      </p>
    </CardContent>
    <CardFooter class="flex flex-col items-stretch gap-3 px-4 pt-3 pb-4">
      <div v-if="$slots.meta" class="text-caption flex flex-wrap items-center gap-x-3 gap-y-1">
        <slot name="meta" />
      </div>
      <div v-if="$slots.actions" class="flex flex-wrap items-center gap-2">
        <slot name="actions" />
      </div>
    </CardFooter>
  </Card>
</template>
