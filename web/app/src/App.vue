<script setup lang="ts">
import { computed } from 'vue';
import { useI18n } from 'vue-i18n';
import { RouterLink, RouterView, useRouter } from 'vue-router';
import { Separator } from '@/components/ui/separator';
import {
  Sidebar,
  SidebarContent,
  SidebarFooter,
  SidebarHeader,
  SidebarInset,
  SidebarProvider,
  SidebarRail,
  SidebarTrigger,
} from '@/components/ui/sidebar';
import { Toaster } from '@/components/ui/sonner';
import AudienceGate from '@/shell/AudienceGate.vue';
import Breadcrumbs from '@/shell/Breadcrumbs.vue';
import CommandPalette from '@/shell/CommandPalette.vue';
import { isPublicAddress } from '@/shell/audience';
import PharmacySwitcher from '@/shell/PharmacySwitcher.vue';
import PublicLayout from '@/shell/PublicLayout.vue';
import AppLogo from '@/shell/AppLogo.vue';
import BuildVersion from '@/shell/BuildVersion.vue';
import ShellNavigation from '@/shell/ShellNavigation.vue';
import ThemeToggle from '@/theme/ThemeToggle.vue';
import UserMenu from '@/auth/UserMenu.vue';

// The app shell: a sidebar with the pharmacy switcher and every module's page the user may see (each module's routes.ts
// adds its own), the breadcrumbs and the command palette above the page, the page if it is for the user, and the toasts.
// A public page (#54) renders in the public layout instead. App renders only once SignedIn has seen the router's first
// navigation settle, failed or not, so the address it reads is already the one that navigation left.
const { t } = useI18n();

const router = useRouter();
const isPublic = computed(() => isPublicAddress(router.currentRoute.value.path));
</script>

<template>
  <PublicLayout v-if="isPublic" />
  <SidebarProvider v-else class="has-data-[variant=inset]:bg-transparent">
    <Sidebar variant="inset">
      <SidebarHeader>
        <RouterLink
          to="/"
          class="rounded-md px-2 py-2 focus-visible:ring-2 focus-visible:ring-sidebar-ring focus-visible:outline-none"
          ><AppLogo
        /></RouterLink>
        <PharmacySwitcher />
      </SidebarHeader>
      <SidebarContent>
        <ShellNavigation />
      </SidebarContent>
      <SidebarFooter>
        <ThemeToggle />
        <BuildVersion />
      </SidebarFooter>
      <SidebarRail />
    </Sidebar>
    <SidebarInset>
      <!-- Above the page (z-30 over its sticky table headers and popovers), so the menus it holds are too; the blur is
           its ::before's, as a backdrop-filter on the header itself would make it the containing block of their fixed
           position and carry them with the page when something scrolls it. -->
      <header
        class="relative z-30 flex h-12 shrink-0 items-center gap-2 border-b bg-glass px-4 before:pointer-events-none before:absolute before:inset-0 before:-z-10 before:rounded-[inherit] before:backdrop-blur-md md:rounded-t-xl"
      >
        <SidebarTrigger class="-ml-1" />
        <Separator orientation="vertical" class="mr-2 data-[orientation=vertical]:h-4" />
        <!-- The breadcrumbs and the search compact by the room this group has beside the user, not by the window's
             width: beside the expanded sidebar the header is far narrower than the window. It is the container, not
             the header: a container's layout containment would make it the containing block of the user menu's fixed
             position. The search's dialog renders at the end of the body. -->
        <div class="@container/tools flex min-w-0 flex-1 items-center gap-2">
          <Breadcrumbs class="min-w-0" />
          <CommandPalette />
        </div>
        <UserMenu />
      </header>
      <div class="flex min-w-0 flex-1 flex-col p-4 md:p-6 lg:p-8">
        <AudienceGate>
          <RouterView />
        </AudienceGate>
      </div>
    </SidebarInset>
    <Toaster :container-aria-label="t('toasts.region')" :toast-options="{ closeButtonAriaLabel: t('toasts.close') }" />
  </SidebarProvider>
</template>
