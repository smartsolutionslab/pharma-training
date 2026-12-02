<script setup lang="ts" generic="T">
import { computed, useId } from 'vue';
import { useI18n } from 'vue-i18n';
import { Button } from '@/components/ui/button';
import { Skeleton } from '@/components/ui/skeleton';

defineOptions({ name: 'CourseCardGrid' });

/** A page of a list, as the host answers it. */
interface Paging {
  page: number | string;
  pageSize: number | string;
  totalCount: number | string;
}

// The grid the course lists share instead of DataTable (ADR 0052): cards in a list, one column on a phone and more as
// its container widens (the sidebar takes part of the window). While the first page loads, four skeleton cards in the
// card's shape; with nothing to show, the empty slot; below the cards which of how many they are, which describes the
// list, and Previous and Next for more than one page.
const props = defineProps<{
  items: T[];
  /** The page of items, as the host answers it; none while it loads. */
  paging: Paging | undefined;
  /** The first load: skeleton cards in the list's place. */
  pending: boolean;
  /** A load of any kind, the first or another page's. */
  busy: boolean;
  /** The item's key in the list (a method, so a caller's key for its own item type fits the grid's). */
  itemKey(item: T): string;
}>();

const emit = defineEmits<{ 'update:page': [page: number] }>();

defineSlots<{
  card: (props: { item: T }) => unknown;
  empty?: () => unknown;
}>();

const { t, n } = useI18n();
const summaryId = useId();

const empty = computed(() => props.paging !== undefined && Number(props.paging.totalCount) === 0);

/** "Einträge 1–5 von 5", or nothing while loading or for a page without items. */
const summary = computed(() => {
  const { paging } = props;
  if (props.pending || paging === undefined || props.items.length === 0) {
    return undefined;
  }
  const first = (Number(paging.page) - 1) * Number(paging.pageSize) + 1;
  return t('dataTable.showing', {
    first: n(first, 'integer'),
    last: n(first + props.items.length - 1, 'integer'),
    total: n(Number(paging.totalCount), 'integer'),
  });
});

/** The page shown and how many there are, for more items than a page holds. */
const pager = computed(() => {
  const { paging } = props;
  if (paging === undefined) {
    return undefined;
  }
  const page = Number(paging.page);
  const pages = Math.ceil(Number(paging.totalCount) / Number(paging.pageSize));
  return pages > 1 ? { page, pages } : undefined;
});

const gridClass = 'grid gap-4 @md:grid-cols-2 @3xl:grid-cols-3 @5xl:grid-cols-4';
</script>

<template>
  <div class="@container flex min-w-0 flex-col gap-4">
    <template v-if="pending">
      <p class="sr-only" role="status">{{ t('dataTable.loading') }}</p>
      <div :class="gridClass">
        <div
          v-for="card in 4"
          :key="card"
          aria-hidden="true"
          class="flex flex-col overflow-hidden rounded-lg border bg-card shadow-elevation-1"
        >
          <Skeleton class="aspect-video w-full rounded-none" />
          <div class="flex flex-col gap-2 p-4">
            <Skeleton class="h-5 w-2/3" />
            <Skeleton class="h-4 w-full" />
            <Skeleton class="h-4 w-5/6" />
            <Skeleton class="mt-2 h-9 w-28" />
          </div>
        </div>
      </div>
    </template>
    <slot v-else-if="empty" name="empty" />
    <template v-else>
      <ul
        role="list"
        :class="gridClass"
        :aria-busy="busy || undefined"
        :aria-describedby="summary === undefined ? undefined : summaryId"
      >
        <li v-for="item in items" :key="itemKey(item)" class="min-w-0">
          <slot name="card" :item="item" />
        </li>
      </ul>
      <p v-if="summary !== undefined" :id="summaryId" class="text-caption text-muted-foreground tabular-nums">
        {{ summary }}
      </p>
      <nav v-if="pager !== undefined" :aria-label="t('dataTable.pagination')" class="flex justify-end gap-2">
        <Button
          type="button"
          variant="outline"
          size="sm"
          :disabled="pager.page <= 1"
          @click="emit('update:page', pager.page - 1)"
        >
          {{ t('dataTable.previous') }}
        </Button>
        <Button
          type="button"
          variant="outline"
          size="sm"
          :disabled="pager.page >= pager.pages"
          @click="emit('update:page', pager.page + 1)"
        >
          {{ t('dataTable.next') }}
        </Button>
      </nav>
    </template>
  </div>
</template>
