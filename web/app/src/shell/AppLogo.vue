<script setup lang="ts">
import { computed, useId } from 'vue';
import { useI18n } from 'vue-i18n';
import { brandMark } from './brandMark';

defineOptions({ name: 'AppLogo' });

// The app's logo: a pharmacy cross with a tick in a tile from the brand's blue to its turquoise, and the name beside it.
// It is one image, named after the app (app.name), so screen readers hear the name once and not the drawing.
const { t } = useI18n();
const gradient = useId();
// The name's first word in the text's colour, the rest in the brand's gradient.
const words = computed(() => {
  const [first = '', ...rest] = t('app.name').split(' ');
  return { first, rest: rest.join(' ') };
});
</script>

<template>
  <svg
    role="img"
    :aria-label="t('app.name')"
    viewBox="0 0 196 36"
    class="h-8 w-auto"
    xmlns="http://www.w3.org/2000/svg"
  >
    <defs>
      <linearGradient :id="gradient" x1="0" y1="0" x2="1" y2="1">
        <stop offset="0" stop-color="var(--brand-blue)" />
        <stop offset="1" stop-color="var(--brand-turquoise)" />
      </linearGradient>
    </defs>
    <rect width="36" height="36" rx="9" :fill="`url(#${gradient})`" />
    <path :d="brandMark.cross" fill="white" />
    <path
      :d="brandMark.tick"
      fill="none"
      :stroke="`url(#${gradient})`"
      stroke-width="2.6"
      stroke-linecap="round"
      stroke-linejoin="round"
    />
    <text x="46" y="24.5" font-size="17" font-family="inherit">
      <tspan font-weight="700" fill="currentColor">{{ words.first }}</tspan>
      <tspan dx="5" font-weight="500" :fill="`url(#${gradient})`">{{ words.rest }}</tspan>
    </text>
  </svg>
</template>
