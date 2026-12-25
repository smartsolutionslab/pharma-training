<script setup lang="ts">
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { Button } from '@/components/ui/button';

// Below a list longer than a page: which page it shows of how many, and the page before and after. It asks the list's
// owner for another page with `update:page`, such as `usePageAddress().goToPage`; the pager does not page itself. A page
// past the end, as after its last row was deleted, keeps the way back, to the list's last page.
const { paging } = defineProps<{
  /** The page the list shows: its `PagedResult` as the host answers it, whose numbers may be strings. */
  paging: { page: number | string; pageSize: number | string; totalCount: number | string };
}>();

const { n, t } = useI18n();

const emit = defineEmits<{ 'update:page': [page: number] }>();

const page = computed(() => Number(paging.page));
const pages = computed(() => Math.ceil(Number(paging.totalCount) / Number(paging.pageSize)));
const shown = computed(() => pages.value > 1 || page.value > 1);
const previous = computed(() => Math.min(page.value - 1, Math.max(pages.value, 1)));
</script>

<template>
  <nav
    v-if="shown"
    :aria-label="t('dataTable.pagination')"
    data-slot="list-pager"
    class="flex items-center justify-end gap-2"
  >
    <Button type="button" variant="outline" size="sm" :disabled="page <= 1" @click="emit('update:page', previous)">
      {{ t('dataTable.previous') }}
    </Button>
    <span class="text-caption text-muted-foreground tabular-nums">{{
      t('ui.pager.position', { page: n(page, 'integer'), pages: n(pages, 'integer') })
    }}</span>
    <Button type="button" variant="outline" size="sm" :disabled="page >= pages" @click="emit('update:page', page + 1)">
      {{ t('dataTable.next') }}
    </Button>
  </nav>
</template>
