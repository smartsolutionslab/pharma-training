import type { ModuleRoute } from '@/modules';
import AssistantPage from './AssistantPage.vue';
import { titleKey } from './titleKey';

// Every signed-in user talks to the assistant; what it may do for them their own rights decide (docs/adr/0059).
export const route: ModuleRoute = { path: 'assistant', titleKey, audience: 'signed-in', component: AssistantPage };
