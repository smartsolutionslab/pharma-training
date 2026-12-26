import { expect, test } from 'vitest';
import { settleChange } from './settleChange';

test('a change that succeeds settles to ok without what the host answered', async () => {
  const settled = await settleChange(Promise.resolve({ id: '0193c1f2' }));

  expect(settled).toEqual({ ok: true, value: undefined });
});

test('a change that fails settles to its error instead of throwing', async () => {
  const refusal = new Error('Refused');

  const settled = await settleChange(Promise.reject(refusal));

  expect(settled).toEqual({ ok: false, error: refusal });
});
