import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query';
import { cleanup, render, screen } from '@testing-library/vue';
import { createPinia } from 'pinia';
import { afterEach, expect, test, vi } from 'vitest';
import AssistantPage from './AssistantPage.vue';
import type { ManagePermission } from './useCanManage';

// The agent panel has its own test; here it stands in, so this test checks the page around it.
vi.mock('@/agents/AgentPanel.vue', async () => {
  const { h } = await import('vue');
  return { default: { render: () => h('p', 'The agent panel') } };
});

// The page asks the module's permission probe, whose own test, useCanManage.test.ts, reads a 200, a 403 and a failure;
// here the answer is the test's. The page's axe check asks nothing of this, so a project that rewrites the page owns
// this test with it.
const probe = vi.hoisted(() => ({ permission: 'granted' as ManagePermission }));
vi.mock('./useCanManage', () => ({ useCanManage: () => probe.permission }));

// Without Vitest's globals, Testing Library does not unmount between tests by itself.
afterEach(cleanup);

test('the Assistant page offers Manage when the probe answers 200', () => {
  probe.permission = 'granted';
  render(AssistantPage, { global: { plugins: [createPinia(), [VueQueryPlugin, { queryClient: new QueryClient() }]] } });

  expect(screen.getByRole('heading', { name: 'Verwalten' })).toBeInTheDocument();
  expect(screen.queryByText('Die Berechtigungen für den Assistenten konnten nicht geladen werden.')).toBeNull();
});

test('the Assistant page offers no Manage when the probe refuses', () => {
  probe.permission = 'refused';
  render(AssistantPage, { global: { plugins: [createPinia(), [VueQueryPlugin, { queryClient: new QueryClient() }]] } });

  expect(screen.queryByRole('heading', { name: 'Verwalten' })).toBeNull();
  expect(screen.queryByText('Die Berechtigungen für den Assistenten konnten nicht geladen werden.')).toBeNull();
});

test('the Assistant page shows that its probe failed, not a refusal', () => {
  probe.permission = 'failed';
  render(AssistantPage, { global: { plugins: [createPinia(), [VueQueryPlugin, { queryClient: new QueryClient() }]] } });

  expect(screen.getByText('Die Berechtigungen für den Assistenten konnten nicht geladen werden.')).toHaveAttribute(
    'role',
    'alert',
  );
  expect(screen.queryByRole('heading', { name: 'Verwalten' })).toBeNull();
});
