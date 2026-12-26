import { type Settled, settle } from './settle';

/** `settle` for a change whose caller needs no answer: it says only whether the change was made, or why it failed. */
export function settleChange(change: Promise<unknown>): Promise<Settled<undefined>> {
  return settle(change.then(() => undefined));
}
