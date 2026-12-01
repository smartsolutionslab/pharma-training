import { z } from 'zod';

/** The longest description the host takes, in characters: UTF-16 code units, as the host counts (string.Length). */
export const descriptionMaxLength = 500;

/** The course details form's description (#503): trimmed, 1 to 500 characters. Messages are keys. */
export const courseDetailsSchema = z.object({
  description: z
    .string()
    .trim()
    .min(1, 'editorial.details.descriptionRequired')
    // Counted in UTF-16 code units, as the host counts: zod's max counts an emoji outside the BMP as one, not two.
    .refine((description) => description.length <= descriptionMaxLength, 'editorial.details.descriptionTooLong'),
});

export type CourseDetails = z.infer<typeof courseDetailsSchema>;
