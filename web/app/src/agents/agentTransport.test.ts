import { ESLint } from 'eslint';
import { describe, expect, test } from 'vitest';

// connectAgent is the one place that talks AG-UI to the host by hand (docs/adr/0059): lint refuses HttpAgent anywhere
// else. The resolved config is checked, since a later block that sets the same rule replaces the earlier one whole.
// Vitest runs in web/app, where eslint.config.js is.
const eslint = new ESLint({ cwd: process.cwd() });

const source =
  "import { HttpAgent } from '@ag-ui/client';\nexport const agent = new HttpAgent({ url: '/api/agents/x' });\n";

async function messages(path: string) {
  const [result] = await eslint.lintText(source, { filePath: path });
  return (result?.messages ?? []).map((message) => message.message);
}

describe('the AG-UI transport', () => {
  test.each(['src/modules/assistant/OwnAgent.ts', 'src/agents/useAgent.ts', 'src/shell/OwnAgent.ts'])(
    'is refused in %s',
    async (path) => {
      expect(await messages(path)).toContain(
        'Talk to an agent through connectAgent; only src/agents/connectAgent.ts calls the host by hand.',
      );
    },
  );

  test('is allowed in src/agents/connectAgent.ts', async () => {
    expect(await messages('src/agents/connectAgent.ts')).not.toContain(
      'Talk to an agent through connectAgent; only src/agents/connectAgent.ts calls the host by hand.',
    );
  });
});
