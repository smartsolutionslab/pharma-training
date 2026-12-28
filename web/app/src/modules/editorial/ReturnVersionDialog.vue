<script setup lang="ts">
import { useForm } from 'vee-validate';
import { nextTick, useId, useTemplateRef, watch } from 'vue';
import { useI18n } from 'vue-i18n';
import { Button } from '@/components/ui/button';
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { FormField } from '@/components/ui/form-field';
import { Textarea } from '@/components/ui/textarea';
import { toTypedSchema } from '@/forms/toTypedSchema';
import { returnReasonMaxLength, returnReasonSchema } from './returnReasonSchema';

interface ReturnVersionDialogProps {
  open: boolean;
  /** Whether the return is on its way to the host: the confirmation stays disabled until it has answered. */
  pending: boolean;
  /**
   * Returns the version with the reason, trimmed. Answers reasonRefused when the host refused the reason itself: the
   * dialog stays open with the field's message; tryAgain when the page keeps it open for the editor to send the reason
   * again; done when whatever follows is the page's.
   */
  onReturn: (reason: string) => Promise<'done' | 'reasonRefused' | 'tryAgain'>;
}

// Asks for the reason a version in review goes back to draft (ADR 0013), with the hint not to name people.
const { open, pending, onReturn } = defineProps<ReturnVersionDialogProps>();
const emit = defineEmits<{ cancel: []; closed: [event: Event] }>();
const { t } = useI18n();

const reasonId = useId();
const textarea = useTemplateRef<InstanceType<typeof Textarea>>('textarea');

const { defineField, errors, handleSubmit, resetForm, setFieldError } = useForm({
  validationSchema: toTypedSchema(returnReasonSchema),
  initialValues: { reason: '' },
});
const [reason, reasonAttributes] = defineField('reason');

// Each time the dialog opens, it asks afresh.
watch(
  () => open,
  (opened) => {
    if (opened) {
      resetForm();
    }
  },
);

const submit = handleSubmit(async (values) => {
  const outcome = await onReturn(values.reason);
  if (outcome === 'done') {
    return;
  }
  if (outcome === 'reasonRefused') {
    setFieldError('reason', 'editorial.workflow.returnForm.reasonRefused');
  }
  await nextTick();
  (textarea.value?.$el as HTMLElement | undefined)?.focus();
});
</script>

<template>
  <Dialog :open="open" @update:open="(opened) => !opened && !pending && emit('cancel')">
    <DialogContent :close-disabled="pending" @close-auto-focus="(event: Event) => emit('closed', event)">
      <DialogHeader>
        <DialogTitle>{{ t('editorial.workflow.returnForm.title') }}</DialogTitle>
        <DialogDescription>{{ t('editorial.workflow.returnForm.description') }}</DialogDescription>
      </DialogHeader>
      <form class="flex flex-col gap-4" novalidate @submit.prevent="submit">
        <FormField
          v-slot="{ control }"
          :id="reasonId"
          :label="t('editorial.workflow.returnForm.reason')"
          :description="t('editorial.workflow.returnForm.hint')"
          :error="errors.reason && t(errors.reason, { max: returnReasonMaxLength })"
        >
          <Textarea
            ref="textarea"
            v-model="reason"
            v-bind="{ ...control, ...reasonAttributes }"
            rows="4"
            aria-required="true"
            class="field-sizing-fixed min-h-0 text-sm shadow-none"
          />
        </FormField>
        <DialogFooter>
          <DialogClose as-child>
            <Button type="button" variant="outline" :disabled="pending">{{ t('editorial.cancel') }}</Button>
          </DialogClose>
          <Button type="submit" :disabled="pending">{{ t('editorial.workflow.returnForm.confirm') }}</Button>
        </DialogFooter>
      </form>
    </DialogContent>
  </Dialog>
</template>
