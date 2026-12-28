import { t } from '@/i18n';

/** A person's name as the app shows it: the host has none for an erased person, whom the app names in its own words. */
export const personName = (name: string | null): string => name ?? t('glossary.erasedPerson');
