import { z } from 'zod';

// Contract only: no collector, storage, logging, automatic instrumentation or
// identity. Enabling delivery requires a separate product decision.
export const productAnalyticsEnabled = false;

export const productEventSchema = z.strictObject({
  schemaVersion: z.literal(1),
  event: z.enum([
    'discovery.search_completed',
    'business.profile_opened',
    'booking.completed',
    'queue.joined',
    'chat.message_sent',
  ]),
  platform: z.enum(['web', 'android', 'ios']),
  surface: z.enum(['public', 'customer', 'owner', 'employee', 'admin']),
  outcome: z.enum(['success', 'failure']),
});

export type ProductEvent = z.infer<typeof productEventSchema>;

// Reject the entire payload rather than quietly retaining unexpected fields.
export function parseProductEvent(input: unknown): ProductEvent | null {
  const parsed = productEventSchema.safeParse(input);
  return parsed.success ? parsed.data : null;
}
