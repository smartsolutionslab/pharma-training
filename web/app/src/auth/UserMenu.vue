<script setup lang="ts">
import { LogOutIcon, UserIcon } from '@lucide/vue';
import { computed, useId } from 'vue';
import { useI18n } from 'vue-i18n';
import { useCurrentUser } from '@/api/useCurrentUser';
import { Avatar, AvatarFallback } from '@/components/ui/avatar';
import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuSub,
  DropdownMenuSubContent,
  DropdownMenuSubTrigger,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { initialsOf } from '@/auth/initials';
import { useAuth } from '@/auth/useAuth';
import { i18n } from '@/i18n';
import { languageNames } from '@/shell/languageNames';
import { useMenuFocusReturn } from '@/lib/useMenuFocusReturn';
import LanguageOptions from '@/shell/LanguageOptions.vue';

// The header's user menu: the signed-in user's initials and name, as the host's /me names them, opening a menu with
// the language and Sign out.
const { signoutRedirect } = useAuth();
const name = useCurrentUser();
const { t } = useI18n();
// The language shown, typed as one of the app's: vue-i18n's own locale is any string.
const { locale } = i18n.global;
const labelId = useId();
const languagesId = useId();
const returnFocus = useMenuFocusReturn('trigger');

const signedIn = computed(() =>
  name.value === undefined ? t('auth.signedIn') : t('auth.signedInAs', { name: name.value }),
);
const initials = computed(() => (name.value === undefined ? '' : initialsOf(name.value)));
const currentLanguage = computed(() => t('language.current', { language: t(languageNames[locale.value]) }));
</script>

<template>
  <DropdownMenu>
    <DropdownMenuTrigger as-child>
      <Button ref="trigger" variant="ghost" size="sm" class="max-w-48 sm:max-w-56" :aria-label="signedIn">
        <Avatar class="size-6" aria-hidden="true">
          <AvatarFallback class="bg-primary text-caption text-primary-foreground">
            <template v-if="initials !== ''">{{ initials }}</template>
            <UserIcon v-else class="size-4" />
          </AvatarFallback>
        </Avatar>
        <span v-if="name !== undefined" class="hidden max-w-40 truncate sm:inline">{{ name }}</span>
      </Button>
    </DropdownMenuTrigger>
    <!-- No wider than the room the window leaves it, so a long name's label shortens rather than widening the menu. -->
    <DropdownMenuContent
      inline
      align="end"
      class="max-w-(--reka-dropdown-menu-content-available-width) min-w-56"
      :aria-labelledby="labelId"
      @close-auto-focus="returnFocus"
    >
      <DropdownMenuLabel :id="labelId" class="truncate">{{ signedIn }}</DropdownMenuLabel>
      <DropdownMenuSeparator />
      <DropdownMenuSub>
        <DropdownMenuSubTrigger>{{ currentLanguage }}</DropdownMenuSubTrigger>
        <DropdownMenuSubContent inline :aria-labelledby="languagesId">
          <!-- reka labels a submenu by its trigger with aria-labelledby, which an aria-label cannot override. -->
          <span :id="languagesId" hidden>{{ t('language.label') }}</span>
          <LanguageOptions />
        </DropdownMenuSubContent>
      </DropdownMenuSub>
      <DropdownMenuSeparator />
      <DropdownMenuItem @select="signoutRedirect()">
        <LogOutIcon aria-hidden="true" />
        {{ t('auth.signOut') }}
      </DropdownMenuItem>
    </DropdownMenuContent>
  </DropdownMenu>
</template>
