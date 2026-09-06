import { authenticatedRequest } from '../authenticated-api';
import type { CreateAppointmentRequest } from '../contracts';
import { customerApi } from '../customer-api';

jest.mock('../authenticated-api', () => ({
  authenticatedRequest: jest.fn(),
}));

const authenticatedRequestMock = jest.mocked(authenticatedRequest);

describe('customer booking API', () => {
  beforeEach(() => {
    authenticatedRequestMock.mockReset();
    authenticatedRequestMock.mockResolvedValue({
      appointmentId: 'appointment-a',
      message: 'created',
    });
  });

  it('sends the booking request id in the appointment payload', async () => {
    const request: CreateAppointmentRequest = {
      bookingRequestId: 'request-a',
      businessId: 'business-a',
      customerNote: 'Pencere kenarı olsun.',
      employeeId: 'employee-a',
      employeeServiceId: 'service-a',
      startAt: '2026-09-07T09:00:00Z',
    };

    await customerApi.bookAppointment(request);

    expect(authenticatedRequestMock).toHaveBeenCalledWith(
      '/api/appointment/book',
      {
        body: request,
        method: 'POST',
      },
    );
  });
});
