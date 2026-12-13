import { cleanup, render, screen } from '@testing-library/vue';
import { afterEach, expect, onTestFinished, test } from 'vitest';
import { defineComponent, h, ref } from 'vue';
import { type FocusTarget, useFocusAfter } from './useFocusAfter';

afterEach(cleanup);

/** Whether the page shows its second button; the tests take it away and bring it back. */
const showsSecond = ref(true);
let focusAfter: (targets: FocusTarget[], change?: Promise<unknown>) => Promise<HTMLElement | undefined>;

// A page with a heading that can take the focus, a disabled button, and a button that comes and goes.
const Page = defineComponent({
  setup() {
    focusAfter = useFocusAfter();
    return () =>
      h('div', [
        h('h2', { id: 'heading', tabindex: -1 }, 'Chapters'),
        h('button', { id: 'disabled', type: 'button', disabled: true }, 'Disabled'),
        showsSecond.value ? h('button', { id: 'second', type: 'button' }, 'Second') : null,
      ]);
  },
});

function renderPage(second = true) {
  showsSecond.value = second;
  return render(Page);
}

test('focuses the first target that is on the page, in the order given', async () => {
  renderPage();

  const focused = await focusAfter(['missing', 'second', 'heading']);

  expect(screen.getByRole('button', { name: 'Second' })).toHaveFocus();
  expect(focused).toBe(screen.getByRole('button', { name: 'Second' }));
});

test('passes over a disabled target', async () => {
  renderPage();

  await focusAfter(['disabled', 'heading']);

  expect(screen.getByRole('heading', { name: 'Chapters' })).toHaveFocus();
});

test('finds a target by a function as well as by its id', async () => {
  renderPage();

  await focusAfter([() => null, () => screen.queryByRole('button', { name: 'Second' })]);

  expect(screen.getByRole('button', { name: 'Second' })).toHaveFocus();
});

test('waits for the change and for the page to show it before it looks for the targets', async () => {
  renderPage(false);
  let done = () => {};
  const change = new Promise<void>((resolve) => {
    // The change is done before Vue has rendered what it changed.
    done = () => {
      resolve();
      showsSecond.value = true;
    };
  });

  const focusing = focusAfter(['second', 'heading'], change);
  done();
  await focusing;

  expect(screen.getByRole('button', { name: 'Second' })).toHaveFocus();
});

test('with no target on the page, leaves the focus where it is', async () => {
  renderPage(false);
  const heading = screen.getByRole('heading', { name: 'Chapters' });
  heading.focus();

  const focused = await focusAfter(['second', 'missing']);

  expect(focused).toBeUndefined();
  expect(heading).toHaveFocus();
});

test('focuses nothing once the component has gone', async () => {
  const { unmount } = renderPage();
  // An element that outlives the component, so only its being gone keeps the focus from moving.
  const elsewhere = document.createElement('button');
  document.body.append(elsewhere);
  onTestFinished(() => elsewhere.remove());

  const focusing = focusAfter([() => elsewhere]);
  unmount();

  expect(await focusing).toBeUndefined();
  expect(elsewhere).not.toHaveFocus();
});
