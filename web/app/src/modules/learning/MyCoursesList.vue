<script setup lang="ts">
import { useId, useTemplateRef } from 'vue';
import { useI18n } from 'vue-i18n';
import type { ComplianceMyAssignmentDto, PagedResultOfComplianceMyAssignmentDto } from '@/api/generated';
import CourseCardGrid from '@/components/course/CourseCardGrid.vue';
import MyCourseItem from './MyCourseItem.vue';

// My courses as a grid of cards, not DataTable (#38, Q3; ADR 0052): Start or Continue always shows, and an overdue
// course is highlighted. The cards keep the host's order. While the first page loads, skeleton cards take the section's
// place, so its heading comes with the list; with nothing assigned, the empty slot; below the cards, which of how many
// they are, which describes the list, and Previous and Next for more than one page (CourseCardGrid).
defineProps<{
  items: ComplianceMyAssignmentDto[];
  /** The page of courses, as the host answers it; none while it loads. */
  paging: PagedResultOfComplianceMyAssignmentDto | undefined;
  /** The first load: skeleton cards in the list's place. */
  pending: boolean;
  /** A load of any kind, the first or another page's. */
  busy: boolean;
  /** When the page shown was received (the query's dataUpdatedAt), for its thumbnails' URLs. */
  receivedAt: number;
}>();

const emit = defineEmits<{ 'update:page': [page: number] }>();

defineSlots<{ empty: () => unknown }>();

const { t } = useI18n();
const headingId = useId();
const heading = useTemplateRef<HTMLElement>('heading');

const keyOf = (assignment: ComplianceMyAssignmentDto) => assignment.assignmentId;

function focusHeading() {
  heading.value?.focus();
}

function goTo(page: number) {
  emit('update:page', page);
  focusHeading();
}

defineExpose({ focusHeading });
</script>

<template>
  <CourseCardGrid v-if="pending" :items="items" :paging="paging" pending :busy="busy" :item-key="keyOf">
    <template #card="{ item }">
      <MyCourseItem :assignment="item" :received-at="receivedAt" />
    </template>
  </CourseCardGrid>
  <section v-else :aria-labelledby="headingId" class="flex min-w-0 flex-col gap-4">
    <h2 :id="headingId" ref="heading" tabindex="-1" class="text-body font-semibold outline-none">
      {{ t('learning.myCourses.list.title') }}
    </h2>
    <CourseCardGrid :items="items" :paging="paging" :pending="false" :busy="busy" :item-key="keyOf" @update:page="goTo">
      <template #card="{ item }">
        <MyCourseItem :assignment="item" :received-at="receivedAt" />
      </template>
      <template #empty>
        <slot name="empty" />
      </template>
    </CourseCardGrid>
  </section>
</template>
