<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { brandMark } from '@/shell/brandMark';
import { forgetThumbnailUrl, stableThumbnailUrl } from './thumbnailUrls';

defineOptions({ name: 'CourseThumbnail' });

// A course's picture on its card: decorative, since the course's title is the heading right below it (alt=""), loaded
// lazily in a 16:9 box of its own size. Without a picture, or once it fails to load (a URL that expired), a placeholder
// in the brand's gradient with the logo's mark, hidden from screen readers. A newly signed URL for the same blob is not
// taken for 10 minutes (thumbnailUrls.ts), so a refetch does not download the image again.
const props = defineProps<{
  url: string | null;
  /** When the answer carrying the URL was received (the query's dataUpdatedAt). */
  receivedAt: number;
}>();

const failed = ref(false);
watch(
  () => props.url,
  () => {
    failed.value = false;
  },
);

const source = computed(() => stableThumbnailUrl(props.url, props.receivedAt, Date.now()));

function fail() {
  if (source.value !== null) {
    forgetThumbnailUrl(source.value);
  }
  failed.value = true;
}
</script>

<template>
  <img
    v-if="source !== null && !failed"
    :src="source"
    :alt="''"
    role="presentation"
    loading="lazy"
    decoding="async"
    referrerpolicy="no-referrer"
    width="640"
    height="360"
    class="aspect-video w-full object-cover"
    @error="fail"
  />
  <div
    v-else
    data-slot="course-thumbnail-placeholder"
    aria-hidden="true"
    class="flex aspect-video w-full items-center justify-center bg-linear-to-br from-(--brand-blue) to-(--brand-turquoise)"
  >
    <svg :viewBox="brandMark.viewBox" class="h-auto w-1/5" xmlns="http://www.w3.org/2000/svg">
      <path :d="brandMark.cross" fill="white" />
      <path
        :d="brandMark.tick"
        fill="none"
        stroke="var(--brand-blue)"
        stroke-width="2.6"
        stroke-linecap="round"
        stroke-linejoin="round"
      />
    </svg>
  </div>
</template>
