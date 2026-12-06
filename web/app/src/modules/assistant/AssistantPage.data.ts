import type { PermissionDto } from '@/api/generated';

// The example data AssistantPage's axe check shows the page with, by hook of the generated client. The page asks the
// host one thing, whether the developer may manage the assistant (GET /assistant/permissions/manage), and shows the
// Manage heading when it answers; its agent panel streams over AG-UI, outside the generated client, and starts empty.
export const examples: Record<string, unknown> = {
  useGetAssistantPermissionsManage: { name: 'assistant.manage' } satisfies PermissionDto,
};

// The page lists nothing, so it has nothing that could be empty: the permission is granted or it is not.
export const emptyExamples: Record<string, unknown> = {};
