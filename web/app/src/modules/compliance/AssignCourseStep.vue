<script setup lang="ts">
import { BookOpen, Check } from '@lucide/vue';
import { computed, ref } from 'vue';
import { useI18n } from 'vue-i18n';
import { type CatalogCourseDto, useGetCatalogCourses } from '@/api/generated';
import CourseCard from '@/components/course/CourseCard.vue';
import CourseCardGrid from '@/components/course/CourseCardGrid.vue';
import { Button } from '@/components/ui/button';
import { EmptyState } from '@/components/ui/empty-state';
import { cn } from '@/lib/utils';

// The wizard's first step: the published courses of the catalog as cards (ADR 0052), a page at a time, one of them
// chosen, marked by a check beside its title and a ring as well as its pressed Choose button. The catalog is read again
// each time the step shows, and a course published meanwhile comes first: the cards are the courses' own (by id), so a
// Choose button pointed at stays that course's (#477). The page shown is kept while the next one loads. The Choose
// button's label wraps, so a long title keeps it within its card. Once the catalog has answered, a status says which
// course is chosen; it is empty until one is.
const props = defineProps<{
  /** The course chosen, which may be one on another page (chosen through the address). */
  chosen?: CatalogCourseDto;
}>();
const emit = defineEmits<{ choose: [course: CatalogCourseDto] }>();

const none: CatalogCourseDto[] = [];
const pageSize = 20;

const { t, n } = useI18n();
const page = ref(1);
const { data, isPending, isFetching, isError, refetch, dataUpdatedAt } = useGetCatalogCourses(
  () => ({ page: page.value, pageSize }),
  { query: { placeholderData: (previous) => previous } },
);
const items = computed(() => data.value?.items ?? none);

const keyOf = (course: CatalogCourseDto) => course.courseId;
const isChosen = (course: CatalogCourseDto) => props.chosen?.courseId === course.courseId;
</script>

<template>
  <div class="flex flex-col gap-4">
    <!-- In the page from the first answer on, empty until a course is chosen, so a screen reader hears the choice. -->
    <p v-if="!isPending" role="status" class="text-body">
      <template v-if="chosen !== undefined">{{
        t('compliance.assign.course.chosen', { title: chosen.title })
      }}</template>
    </p>
    <div v-if="isError" role="alert" class="flex flex-col items-start gap-2">
      <p class="text-body">{{ t('compliance.assign.course.loadFailed') }}</p>
      <Button type="button" variant="outline" @click="refetch()">{{ t('compliance.assign.retry') }}</Button>
    </div>
    <CourseCardGrid
      v-else
      :items="items"
      :paging="data"
      :pending="isPending"
      :busy="isFetching"
      :item-key="keyOf"
      @update:page="(next) => (page = next)"
    >
      <template #card="{ item }">
        <CourseCard
          :title="item.title"
          :description="item.description"
          :thumbnail-url="item.thumbnailUrl"
          :received-at="dataUpdatedAt"
          :class="cn(isChosen(item) && 'ring-2 ring-primary')"
        >
          <template v-if="isChosen(item)" #title-adornment>
            <Check aria-hidden="true" class="size-5 shrink-0 text-primary" />
          </template>
          <template #meta>
            <span class="tabular-nums text-muted-foreground">
              {{ t('compliance.assign.course.version', { number: n(Number(item.versionNumber), 'integer') }) }}
            </span>
            {{ ' ' }}
            <span class="tabular-nums text-muted-foreground">
              {{
                t(
                  'compliance.assign.course.months',
                  { count: Number(item.validityMonths) },
                  Number(item.validityMonths),
                )
              }}
            </span>
          </template>
          <template #actions>
            <Button
              type="button"
              size="sm"
              class="h-auto min-h-8 max-w-full shrink py-1.5 text-left whitespace-normal wrap-anywhere"
              :variant="isChosen(item) ? 'default' : 'outline'"
              :aria-pressed="isChosen(item)"
              @click="emit('choose', item)"
            >
              {{ t('compliance.assign.course.choose', { title: item.title }) }}
            </Button>
          </template>
        </CourseCard>
      </template>
      <template #empty>
        <EmptyState>
          <template #icon><BookOpen /></template>
          {{ t('compliance.assign.course.empty') }}
        </EmptyState>
      </template>
    </CourseCardGrid>
  </div>
</template>
