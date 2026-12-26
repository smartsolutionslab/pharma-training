import { type QueryClient, useQueryClient } from '@tanstack/vue-query';
import { type MaybeRefOrGetter, toValue } from 'vue';
import {
  type EditorialCourseVersionDto,
  getGetEditorialCourseVersionsIdQueryKey,
  usePutEditorialCourseVersionsIdChaptersOrder,
} from '@/api/generated';
import { errorText } from '@/i18n/errorText';
import { notify } from '@/lib/notify';
import { reportedByTheScreen } from '@/lib/reportedByTheScreen';

/** The version with its chapters in the order given, numbered from 1; a chapter the order does not name stays out. */
function inOrder(version: EditorialCourseVersionDto, order: string[]): EditorialCourseVersionDto {
  const chapters = order.flatMap((id) => version.chapters.filter((each) => each.id === id));
  return { ...version, chapters: chapters.map((chapter, index) => ({ ...chapter, position: index + 1 })) };
}

/** A version's orders on their way: those being sent, until the last has settled, and the latest one waiting. */
interface Queue {
  sending: Promise<void>;
  /** The latest order made while another was on its way, sent once it has settled. */
  waiting?: string[];
}

/**
 * The versions whose orders are on their way, per query client (the app has one), by version id. A queue outlives the
 * list that started it: the page mounts a list of its own each time a version is opened (#689), and a list opened again
 * joins the queue still on its way for its version, so its newer order waits and replaces any order waiting from the
 * list before. A version's entry goes once its queue is idle.
 */
const queues = new WeakMap<QueryClient, Map<string, Queue>>();

function queuesOf(queryClient: QueryClient): Map<string, Queue> {
  let ofClient = queues.get(queryClient);
  if (ofClient === undefined) {
    ofClient = new Map();
    queues.set(queryClient, ofClient);
  }
  return ofClient;
}

/** How many queues are on their way, of every version: the page asks before it is left until none is. */
let busy = 0;

/**
 * Until every order has settled, leaving or reloading the page asks the browser's confirmation first: the list already
 * shows the order, so leaving would drop it without a word. It stays while the list is gone (another page of the app),
 * since the order is still on its way, and goes once nothing more is to be sent.
 */
function askBeforeLeaving(event: BeforeUnloadEvent) {
  event.preventDefault();
}

/**
 * Puts the version's chapters in a new order (PUT .../chapters/order, every chapter's id). It is optimistic: the new
 * order is in the version's cache before the host answers, so the list moves at once. Orders go out one at a time: a
 * move made while one is on its way waits for it, and only the latest of such moves is sent, so the host cannot save
 * an older order over a newer one. That holds for the version across lists: one opened again joins the orders still
 * on their way. A refusal puts back the last order the host accepted, drops a move still waiting and says so, once, by
 * the refusal's code (errorText). Once nothing more is to be sent, the version is read again. While an order is not yet
 * settled, leaving or reloading the page asks first.
 */
export function useReorderChapters(versionId: MaybeRefOrGetter<string>) {
  const queryClient = useQueryClient();
  const { mutateAsync } = usePutEditorialCourseVersionsIdChaptersOrder({ mutation: { onError: reportedByTheScreen } });

  /**
   * Sends the order, then any waiting one; on a refusal restores `accepted`, the version as the host last took it. It
   * goes on when the list that started it is gone.
   */
  async function send(
    queue: Queue,
    id: string,
    order: string[],
    accepted: EditorialCourseVersionDto | undefined,
  ): Promise<void> {
    const queryKey = getGetEditorialCourseVersionsIdQueryKey(id);
    let next: string[] | undefined = order;
    let saved = accepted;
    try {
      while (next !== undefined) {
        const current: string[] = next;
        try {
          await mutateAsync({ id, data: { chapters: current } });
        } catch (error) {
          queue.waiting = undefined;
          if (saved !== undefined) {
            queryClient.setQueryData(queryKey, saved);
          }
          notify.failure(errorText(error, 'editorial.chapters.reorderFailed'));
          return;
        }
        saved = saved === undefined ? undefined : inOrder(saved, current);
        next = queue.waiting;
        queue.waiting = undefined;
      }
    } finally {
      queuesOf(queryClient).delete(id);
      busy -= 1;
      if (busy === 0) {
        window.removeEventListener('beforeunload', askBeforeLeaving);
      }
      await queryClient.invalidateQueries({ queryKey });
    }
  }

  const reorder = async (order: string[]): Promise<void> => {
    const id = toValue(versionId);
    const queryKey = getGetEditorialCourseVersionsIdQueryKey(id);
    // A read on its way would otherwise put the old order back over the new one.
    await queryClient.cancelQueries({ queryKey });
    const previous = queryClient.getQueryData<EditorialCourseVersionDto>(queryKey);
    if (previous !== undefined) {
      queryClient.setQueryData(queryKey, inOrder(previous, order));
    }
    const ofClient = queuesOf(queryClient);
    const onItsWay = ofClient.get(id);
    if (onItsWay !== undefined) {
      onItsWay.waiting = order;
      return onItsWay.sending;
    }
    busy += 1;
    window.addEventListener('beforeunload', askBeforeLeaving);
    const queue: Queue = { sending: Promise.resolve() };
    ofClient.set(id, queue);
    queue.sending = send(queue, id, order, previous);
    return queue.sending;
  };

  return { reorder };
}
