import { ApiError } from '@/services/api/api-client';

import {
  createBookingDraft,
  createBookingSubmissionState,
  finishBookingSubmissionFailure,
  finishBookingSubmissionSuccess,
  prepareBookingSubmission,
  shouldRetryBookingSubmission,
  synchronizeBookingSubmissionDraft,
  type BookingDraft,
} from '../booking-submission';

const initialDraft = createBookingDraft({
  businessId: 'business-a',
  customerNote: '  Pencere kenarı olsun.  ',
  employeeId: 'employee-a',
  employeeServiceId: 'service-a',
  startAt: '2026-09-07T09:00:00Z',
});

describe('booking submission', () => {
  it('normalizes the note that belongs to the idempotent payload', () => {
    expect(initialDraft.customerNote).toBe('Pencere kenarı olsun.');
    expect(
      createBookingDraft({ ...initialDraft, customerNote: '   ' }),
    ).not.toHaveProperty('customerNote');
  });

  it('reuses the exact request after a failed submission', () => {
    const createId = jest.fn(() => 'request-a');
    const first = prepareBookingSubmission(
      createBookingSubmissionState(),
      initialDraft,
      createId,
    );
    const failedState = finishBookingSubmissionFailure(first.state);
    const retry = prepareBookingSubmission(failedState, initialDraft, createId);

    expect(retry.request).toBe(first.request);
    expect(retry.request).toEqual({
      ...initialDraft,
      bookingRequestId: 'request-a',
    });
    expect(createId).toHaveBeenCalledTimes(1);
  });

  it.each<readonly [keyof BookingDraft, string]>([
    ['businessId', 'business-b'],
    ['employeeId', 'employee-b'],
    ['employeeServiceId', 'service-b'],
    ['startAt', '2026-09-07T10:00:00Z'],
    ['customerNote', 'Farklı bir not.'],
  ])('creates a new key when %s changes', (field, value) => {
    const createId = jest
      .fn<ReturnType<() => string>, Parameters<() => string>>()
      .mockReturnValueOnce('request-a')
      .mockReturnValueOnce('request-b');
    const first = prepareBookingSubmission(
      createBookingSubmissionState(),
      initialDraft,
      createId,
    );
    const failedState = finishBookingSubmissionFailure(first.state);
    const changedDraft = { ...initialDraft, [field]: value };
    const changed = prepareBookingSubmission(failedState, changedDraft, createId);

    expect(changed.request?.bookingRequestId).toBe('request-b');
    expect(changed.request).toMatchObject(changedDraft);
  });

  it('invalidates an edited in-flight draft without changing its request variable', () => {
    const first = prepareBookingSubmission(
      createBookingSubmissionState(),
      initialDraft,
      () => 'request-a',
    );
    const editedState = synchronizeBookingSubmissionDraft(first.state, {
      ...initialDraft,
      customerNote: 'Yeni not.',
    });

    expect(first.request?.bookingRequestId).toBe('request-a');
    expect(editedState).toEqual({ activeRequest: null, inFlight: true });
  });

  it('blocks a second submission while the first one is in flight', () => {
    const createId = jest.fn(() => 'request-a');
    const first = prepareBookingSubmission(
      createBookingSubmissionState(),
      initialDraft,
      createId,
    );
    const second = prepareBookingSubmission(first.state, initialDraft, createId);

    expect(first.request).not.toBeNull();
    expect(second.request).toBeNull();
    expect(second.state).toBe(first.state);
    expect(createId).toHaveBeenCalledTimes(1);
  });

  it('clears the successful logical submission', () => {
    expect(finishBookingSubmissionSuccess()).toEqual(
      createBookingSubmissionState(),
    );
  });

  it.each([0, 408, 500, 503, 599])(
    'retries transient status %s with a bounded attempt count',
    (status) => {
      const error = new ApiError(status, 'transient');
      expect(shouldRetryBookingSubmission(0, error)).toBe(true);
      expect(shouldRetryBookingSubmission(1, error)).toBe(true);
      expect(shouldRetryBookingSubmission(2, error)).toBe(false);
    },
  );

  it.each([400, 409, 429, 422, 600])(
    'does not retry deterministic status %s',
    (status) => {
      expect(
        shouldRetryBookingSubmission(0, new ApiError(status, 'failed')),
      ).toBe(false);
    },
  );
});
