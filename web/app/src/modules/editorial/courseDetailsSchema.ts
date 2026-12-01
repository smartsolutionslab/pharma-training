import { z } from 'zod';

/** The longest description the host takes, in characters: Unicode code points, as the host counts. */
export const descriptionMaxLength = 500;

/** The course details form's description (#503): trimmed, 1 to 500 characters. Messages are keys. */
export const courseDetailsSchema = z.object({
  description: z
    .string()
    .trim()
    .min(1, 'editorial.details.descriptionRequired')
    .refine(
      (description) => Array.from(description).length <= descriptionMaxLength,
      'editorial.details.descriptionTooLong',
    ),
});

export type CourseDetails = z.infer<typeof courseDetailsSchema>;
