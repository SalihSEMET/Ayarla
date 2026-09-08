import type { QueryClient, QueryKey } from '@tanstack/react-query';

import { ApiError } from '@/services/api/api-client';

export const appointmentForegroundFreshness = {
  refetchInterval: 30_000,
  refetchIntervalInBackground: false,
} as const;

type RefreshAppointmentQueryAfterConflictOptions = {
  error: unknown;
  queryClient: QueryClient;
  queryKey: QueryKey;
};

export async function refreshAppointmentQueryAfterConflict({
  error,
  queryClient,
  queryKey,
}: RefreshAppointmentQueryAfterConflictOptions) {
  if (!(error instanceof ApiError) || error.status !== 409) {
    return false;
  }

  await queryClient.invalidateQueries({
    exact: true,
    queryKey,
    refetchType: 'active',
  });
  return true;
}
