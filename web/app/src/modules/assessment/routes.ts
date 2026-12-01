import type { ModuleRoute } from '@/modules';
import ExaminationPage from './ExaminationPage.vue';
import ExaminationResultPage from './ExaminationResultPage.vue';
import { titleKey } from './titleKey';

export const route: ModuleRoute = {
  path: 'assessment',
  titleKey,
  audience: 'employee',
  // Tests are started from the course player; the module has no page of its own, its address leads to the courses.
  listed: false,
  redirect: '/learning',
  details: [
    {
      path: 'sessions/:sessionId',
      titleKey: 'modules.assessment.details.test.title',
      audience: 'employee',
      component: ExaminationPage,
    },
    {
      path: 'sessions/:sessionId/result',
      titleKey: 'modules.assessment.details.result.title',
      audience: 'employee',
      component: ExaminationResultPage,
    },
  ],
};
