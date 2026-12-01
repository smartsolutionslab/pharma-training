<script setup lang="ts">
import { useI18n } from 'vue-i18n';
import { DropdownMenuRadioGroup, DropdownMenuRadioItem } from '@/components/ui/dropdown-menu';
import { type Language, languages, type MessageKey, setLanguage } from '@/i18n';

// The languages as radio items of a menu, the current one checked: the user menu's language submenu and the public
// header's language switch show them.
const { t, locale } = useI18n();

// Each language is named in its own words, the same in both catalogs, and carries its own lang.
const labels: Record<Language, MessageKey> = { 'de-DE': 'language.de', 'en-GB': 'language.en' };

function isLanguage(value: unknown): value is Language {
  return languages.some((language) => language === value);
}

function pick(value: unknown) {
  if (isLanguage(value)) {
    setLanguage(value);
  }
}
</script>

<template>
  <DropdownMenuRadioGroup :model-value="locale" @update:model-value="pick">
    <DropdownMenuRadioItem v-for="language in languages" :key="language" :value="language" :lang="language">
      {{ t(labels[language]) }}
    </DropdownMenuRadioItem>
  </DropdownMenuRadioGroup>
</template>
