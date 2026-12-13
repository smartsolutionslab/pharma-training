<script setup lang="ts">
import { computed, ref } from 'vue';
import { useRoute } from 'vue-router';
import CourseVersionView from './CourseVersionView.vue';

// A course version (/editorial/versions/:id). The app's RouterView keeps a page while only its parameters change, so
// the version is keyed by its id here: another version gets a view of its own, and nothing of the one before (an order
// on its way, an open dialog, a step being taken) carries over to it (#689).
const route = useRoute();
const id = computed(() => String(route.params.id ?? ''));
/** What carries over on purpose: the drafted version whose heading takes the focus once it shows. */
const focusHeadingOf = ref<string>();
</script>

<template>
  <CourseVersionView :key="id" v-model:focus-heading-of="focusHeadingOf" />
</template>
