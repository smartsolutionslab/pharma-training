<script setup lang="ts">
import { BookOpenCheck } from '@lucide/vue';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { RouterLink } from 'vue-router';
import { type ComplianceMyAssignmentDto, type MyPharmacyDto, useGetComplianceMeAssignments } from '@/api/generated';
import AssignmentStatusLabel from '@/components/status/AssignmentStatusLabel.vue';
import { EmptyState } from '@/components/ui/empty-state';
import { Skeleton } from '@/components/ui/skeleton';
import { calendarDate } from '@/i18n/formats';
import { cn } from '@/lib/utils';
import { coursePath } from '@/modules/learning/coursePath';
import HomeBlock from './HomeBlock.vue';
import HomeLink from './HomeLink.vue';

// The employee's block (#614): their open courses in the pharmacy, the first few in the host's order (overdue first,
// then by due date), each with its deadline, and the way to all of them. Tests are opened from a course: Assessment has
// no page of its own, so there is no link to it here.
defineOptions({ name: 'HomeMyCourses' });

const props = defineProps<{ pharmacy: MyPharmacyDto }>();

/** The start page shows the first few; the rest are a click away. */
const shownCourses = 5;
const none: ComplianceMyAssignmentDto[] = [];

const { t, d, n } = useI18n();
const { data, isPending, isError } = useGetComplianceMeAssignments(() => ({
  pharmacyId: props.pharmacy.id,
  page: 1,
  pageSize: shownCourses,
}));

const items = computed(() => data.value?.items ?? none);
const total = computed(() => Number(data.value?.totalCount ?? 0));
const failed = computed(() => isError.value && data.value === undefined);

const dueLine = (assignment: ComplianceMyAssignmentDto) =>
  t(assignment.state === 'Overdue' ? 'learning.myCourses.dueOverdue' : 'learning.myCourses.due', {
    date: d(calendarDate(assignment.dueDate), 'date'),
  });
</script>

<template>
  <HomeBlock :title="t('home.myCourses.title')" :busy="isPending">
    <div v-if="isPending" class="flex flex-col gap-4">
      <div v-for="row in 3" :key="row" class="flex flex-col gap-2">
        <Skeleton class="h-5 w-2/3" />
        <Skeleton class="h-4 w-1/3" />
      </div>
    </div>
    <p v-else-if="failed" role="alert" class="text-body text-destructive">{{ t('home.myCourses.failed') }}</p>
    <EmptyState v-else-if="items.length === 0">
      <template #icon><BookOpenCheck /></template>
      {{ t('home.myCourses.empty', { pharmacy: pharmacy.name }) }}
    </EmptyState>
    <template v-else>
      <p class="text-caption text-muted-foreground tabular-nums">
        {{ t('home.myCourses.count', { count: n(total, 'integer') }, total) }}
      </p>
      <ul class="flex flex-col divide-y">
        <li v-for="assignment in items" :key="assignment.assignmentId" class="flex flex-col gap-1 py-3 first:pt-0">
          <h3 class="text-body font-medium wrap-anywhere">
            <RouterLink
              v-if="assignment.startCourseVersionId !== null"
              :to="coursePath(assignment.startCourseVersionId)"
              class="hover:underline"
            >
              {{ assignment.courseTitle }}
            </RouterLink>
            <template v-else>{{ assignment.courseTitle }}</template>
          </h3>
          <p class="flex flex-wrap items-center gap-x-3 text-caption">
            <AssignmentStatusLabel :status="assignment.state" />
            <span
              :class="
                cn(
                  'tabular-nums',
                  assignment.state === 'Overdue' ? 'font-medium text-destructive' : 'text-muted-foreground',
                )
              "
              >{{ dueLine(assignment) }}</span
            >
          </p>
        </li>
      </ul>
    </template>
    <template #links>
      <HomeLink to="/learning">{{ t('modules.learning.title') }}</HomeLink>
    </template>
  </HomeBlock>
</template>
