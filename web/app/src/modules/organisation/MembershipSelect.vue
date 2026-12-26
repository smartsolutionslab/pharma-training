<script setup lang="ts">
import { useI18n } from 'vue-i18n';
import { FormField } from '@/components/ui/form-field';
import { NativeSelect } from '@/components/ui/native-select';

interface MembershipSelectProps {
  /** The select's id, which its label and its message are tied to. */
  id: string;
  label: string;
  /** The values offered, each with its label. */
  options: readonly { value: string; label: string }[];
  /** The first option, without a value, while nothing is chosen; none where something always is. */
  placeholder?: string;
  /** The field's message, a catalog key; none while the field is valid. */
  error?: string;
}

// A select of a job function or a role, with its label and its message beside it; further attributes (vee-validate's
// field attributes) go to the select.
defineOptions({ inheritAttrs: false });
const { id, label, options, placeholder, error } = defineProps<MembershipSelectProps>();
const value = defineModel<string>();
const { t } = useI18n();
</script>

<template>
  <FormField
    v-slot="{ control }"
    :id="id"
    :label="label"
    :error="error && t(error)"
    class="*:data-[slot=native-select-wrapper]:w-full"
  >
    <NativeSelect
      v-model="value"
      v-bind="{ ...control, ...$attrs }"
      aria-required="true"
      class="shadow-none [&_option]:bg-popover [&_option]:text-popover-foreground"
    >
      <option v-if="placeholder !== undefined" value="" disabled>{{ placeholder }}</option>
      <option v-for="option in options" :key="option.value" :value="option.value">{{ option.label }}</option>
    </NativeSelect>
  </FormField>
</template>
