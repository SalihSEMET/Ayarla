import { authenticatedRequest } from '../authenticated-api';
import { operationsApi } from '../operations-api';

jest.mock('../authenticated-api', () => ({ authenticatedRequest: jest.fn().mockResolvedValue({}) }));
const request = jest.mocked(authenticatedRequest);
describe('operations contracts (deferred specifications)', () => {
  beforeEach(() => request.mockClear());
  it('serializes weekly wall-clock values as TimeOnly, without a device timezone', async () => {
    await operationsApi.saveTemplate({ employeeId: 'employee', name: 'Week', days: [{ dayOfWeek: 1, startsAt: '09:00', endsAt: '18:00' }] });
    expect(request).toHaveBeenCalledWith('/api/business-operations/templates', {
      method: 'POST', body: { employeeId: 'employee', name: 'Week', days: [{ dayOfWeek: 1, startsAt: '09:00:00', endsAt: '18:00:00' }] },
    });
  });
  it('keeps customer and staff ownership endpoints separate and carries cancellation', async () => {
    const signal = new AbortController().signal;
    await operationsApi.moveSlots('appointment', true, '2030-01-02', signal);
    expect(request).toHaveBeenCalledWith('/api/appointment/appointment/reschedule-slots', { query: { date: '2030-01-02' }, signal });
    await operationsApi.moveSlots('appointment', false, '2030-01-02', signal);
    expect(request).toHaveBeenCalledWith('/api/appointment-operations/appointment/reschedule-slots', { query: { date: '2030-01-02' }, signal });
  });
  it('preserves a caller-supplied idempotency key and optimistic version', async () => {
    const body = { requestId: 'intent', expectedVersion: 'version', startAt: '2030-01-02T09:00:00Z', reason: 'Plans changed' };
    await operationsApi.reschedule('appointment', true, body);
    expect(request).toHaveBeenCalledWith('/api/appointment/appointment/reschedule', { method: 'PUT', body });
  });
});
