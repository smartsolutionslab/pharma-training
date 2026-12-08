<script setup lang="ts">
import { computed, nextTick, ref, useId } from 'vue';
import { useI18n } from 'vue-i18n';
import { RouterLink } from 'vue-router';
import AgentPanel from '@/agents/AgentPanel.vue';
import type { OrganisationMembershipRole } from '@/api/generated';
import { Button } from '@/components/ui/button';
import { useAssistantContext } from '@/modules/assistant/useAssistantContext';
import { useCanReach } from '@/shell/useCanReach';
import { useCurrentPharmacy } from '@/shell/useCurrentPharmacy';
import HomeEditorialWork from './HomeEditorialWork.vue';
import HomeMyCourses from './HomeMyCourses.vue';
import HomeTeamState from './HomeTeamState.vue';

defineOptions({ name: 'HomePage' });

const { t } = useI18n();
/** A member's role as the glossary names it, from the API's enum value. */
const roleOf = (role: OrganisationMembershipRole) => t(`glossary.membershipRole.${role}`);

// With several pharmacies and none chosen, the start page asks the user to choose the one they work in.
const { status, memberships, current, choose } = useCurrentPharmacy();
const asksForPharmacy = computed(
  () => status.value === 'ready' && memberships.value.length > 1 && current.value === undefined,
);
// With none at all, it leads the user to register their pharmacy, or to ask its manager for an invitation.
const hasNoPharmacy = computed(() => status.value === 'ready' && memberships.value.length === 0);
// The blocks by role (#614), each for the audience of the pages it leads to (src/modules/*/routes.ts), as the shell
// decides who sees a page: a member of the chosen pharmacy, one who may manage it, and the realm role editor. Hiding is
// a convenience: the host's policies decide what each block's request answers.
const forEmployees = useCanReach('employee');
const forManagers = useCanReach('manager');
const forEditors = useCanReach('editor');
// The AI assistant (#617), the page's main element, for every signed-in user: the same panel as the assistant's page,
// whose runs carry the pharmacy the user works in. It starts once that is known: the memberships loaded, and with
// several of them one chosen. What the agent may do the host's policies decide, and the user confirms its writes.
const assistantStarts = computed(() => status.value === 'ready' && !asksForPharmacy.value);
const { state, describeArgument } = useAssistantContext();
const assistantHeadingId = useId();
const headingId = useId();
const noPharmacyHeadingId = useId();
const title = ref<HTMLHeadingElement | null>(null);

// The chosen button goes away with the prompt: focus moves to the page's heading rather than falling to the body.
async function chooseAndFocus(id: string) {
  choose(id);
  await nextTick();
  title.value?.focus();
}
</script>

<template>
  <!-- One grid for the whole page: the headings and prompts span it, and the assistant is one of its blocks, beside the first
       role block on a wide window and as wide as each on a narrow one (the role blocks' own grid gives way to it there). -->
  <main class="grid items-start gap-6 lg:grid-cols-2">
    <h1 ref="title" tabindex="-1" class="text-title focus:outline-none lg:col-span-2">{{ t('app.name') }}</h1>
    <!-- The AI assistant (#617), the page's first block; until it starts, the slot is empty and takes no room. -->
    <div data-slot="assistant" class="min-w-0 empty:hidden">
      <section
        v-if="assistantStarts"
        :aria-labelledby="assistantHeadingId"
        class="flex min-w-0 flex-col rounded-xl border bg-card text-card-foreground shadow-elevation-1"
      >
        <h2 :id="assistantHeadingId" class="px-4 pt-4 text-body font-semibold">{{ t('home.assistant.title') }}</h2>
        <AgentPanel agent="assistant" :state="state" :describe-argument="describeArgument" />
      </section>
    </div>
    <section v-if="asksForPharmacy" :aria-labelledby="headingId" class="flex flex-col gap-2 lg:col-span-2">
      <h2 :id="headingId" class="text-body font-semibold">{{ t('home.choosePharmacy') }}</h2>
      <ul class="flex flex-col gap-2">
        <li v-for="membership in memberships" :key="membership.id">
          <!-- A long name wraps inside the button, which keeps to the page's width on a phone. -->
          <Button
            variant="outline"
            class="h-auto max-w-full flex-col items-start text-left whitespace-normal"
            @click="chooseAndFocus(membership.id)"
          >
            <span class="max-w-full text-body font-medium wrap-anywhere">{{ membership.name }}</span>
            <span class="text-caption text-muted-foreground">{{ roleOf(membership.role) }}</span>
          </Button>
        </li>
      </ul>
    </section>
    <section
      v-if="hasNoPharmacy"
      :aria-labelledby="noPharmacyHeadingId"
      class="flex flex-col items-start gap-2 lg:col-span-2"
    >
      <h2 :id="noPharmacyHeadingId" class="text-body font-semibold">{{ t('home.noPharmacy.title') }}</h2>
      <p class="text-body">{{ t('home.noPharmacy.text') }}</p>
      <RouterLink to="/organisation/register" class="text-body text-primary underline underline-offset-4">
        {{ t('shell.pharmacy.register') }}
      </RouterLink>
    </section>
    <div class="grid items-start gap-6 lg:contents">
      <HomeMyCourses v-if="forEmployees && current !== undefined" :pharmacy="current" />
      <HomeTeamState v-if="forManagers && current !== undefined" :pharmacy="current" />
      <HomeEditorialWork v-if="forEditors" />
    </div>
  </main>
</template>
