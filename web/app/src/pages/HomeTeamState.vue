<script setup lang="ts">
import { Users } from '@lucide/vue';
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { RouterLink } from 'vue-router';
import { type MyPharmacyDto, useGetCompliancePharmaciesIdMatrix } from '@/api/generated';
import { Button } from '@/components/ui/button';
import { EmptyState } from '@/components/ui/empty-state';
import { Skeleton } from '@/components/ui/skeleton';
import { cn } from '@/lib/utils';
import HomeBlock from './HomeBlock.vue';
import HomeLink from './HomeLink.vue';

// The manager's block (#614): the team's state from the team matrix, how many mandatory courses are open in the
// pharmacy and how many of them overdue, and the way to assign, to the matrix and to the members. The matrix's tally
// covers every member whatever the page, so one row is all it asks for.
defineOptions({ name: 'HomeTeamState' });

const props = defineProps<{ pharmacy: MyPharmacyDto }>();

const { t, n } = useI18n();
const { data, isPending, isError } = useGetCompliancePharmaciesIdMatrix(
  () => props.pharmacy.id,
  () => ({ page: 1, pageSize: 1 }),
);

const failed = computed(() => isError.value && data.value === undefined);
const figures = computed(() =>
  data.value === undefined
    ? undefined
    : {
        assignments: Number(data.value.assignments),
        open: Number(data.value.openAssignments),
        overdue: Number(data.value.overdueAssignments),
      },
);
</script>

<template>
  <HomeBlock :title="t('home.team.title')" :busy="isPending">
    <div v-if="isPending" class="grid grid-cols-2 gap-4">
      <div v-for="figure in 2" :key="figure" class="flex flex-col gap-2">
        <Skeleton class="h-4 w-3/4" />
        <Skeleton class="h-9 w-12" />
      </div>
    </div>
    <p v-else-if="failed" role="alert" class="text-body text-destructive">{{ t('home.team.failed') }}</p>
    <EmptyState v-else-if="figures === undefined || figures.assignments === 0">
      <template #icon><Users /></template>
      {{ t('home.team.empty') }}
      <!-- Offered only to whom the host lets assign (#692); the backend's policy decides, the page follows it. -->
      <template v-if="pharmacy.canAssignCourses" #action>
        <Button as-child>
          <RouterLink to="/compliance/assign">{{ t('modules.compliance.pages.assign.title') }}</RouterLink>
        </Button>
      </template>
    </EmptyState>
    <template v-else>
      <p class="text-caption text-muted-foreground">{{ t('home.team.intro', { pharmacy: pharmacy.name }) }}</p>
      <dl class="grid grid-cols-2 gap-4">
        <div class="flex flex-col gap-1">
          <dt class="text-caption text-muted-foreground">{{ t('home.team.open') }}</dt>
          <dd class="text-display tabular-nums">{{ n(figures.open, 'integer') }}</dd>
        </div>
        <div class="flex flex-col gap-1">
          <dt class="text-caption text-muted-foreground">{{ t('home.team.overdue') }}</dt>
          <dd :class="cn('text-display tabular-nums', figures.overdue > 0 && 'text-destructive')">
            {{ n(figures.overdue, 'integer') }}
          </dd>
        </div>
      </dl>
    </template>
    <template #links>
      <HomeLink to="/catalog">{{ t('modules.catalog.title') }}</HomeLink>
      <HomeLink to="/compliance">{{ t('modules.compliance.title') }}</HomeLink>
      <HomeLink to="/organisation">{{ t('modules.organisation.title') }}</HomeLink>
    </template>
  </HomeBlock>
</template>
