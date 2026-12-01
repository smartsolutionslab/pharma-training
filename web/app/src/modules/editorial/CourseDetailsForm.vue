<script setup lang="ts">
import { useForm } from 'vee-validate';
import { computed, ref, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { useGetEditorialCourseVersionsId } from '@/api/generated';
import { Button } from '@/components/ui/button';
import { toTypedSchema } from '@/forms/toTypedSchema';
import { type MessageKey, t as translate } from '@/i18n';
import { errorText } from '@/i18n/errorText';
import { notify } from '@/lib/notify';
import type { FileProblem } from './chapterFile';
import { courseDetailsSchema, descriptionMaxLength } from './courseDetailsSchema';
import UploadProgress from './UploadProgress.vue';
import { useCourseDetails } from './useCourseDetails';
import { thumbnailAccept, thumbnailMaxBytes, useThumbnailUpload } from './useThumbnailUpload';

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

// The field shows what the host holds, again whenever that changes: once read, and once saved.
watch(
  () => version.value?.description,
  (held) => {
    if (held !== undefined) {
      resetForm({ values: { description: held ?? '' } });
    }
  },
);

/** The description's length as the host counts it, in code points. */
const count = computed(() => Array.from(description.value ?? '').length);

// The refusals show once a save was refused, and follow the field from then on: nothing is refused while writing.
const refused = ref(false);
const errors = computed(() => (refused.value ? checked.value : {}));

const save = handleSubmit(
  async ({ description: text }) => {
    const result = await describe(text);
    if (result.ok) {
      refused.value = false;
      notify.success(translate('editorial.details.saved'));
    } else {
      notify.failure(errorText(result.error, 'editorial.details.saveFailed'));
    }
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
  return reason === 'wrongType' || reason === 'tooLarge' || reason === 'empty' ? fileProblemKeys[reason] : undefined;
});
const uploading = computed(() => {
  const state = upload.state.value;
  return state.status === 'requesting' || state.status === 'uploading' || state.status === 'attaching'
    ? state
    : undefined;
});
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
  const blobName = await upload.start(versionId, file);
  if (blobName !== undefined) {
    notify.success(translate('editorial.details.thumbnailSaved'));
    await refresh();
  }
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
          :aria-invalid="errors.description ? true : undefined"
          :aria-describedby="errors.description ? `${ids.count} ${ids.error}` : ids.count"
          class="border-input dark:bg-input/30 focus-visible:border-ring focus-visible:ring-ring/50 aria-invalid:border-destructive text-body w-full rounded-md border bg-transparent px-3 py-2 outline-none focus-visible:ring-3"
        ></textarea>
        <p :id="ids.count" class="text-caption text-muted-foreground tabular-nums">
          {{ t('editorial.details.descriptionCount', { count, max: descriptionMaxLength }) }}
        </p>
        <p v-if="errors.description" :id="ids.error" role="alert" class="text-caption text-destructive">
          {{ t(errors.description, { max: descriptionMaxLength }) }}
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
          class="aspect-video w-full max-w-xs rounded-md border object-cover"
        />
        <p v-else class="text-caption text-muted-foreground">{{ t('editorial.details.noThumbnail') }}</p>
        <div v-if="version.thumbnailUrl !== null">
          <Button
            type="button"
            variant="outline"
            size="sm"
            :disabled="isRemoving || uploading !== undefined"
            @click="remove"
          >
            {{ t('editorial.details.removeThumbnail') }}
          </Button>
        </div>
        <label :for="ids.thumbnail" class="text-body font-medium">{{ t('editorial.details.thumbnail') }}</label>
        <input
          :id="ids.thumbnail"
          type="file"
          :accept="thumbnailAccept"
          :disabled="uploading !== undefined"
          :aria-invalid="fileError ? true : undefined"
          :aria-describedby="fileError ? `${ids.hint} ${ids.thumbnailError}` : ids.hint"
          class="text-body file:bg-secondary file:text-secondary-foreground file:mr-3 file:rounded-md file:border-0 file:px-3 file:py-1"
          @change="choose"
        />
        <p :id="ids.hint" class="text-caption text-muted-foreground">{{ t('editorial.details.thumbnailHint') }}</p>
        <p v-if="fileError" :id="ids.thumbnailError" role="alert" class="text-caption text-destructive">
          {{ t(fileError, { max: thumbnailMaxBytes / 1_048_576 }) }}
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
        class="aspect-video w-full max-w-xs rounded-md border object-cover"
      />
      <p v-else class="text-caption text-muted-foreground">{{ t('editorial.details.noThumbnail') }}</p>
    </template>
  </section>
</template>
