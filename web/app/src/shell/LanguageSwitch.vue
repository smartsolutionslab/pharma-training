<script setup lang="ts">
import { LanguagesIcon } from '@lucide/vue';
import { computed, useId } from 'vue';
import { useI18n } from 'vue-i18n';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { i18n, type Language, type MessageKey } from '@/i18n';
import { useMenuFocusReturn } from '@/lib/useMenuFocusReturn';
import LanguageOptions from './LanguageOptions.vue';

// The public header's language switch: one button naming the current language, which opens a menu of the languages.
// Only PublicLayout shows it; in the shell the user menu switches the language.
const { t } = useI18n();
// The language shown, typed as one of the app's: vue-i18n's own locale is any string.
const { locale } = i18n.global;
const labelId = useId();
const returnFocus = useMenuFocusReturn('trigger');

// Each language is named in its own words, the same in both catalogs.
const labels: Record<Language, MessageKey> = { 'de-DE': 'language.de', 'en-GB': 'language.en' };
const current = computed(() => t(labels[locale.value]));
</script>

<template>
  <DropdownMenu>
    <DropdownMenuTrigger as-child>
      <Button ref="trigger" variant="ghost" size="sm" :aria-label="t('language.current', { language: current })">
        <LanguagesIcon aria-hidden="true" />
        <span :lang="locale">{{ current }}</span>
      </Button>
    </DropdownMenuTrigger>
    <DropdownMenuContent inline align="end" :aria-labelledby="labelId" @close-auto-focus="returnFocus">
      <DropdownMenuLabel :id="labelId">{{ t('language.label') }}</DropdownMenuLabel>
      <DropdownMenuSeparator />
      <LanguageOptions />
    </DropdownMenuContent>
  </DropdownMenu>
</template>
