<script setup lang="ts">
import { MonitorIcon, MoonIcon, SunIcon } from '@lucide/vue';
import { type Component, computed, ref, useId, watchEffect } from 'vue';
import { useI18n } from 'vue-i18n';
import type { MessageKey } from '@/i18n';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuLabel,
  DropdownMenuRadioGroup,
  DropdownMenuRadioItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { useMenuFocusReturn } from '@/lib/useMenuFocusReturn';
import { applyTheme, onSystemThemeChange, storedTheme, storeTheme, type Theme, themes } from './theme';

// Switches the app between the light theme, the dark one and the system's, and remembers the choice: one button that
// shows the current choice and opens a menu of the three.
const labels: Record<Theme, MessageKey> = { light: 'theme.light', dark: 'theme.dark', system: 'theme.system' };
const icons: Record<Theme, Component> = { light: SunIcon, dark: MoonIcon, system: MonitorIcon };
const { t } = useI18n();
const theme = ref<Theme>(storedTheme());
const labelId = useId();
const current = computed(() => t(labels[theme.value]));
const returnFocus = useMenuFocusReturn('trigger');

// Synchronously, so a choice shows at once.
watchEffect(
  (onCleanup) => {
    applyTheme(theme.value);
    if (theme.value === 'system') {
      onCleanup(onSystemThemeChange(() => applyTheme('system')));
    }
  },
  { flush: 'sync' },
);

function choose(option: Theme) {
  storeTheme(option);
  theme.value = option;
}

function isTheme(value: unknown): value is Theme {
  return themes.some((option) => option === value);
}

function pick(value: unknown) {
  if (isTheme(value)) {
    choose(value);
  }
}
</script>

<template>
  <DropdownMenu>
    <DropdownMenuTrigger as-child>
      <Button
        ref="trigger"
        variant="ghost"
        size="sm"
        class="self-start"
        :aria-label="t('theme.current', { theme: current })"
      >
        <component :is="icons[theme]" aria-hidden="true" />
        {{ current }}
      </Button>
    </DropdownMenuTrigger>
    <DropdownMenuContent inline align="start" side="top" :aria-labelledby="labelId" @close-auto-focus="returnFocus">
      <DropdownMenuLabel :id="labelId">{{ t('theme.label') }}</DropdownMenuLabel>
      <DropdownMenuSeparator />
      <DropdownMenuRadioGroup :model-value="theme" @update:model-value="pick">
        <DropdownMenuRadioItem v-for="option in themes" :key="option" :value="option">
          <component :is="icons[option]" aria-hidden="true" />
          {{ t(labels[option]) }}
        </DropdownMenuRadioItem>
      </DropdownMenuRadioGroup>
    </DropdownMenuContent>
  </DropdownMenu>
</template>
