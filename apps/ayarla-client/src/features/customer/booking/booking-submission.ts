import { ApiError } from '@/services/api/api-client';
import type { CreateAppointmentRequest } from '@/services/api/contracts';

export type BookingDraft = Omit<CreateAppointmentRequest, 'bookingRequestId'>;

export type BookingSubmissionState = Readonly<{
  activeRequest: CreateAppointmentRequest | null;
  inFlight: boolean;
}>;

type BookingDraftInput = Omit<BookingDraft, 'customerNote'> & {
  customerNote?: string;
};

type PreparedBookingSubmission = Readonly<{
  request: CreateAppointmentRequest | null;
  state: BookingSubmissionState;
}>;

export function createBookingDraft(input: BookingDraftInput): BookingDraft {
  const customerNote = input.customerNote?.trim();

  return {
    businessId: input.businessId,
    employeeId: input.employeeId,
    employeeServiceId: input.employeeServiceId,
    startAt: input.startAt,
    ...(customerNote ? { customerNote } : {}),
  };
}

export function createBookingSubmissionState(): BookingSubmissionState {
  return { activeRequest: null, inFlight: false };
}

function requestMatchesDraft(
  request: CreateAppointmentRequest,
  draft: BookingDraft,
) {
  return (
    request.businessId === draft.businessId &&
    request.employeeId === draft.employeeId &&
    request.employeeServiceId === draft.employeeServiceId &&
    request.startAt === draft.startAt &&
    request.customerNote === draft.customerNote
  );
}

export function prepareBookingSubmission(
  state: BookingSubmissionState,
  draft: BookingDraft,
  createBookingRequestId: () => string,
): PreparedBookingSubmission {
  if (state.inFlight) {
    return { request: null, state };
  }

  const request =
    state.activeRequest && requestMatchesDraft(state.activeRequest, draft)
      ? state.activeRequest
      : { ...draft, bookingRequestId: createBookingRequestId() };

  return {
    request,
    state: { activeRequest: request, inFlight: true },
  };
}

export function synchronizeBookingSubmissionDraft(
  state: BookingSubmissionState,
  draft: BookingDraft | null,
): BookingSubmissionState {
  if (
    !state.activeRequest ||
    (draft !== null && requestMatchesDraft(state.activeRequest, draft))
  ) {
    return state;
  }

  return { activeRequest: null, inFlight: state.inFlight };
}

export function finishBookingSubmissionFailure(
  state: BookingSubmissionState,
): BookingSubmissionState {
  return { ...state, inFlight: false };
}

export function finishBookingSubmissionSuccess(): BookingSubmissionState {
  return createBookingSubmissionState();
}

export function shouldRetryBookingSubmission(
  failureCount: number,
  error: unknown,
) {
  if (!(error instanceof ApiError) || failureCount >= 2) {
    return false;
  }

  return (
    error.status === 0 ||
    error.status === 408 ||
    (error.status >= 500 && error.status <= 599)
  );
}
