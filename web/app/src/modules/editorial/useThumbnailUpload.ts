import { onBeforeUnmount, readonly, ref } from 'vue';
import {
  type EditorialThumbnailType,
  postEditorialCourseVersionsIdThumbnailUploads,
  putEditorialCourseVersionsIdThumbnail,
} from '@/api/generated';
import { ApiError } from '@/api/baseApi';
import { t } from '@/i18n';
import { errorText } from '@/i18n/errorText';
import { notify } from '@/lib/notify';
import { type FileProblem, fileProblem } from './chapterFile';
import { UploadCancelled, UploadFailed, uploadToStorage } from './uploadToStorage';

/** The image types a thumbnail may be, by the type the host is asked for. */
const thumbnailTypes: Record<string, EditorialThumbnailType> = {
  'image/png': 'Png',
  'image/jpeg': 'Jpeg',
  'image/webp': 'Webp',
};

/** The largest thumbnail, in bytes (2 MiB). */
export const thumbnailMaxBytes = 2_097_152;

/** The thumbnail input's accept attribute. */
export const thumbnailAccept = Object.keys(thumbnailTypes).join(',');

/**
 * Why a thumbnail's upload failed: the URL expired (403), storage was not reached, storage refused, the host refused
 * the request or the stored file, or the file itself was refused.
 */
export type ThumbnailUploadFailure = 'expired' | 'network' | 'status' | 'refused' | FileProblem;

export type ThumbnailUploadState =
  | { status: 'idle' }
  | { status: 'requesting' }
  | { status: 'uploading'; loaded: number; total: number }
  | { status: 'attaching' }
  | { status: 'done' }
  | { status: 'cancelled' }
  | { status: 'failed'; reason: ThumbnailUploadFailure };

function failureOf(error: unknown): ThumbnailUploadFailure {
  if (error instanceof UploadFailed) {
    if (error.status === 403) {
      return 'expired';
    }
    return error.status === 0 ? 'network' : 'status';
  }
  return error instanceof ApiError ? 'refused' : 'network';
}

/**
 * A course version's thumbnail on its way to storage (#503), the chapters' way (useChapterUpload): a PNG, JPEG or WebP
 * of at most 2 MiB, checked before anything is sent; an upload URL from the host, the file checked against what it
 * issued, one PUT to storage with progress, then the thumbnail set. start answers the blob's name once the thumbnail is
 * set, or undefined when the file was refused, the upload failed or was cancelled. Leaving aborts the upload.
 */
export function useThumbnailUpload() {
  const state = ref<ThumbnailUploadState>({ status: 'idle' });
  let current: AbortController | undefined;

  const cancel = () => {
    current?.abort();
  };
  onBeforeUnmount(cancel);

  const start = async (versionId: string, file: File): Promise<string | undefined> => {
    cancel();
    current = undefined;
    const type = thumbnailTypes[file.type];
    const refused =
      type === undefined ? 'wrongType' : fileProblem(file, { contentType: file.type, maxBytes: thumbnailMaxBytes });
    if (refused !== undefined || type === undefined) {
      state.value = { status: 'failed', reason: refused ?? 'wrongType' };
      return undefined;
    }
    const controller = new AbortController();
    current = controller;
    const { signal } = controller;
    // A start superseded by a later one leaves the state to that one.
    const become = (next: ThumbnailUploadState) => {
      if (current === controller) {
        state.value = next;
      }
    };
    try {
      become({ status: 'requesting' });
      const issued = await postEditorialCourseVersionsIdThumbnailUploads(versionId, { type }, { signal });
      if (signal.aborted) {
        throw new UploadCancelled();
      }
      const issuedRefusal = fileProblem(file, { contentType: issued.contentType, maxBytes: Number(issued.maxBytes) });
      if (issuedRefusal !== undefined) {
        become({ status: 'failed', reason: issuedRefusal });
        return undefined;
      }
      become({ status: 'uploading', loaded: 0, total: file.size });
      await uploadToStorage({
        url: issued.uploadUrl,
        file,
        contentType: issued.contentType,
        signal,
        onProgress: ({ loaded, total }) => {
          become({ status: 'uploading', loaded, total });
        },
      });
      become({ status: 'attaching' });
      await putEditorialCourseVersionsIdThumbnail(versionId, { file: issued.blobName }, { signal });
      become({ status: 'done' });
      return issued.blobName;
    } catch (error) {
      if (signal.aborted || error instanceof UploadCancelled) {
        become({ status: 'cancelled' });
        return undefined;
      }
      const reason = failureOf(error);
      become({ status: 'failed', reason });
      notify.failure(reason === 'refused' ? errorText(error, 'editorial.upload.failed') : t('editorial.upload.failed'));
      return undefined;
    } finally {
      if (current === controller) {
        current = undefined;
      }
    }
  };

  return { state: readonly(state), start, cancel };
}
