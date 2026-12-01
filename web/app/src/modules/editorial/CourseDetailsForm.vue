<script setup lang="ts">
import { useForm } from 'vee-validate';
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { useGetEditorialCourseVersionsId } from '@/api/generated';
import { Button } from '@/components/ui/button';
import { toTypedSchema } from '@/forms/toTypedSchema';
import { type MessageKey, t as translate } from '@/i18n';
import { ApiError } from '@/api/baseApi';
import { errorText } from '@/i18n/errorText';
import { notify } from '@/lib/notify';
import type { FileProblem } from './chapterFile';
import { courseDetailsSchema, descriptionMaxLength } from './courseDetailsSchema';
import UploadProgress from './UploadProgress.vue';
import { useCourseDetails } from './useCourseDetails';
import { thumbnailAccept, thumbnailMaxBytes, thumbnailProblem, useThumbnailUpload } from './useThumbnailUpload';

interface CourseDetailsFormProps {
  /** The version whose description and thumbnail these are. */
  versionId: string;
}

// A course version's description and thumbnail (#503), in a section of their own. A draft's description is checked
// here as the host checks it (courseDetailsSchema) and saved on its own; a thumbnail goes straight to storage as soon as
// it is chosen (useThumbnailUpload) and shows as the preview once the version is read again. A version that is no draft
// shows both read-only.
const { versionId } = defineProps<CourseDetailsFormProps>();
// The page has read the version already: mounting the section reads it no second time.
const { data: version } = useGetEditorialCourseVersionsId(() => versionId, { query: { refetchOnMount: false } });
const { describe, removeThumbnail, refresh, isSaving, isRemoving } = useCourseDetails(() => versionId);
const upload = useThumbnailUpload();
const { t } = useI18n();

const ids = {
  title: 'course-details-title',
  description: 'course-details-description',
  count: 'course-details-description-count',
  error: 'course-details-description-error',
  thumbnail: 'course-details-thumbnail',
  hint: 'course-details-thumbnail-hint',
  thumbnailError: 'course-details-thumbnail-error',
};

const editable = computed(() => version.value?.status === 'Draft');

const {
  defineField,
  errors: checked,
  handleSubmit,
  resetForm,
} = useForm({
  validationSchema: toTypedSchema(courseDetailsSchema),
  initialValues: { description: version.value?.description ?? '' },
});
const [description, descriptionAttributes] = defineField('description');

/**
 * What the field was last set to from the host, and what a save pending sent from it, as it was typed. A version the
 * page had read before the form mounted set the field's initial value already.
 */
let synced: string | undefined = version.value === undefined ? undefined : (version.value.description ?? '');
let sent: string | undefined;
/** Whether the field holds no edit of the editor's: as last set from the host, or as a pending save sent it. */
const untouched = () => description.value === synced || description.value === sent;
function show(text: string) {
  synced = text;
  resetForm({ values: { description: text } });
}

// The field shows what the host holds, again whenever that changes: once read, and once saved. What the editor typed
// meanwhile is kept.
watch(
  () => version.value?.description,
  (held) => {
    if (held !== undefined && (synced === undefined || untouched())) {
      show(held ?? '');
    }
  },
);

/** The length of what saving sends, the trimmed text, as the host counts it: in UTF-16 code units. */
const count = computed(() => (description.value ?? '').trim().length);

// The refusals show once a save was refused, and follow the field from then on: nothing is refused while writing.
const refused = ref(false);
/** The host's refusal of the description itself, in the catalog's words, until the text changes. */
const hostRefusal = ref<string>();
watch(description, () => {
  hostRefusal.value = undefined;
});
/** The refusal shown at the field: the form's own check first, else the host's. */
const descriptionError = computed(() => {
  const own = refused.value ? checked.value.description : undefined;
  if (own !== undefined) {
    return translate(own as MessageKey, { max: descriptionMaxLength });
  }
  return hostRefusal.value;
});

const save = handleSubmit(
  async ({ description: text }) => {
    sent = description.value;
    const result = await describe(text);
    const kept = untouched();
    sent = undefined;
    if (result.ok) {
      refused.value = false;
      // The field shows what was saved, trimmed, though the host held that text already, unless it was edited meanwhile.
      if (kept) {
        show(text);
      }
      notify.success(translate('editorial.details.saved'));
      return;
    }
    const said = errorText(result.error, 'editorial.details.saveFailed');
    if (result.error instanceof ApiError && result.error.code === 'editorial.invalid-description') {
      hostRefusal.value = said;
    }
    notify.failure(said);
  },
  () => {
    refused.value = true;
    document.getElementById(ids.description)?.focus();
  },
);

/** The messages refusing a chosen file before anything is sent. */
const fileProblemKeys: Record<FileProblem, MessageKey> = {
  wrongType: 'editorial.details.thumbnailWrongType',
  tooLarge: 'editorial.details.thumbnailTooLarge',
  empty: 'editorial.details.thumbnailEmpty',
};
const fileError = computed(() => {
  const state = upload.state.value;
  if (state.status !== 'failed') {
    return undefined;
  }
  const { reason } = state;
  if (reason !== 'wrongType' && reason !== 'tooLarge' && reason !== 'empty') {
    return undefined;
  }
  // A refusal by the limit the host issued names that limit.
  const maxBytes = upload.issuedLimits.value?.maxBytes ?? thumbnailMaxBytes;
  return { key: fileProblemKeys[reason], max: maxBytes / 1_048_576 };
});
/** The image on its way to storage, while it can still be cancelled. */
const uploading = computed(() => {
  const state = upload.state.value;
  return state.status === 'requesting' || state.status === 'uploading' ? state : undefined;
});
/** Whether a thumbnail is being uploaded or set, or removed: the file input and Remove rest meanwhile. */
const busy = computed(
  () => uploading.value !== undefined || upload.state.value.status === 'attaching' || isRemoving.value,
);
/** The image going to storage, which names the progress bar. */
const sending = ref<File>();

