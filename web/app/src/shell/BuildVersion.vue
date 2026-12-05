<script setup lang="ts">
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { type BuildInfo, buildInfo, commitAddress } from './buildInfo';

// The build the app runs, in the sidebar's footer: the short commit, linked to it, and when it was built for its deploy;
// dev without them. It hides with the labels when the sidebar collapses to its icons.
const props = withDefaults(defineProps<{ info?: BuildInfo }>(), { info: () => buildInfo });
const { t, d } = useI18n();
const short = computed(() => props.info.commit?.slice(0, 7));
</script>

<template>
  <p class="px-2 text-caption text-muted-foreground tabular-nums group-data-[collapsible=icon]:hidden">
    <a
      v-if="info.commit !== undefined"
      :href="commitAddress(info.commit)"
      :aria-label="t('build.version', { version: short })"
      class="rounded-sm underline-offset-4 hover:underline focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
      >{{ short }}</a
    >
    <template v-else>
      <span class="sr-only">{{ t('build.version', { version: t('build.development') }) }}</span>
      <span aria-hidden="true">{{ t('build.development') }}</span>
    </template>
    <template v-if="info.builtAt !== undefined">
      ·
      <time :datetime="info.builtAt.toISOString()">{{ d(info.builtAt, 'dateTime') }}</time>
    </template>
  </p>
</template>
