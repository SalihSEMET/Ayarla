import type { QueryClient } from '@tanstack/react-query';

import { ApiError } from '@/services/api/api-client';

import {
  appointmentForegroundFreshness,
  refreshAppointmentQueryAfterConflict,
} from '../appointment-query-freshness';

describe('appointment query freshness', () => {
  it('polls appointment state every 30 seconds only while the app is foregrounded', () => {
    expect(appointmentForegroundFreshness).toEqual({
      refetchInterval: 30_000,
      refetchIntervalInBackground: false,
    });
  });

  it('invalidates and immediately refetches the active appointment query after a conflict', async () => {
    const invalidateQueries = jest.fn().mockResolvedValue(undefined);
    const queryClient = { invalidateQueries } as unknown as QueryClient;
    const queryKey = ['session', 'customer', 'appointments'] as const;

    await expect(
      refreshAppointmentQueryAfterConflict({
        error: new ApiError(409, 'Appointment state changed.'),
        queryClient,
        queryKey,
      }),
    ).resolves.toBe(true);

    expect(invalidateQueries).toHaveBeenCalledWith({
      exact: true,
      queryKey,
      refetchType: 'active',
    });
  });

  it.each([
    new ApiError(400, 'Invalid request.'),
    new ApiError(500, 'Server error.'),
    { status: 409 },
    new Error('Network error.'),
  ])('does not refresh for a non-conflict API error (%p)', async (error) => {
    const invalidateQueries = jest.fn().mockResolvedValue(undefined);
    const queryClient = { invalidateQueries } as unknown as QueryClient;

    await expect(
      refreshAppointmentQueryAfterConflict({
        error,
        queryClient,
        queryKey: ['appointments'],
      }),
    ).resolves.toBe(false);

    expect(invalidateQueries).not.toHaveBeenCalled();
  });
});
