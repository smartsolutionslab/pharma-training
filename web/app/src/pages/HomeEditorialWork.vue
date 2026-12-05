<script setup lang="ts">
import { NotebookPen } from '@lucide/vue';
import { computed, useId } from 'vue';
import { useI18n } from 'vue-i18n';
import { RouterLink } from 'vue-router';
import { type EditorialCourseVersionSummaryDto, useGetEditorialCourseVersions } from '@/api/generated';
import { EmptyState } from '@/components/ui/empty-state';
import { Skeleton } from '@/components/ui/skeleton';
import HomeBlock from './HomeBlock.vue';
import HomeLink from './HomeLink.vue';

// The editor's block (#614): the course versions in draft and those awaiting review or release (in review), the first
// few of each from the editorial inbox, each leading to its version, and the way to the inbox.
defineOptions({ name: 'HomeEditorialWork' });

/** The start page shows the first few of each; the rest are in the inbox. */
const shownVersions = 5;
const none: EditorialCourseVersionSummaryDto[] = [];

const { t, n } = useI18n();
const drafts = useGetEditorialCourseVersions({ status: 'Draft', page: 1, pageSize: shownVersions });
const inReview = useGetEditorialCourseVersions({ status: 'InReview', page: 1, pageSize: shownVersions });

const busy = computed(() => drafts.isPending.value || inReview.isPending.value);
const failed = computed(
  () =>
    (drafts.isError.value && drafts.data.value === undefined) ||
    (inReview.isError.value && inReview.data.value === undefined),
);

const groups = computed(() =>
  [
    { key: 'drafts' as const, page: drafts.data.value },
    { key: 'inReview' as const, page: inReview.data.value },
  ].map(({ key, page }) => {
    const total = Number(page?.totalCount ?? 0);
    return {
      key,
      headingId: key === 'drafts' ? draftsHeadingId : inReviewHeadingId,
      heading: t(`home.editorial.${key}`, { count: n(total, 'integer') }, total),
      items: page?.items ?? none,
      total,
    };
  }),
);
const draftsHeadingId = useId();
const inReviewHeadingId = useId();
const nothing = computed(() => groups.value.every((group) => group.total === 0));
</script>

<template>
  <HomeBlock :title="t('home.editorial.title')" :busy="busy">
    <div v-if="busy" class="flex flex-col gap-4">
      <div v-for="row in 3" :key="row" class="flex flex-col gap-2">
        <Skeleton class="h-5 w-2/3" />
        <Skeleton class="h-4 w-1/4" />
      </div>
    </div>
    <p v-else-if="failed" role="alert" class="text-body text-destructive">{{ t('home.editorial.failed') }}</p>
    <EmptyState v-else-if="nothing">
      <template #icon><NotebookPen /></template>
      {{ t('home.editorial.empty') }}
    </EmptyState>
    <div v-else class="flex flex-col gap-4">
      <section v-for="group in groups" :key="group.key" :aria-labelledby="group.headingId" class="flex flex-col gap-2">
        <h3 :id="group.headingId" class="text-caption font-semibold text-muted-foreground tabular-nums">
          {{ group.heading }}
        </h3>
        <ul v-if="group.items.length > 0" class="flex flex-col gap-1">
          <li v-for="version in group.items" :key="version.id">
            <RouterLink
              :to="`/editorial/versions/${version.id}`"
              class="flex flex-wrap items-baseline gap-x-2 text-body hover:underline"
            >
              <span class="wrap-anywhere">{{ version.title }}</span>
              <span class="text-caption text-muted-foreground tabular-nums">
                {{ t('home.editorial.version', { number: n(Number(version.number), 'integer') }) }}
              </span>
            </RouterLink>
          </li>
        </ul>
      </section>
    </div>
    <template #links>
      <HomeLink to="/editorial">{{ t('modules.editorial.title') }}</HomeLink>
    </template>
  </HomeBlock>
</template>
