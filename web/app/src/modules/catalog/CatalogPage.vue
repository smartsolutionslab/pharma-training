<script setup lang="ts">
import { BookOpen } from '@lucide/vue';
import { computed, nextTick, useId, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { type CatalogCourseDto, useGetCatalogCourses } from '@/api/generated';
import CourseCard from '@/components/course/CourseCard.vue';
import CourseCardGrid from '@/components/course/CourseCardGrid.vue';
import { Button } from '@/components/ui/button';
import { EmptyState } from '@/components/ui/empty-state';
import { LoadFailure } from '@/components/ui/load-failure';
import { lastPageInstead, useReplacePage } from '@/lib/lastPage';
import { usePageAddress } from '@/lib/paging';
import { useCurrentPharmacy } from '@/shell/useCurrentPharmacy';
import { titleKey } from './titleKey';

// The catalog (#504): the published courses as cards (ADR 0052), 20 a page, the page in the address. Each card shows
// the course's picture, title, description, version and how long a certificate is valid, and, while the current
// pharmacy's membership may assign courses, a link to assign it, the course chosen. Hiding the link is a convenience:
// the host decides when assigning (ADR 0003). The catalog is the same for every pharmacy, so the page shown stays while
// the next one loads. While the first page loads, skeleton cards stand in for the section, whose heading shows with the
// list.
const pageSize = 20;
const none: CatalogCourseDto[] = [];

const { t, n } = useI18n();
const { page, goToPage } = usePageAddress(pageSize);
const replacePage = useReplacePage();
const { current } = useCurrentPharmacy();
const headingId = useId();
const heading = useTemplateRef<HTMLElement>('heading');

const { data, error, isPending, isFetching, refetch, dataUpdatedAt } = useGetCatalogCourses(
  () => ({ page: page.value, pageSize }),
  { query: { placeholderData: (previous) => previous } },
);
const items = computed(() => data.value?.items ?? none);
/** A failure with nothing to show takes the list's place; a background refetch that failed keeps the cards it had. */
const failed = computed(() => error.value !== null && data.value === undefined);
const canAssign = computed(() => current.value?.canAssignCourses === true);

// Once settled, a page past the last one is replaced by the last.
watch([data, isFetching], ([shown, fetching]) => {
  const last = shown === undefined || fetching ? undefined : lastPageInstead(page.value, shown);
  if (last !== undefined) {
    void replacePage(last);
  }
});

async function choosePage(next: number) {
  void goToPage(next);
  await nextTick();
  heading.value?.focus();
}

const keyOf = (course: CatalogCourseDto) => course.courseVersionId;
const months = (course: CatalogCourseDto) => Number(course.validityMonths);
</script>

<template>
  <main class="flex flex-col gap-6">
    <div class="flex flex-col gap-2">
      <h1 class="text-title">{{ t(titleKey) }}</h1>
      <p class="text-body text-muted-foreground">{{ t('catalog.courses.intro') }}</p>
    </div>
    <CourseCardGrid v-if="isPending" :items="none" :paging="undefined" pending busy :item-key="keyOf">
      <template #card />
    </CourseCardGrid>
    <LoadFailure v-else-if="failed" @retry="refetch()">{{ t('catalog.courses.loadFailed') }}</LoadFailure>
    <section v-else :aria-labelledby="headingId" class="flex min-w-0 flex-col gap-4">
      <h2 :id="headingId" ref="heading" tabindex="-1" class="text-body font-semibold outline-none">
        {{ t('catalog.courses.title') }}
      </h2>
      <CourseCardGrid
        :items="items"
        :paging="data"
        :pending="false"
        :busy="isFetching"
        :item-key="keyOf"
        @update:page="choosePage"
      >
        <template #card="{ item }">
          <CourseCard
            :title="item.title"
            :description="item.description"
            :thumbnail-url="item.thumbnailUrl"
            :received-at="dataUpdatedAt"
          >
            <template #meta>
              <span class="tabular-nums text-muted-foreground">
                {{ t('catalog.courses.version', { number: n(Number(item.versionNumber), 'integer') }) }}
              </span>
              {{ ' ' }}
              <span class="tabular-nums text-muted-foreground">
                {{ t('catalog.courses.validity', { count: months(item) }, months(item)) }}
              </span>
            </template>
            <template v-if="canAssign" #actions>
              <Button as-child size="sm">
                <RouterLink
                  :to="{ path: '/compliance/assign', query: { courseVersionId: item.courseVersionId } }"
                  :aria-label="t('catalog.courses.assignCourse', { title: item.title })"
                >
                  {{ t('catalog.courses.assign') }}
                </RouterLink>
              </Button>
            </template>
          </CourseCard>
        </template>
        <template #empty>
          <EmptyState>
            <template #icon><BookOpen /></template>
            {{ t('catalog.courses.empty') }}
          </EmptyState>
        </template>
      </CourseCardGrid>
    </section>
  </main>
</template>
