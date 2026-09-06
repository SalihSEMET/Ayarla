import { authenticatedRequest } from '../authenticated-api';
import {
  AppointmentLifecycleAction,
  type TenantAppointment,
} from '../contracts';
import { customerApi } from '../customer-api';
import { employeeApi } from '../employee-api';
import { ownerApi } from '../owner-api';

jest.mock('../authenticated-api', () => ({
  authenticatedRequest: jest.fn(),
}));

const authenticatedRequestMock = jest.mocked(authenticatedRequest);

describe('appointment lifecycle APIs', () => {
  beforeEach(() => {
    authenticatedRequestMock.mockReset();
    authenticatedRequestMock.mockResolvedValue({} as TenantAppointment);
  });

  it('sends an owner transition without an empty reason', async () => {
    await ownerApi.transitionAppointment(
      'appointment-a',
      AppointmentLifecycleAction.Approve,
    );

    expect(authenticatedRequestMock).toHaveBeenCalledWith(
      '/api/appointment-lifecycle/appointment-a/transition',
      {
        body: { action: AppointmentLifecycleAction.Approve },
        method: 'PUT',
      },
    );
  });

  it('sends an employee transition with its reason', async () => {
    await employeeApi.transitionAppointment(
      'appointment-b',
      AppointmentLifecycleAction.MarkNoShow,
      'Müşteri işletmeye gelmedi.',
    );

    expect(authenticatedRequestMock).toHaveBeenCalledWith(
      '/api/appointment-lifecycle/appointment-b/transition',
      {
        body: {
          action: AppointmentLifecycleAction.MarkNoShow,
          reason: 'Müşteri işletmeye gelmedi.',
        },
        method: 'PUT',
      },
    );
  });

  it('includes the required reason in customer cancellation', async () => {
    await customerApi.cancelAppointment('appointment-c', 'Programım değişti.');

    expect(authenticatedRequestMock).toHaveBeenCalledWith(
      '/api/appointment/appointment-c/cancel',
      {
        body: { reason: 'Programım değişti.' },
        method: 'PUT',
      },
    );
  });
});