async function choose(event: Event) {
  const input = event.target as HTMLInputElement;
  const file = input.files?.[0];
  input.value = '';
  if (file === undefined) {
    return;
  }
  sending.value = file;
  // A file refused before anything is sent changed nothing; any other may have, whatever came of it.
  const asksHost = thumbnailProblem(file) === undefined;
  const blobName = await upload.start(versionId, file);
  if (blobName !== undefined) {
    notify.success(translate('editorial.details.thumbnailSaved'));
  }
  if (asksHost) {
    await refresh();
  }
}

/** Whether the preview was read again since it last loaded: an expired URL (15 minutes) is renewed once. */
let previewRenewed = false;
function previewFailed() {
  if (previewRenewed) {
    return;
  }
  previewRenewed = true;
  void refresh();
}
function previewLoaded() {
  previewRenewed = false;
}

async function remove() {
  const result = await removeThumbnail();
  if (result.ok) {
    notify.success(translate('editorial.details.thumbnailRemoved'));
  } else {
    notify.failure(errorText(result.error, 'editorial.details.thumbnailRemoveFailed'));
  }
}
</script>

<template>
  <section v-if="version !== undefined" :aria-labelledby="ids.title" class="flex flex-col gap-4 rounded-md border p-4">
    <h2 :id="ids.title">{{ t('editorial.details.title') }}</h2>
    <template v-if="editable">
      <form novalidate class="flex flex-col gap-2" @submit="save">
        <label :for="ids.description" class="text-body font-medium">{{ t('editorial.details.description') }}</label>
        <textarea
          :id="ids.description"
          v-model="description"
          v-bind="descriptionAttributes"
          rows="4"
          aria-required="true"
          :aria-invalid="descriptionError ? true : undefined"
          :aria-describedby="descriptionError ? `${ids.count} ${ids.error}` : ids.count"
          class="border-input dark:bg-input/30 focus-visible:border-ring focus-visible:ring-ring/50 aria-invalid:border-destructive text-body w-full rounded-md border bg-transparent px-3 py-2 outline-none focus-visible:ring-3"
        ></textarea>
        <p :id="ids.count" class="text-caption text-muted-foreground tabular-nums">
          {{ t('editorial.details.descriptionCount', { count, max: descriptionMaxLength }) }}
        </p>
        <p v-if="descriptionError" :id="ids.error" role="alert" class="text-caption text-destructive">
          {{ descriptionError }}
        </p>
        <div class="flex justify-end">
          <Button type="submit" :disabled="isSaving">{{ t('editorial.details.save') }}</Button>
        </div>
      </form>
      <div class="flex flex-col gap-2">
        <img
          v-if="version.thumbnailUrl !== null"
          :src="version.thumbnailUrl"
          :alt="t('editorial.details.thumbnailAlt')"
          @error="previewFailed"
          @load="previewLoaded"
          class="aspect-video w-full max-w-xs rounded-md border object-cover"
        />
        <p v-else class="text-caption text-muted-foreground">{{ t('editorial.details.noThumbnail') }}</p>
        <div v-if="version.thumbnailUrl !== null">
          <Button type="button" variant="outline" size="sm" :disabled="busy" @click="remove">
            {{ t('editorial.details.removeThumbnail') }}
          </Button>
        </div>
        <label :for="ids.thumbnail" class="text-body font-medium">{{ t('editorial.details.thumbnail') }}</label>
        <input
          :id="ids.thumbnail"
          type="file"
          :accept="thumbnailAccept"
          :disabled="busy"
          :aria-invalid="fileError ? true : undefined"
          :aria-describedby="fileError ? `${ids.hint} ${ids.thumbnailError}` : ids.hint"
          class="text-body file:bg-secondary file:text-secondary-foreground file:mr-3 file:rounded-md file:border-0 file:px-3 file:py-1"
          @change="choose"
        />
        <p :id="ids.hint" class="text-caption text-muted-foreground">{{ t('editorial.details.thumbnailHint') }}</p>
        <p v-if="fileError" :id="ids.thumbnailError" role="alert" class="text-caption text-destructive">
          {{ t(fileError.key, { max: fileError.max }) }}
        </p>
        <UploadProgress
          v-if="uploading !== undefined && sending !== undefined"
          :name="sending.name"
          :loaded="uploading.status === 'uploading' ? uploading.loaded : 0"
          :total="uploading.status === 'uploading' ? uploading.total : sending.size"
          @cancel="upload.cancel()"
        />
      </div>
    </template>
    <template v-else>
      <p class="text-body whitespace-pre-line">
        {{ version.description ?? t('editorial.details.noDescription') }}
      </p>
      <img
        v-if="version.thumbnailUrl !== null"
        :src="version.thumbnailUrl"
        :alt="t('editorial.details.thumbnailAlt')"
        @error="previewFailed"
        @load="previewLoaded"
        class="aspect-video w-full max-w-xs rounded-md border object-cover"
      />
      <p v-else class="text-caption text-muted-foreground">{{ t('editorial.details.noThumbnail') }}</p>
    </template>
  </section>
</template>
