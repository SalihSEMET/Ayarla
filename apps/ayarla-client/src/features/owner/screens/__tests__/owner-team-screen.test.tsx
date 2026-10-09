import { notifyManager, QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, cleanup, fireEvent, render, waitFor } from '@testing-library/react-native';

import { ApiError } from '@/services/api/api-client';
import { ServiceApprovalStatus, type EmployeeService } from '@/services/api/contracts';
import { ownerApi } from '@/services/api/owner-api';
import { queryKeys } from '@/services/query/query-keys';

import { OwnerTeamScreen } from '../owner-team-screen';

const mockScope = { mode: 'owner', sessionEpoch: 1, tenantId: 'tenant-a', userId: 'user-a' } as const;

jest.mock('expo-router', () => ({ useRouter: () => ({ push: jest.fn() }) }));

jest.mock('@/services/query/use-session-query-scope', () => ({
  useSessionQueryScope: () => mockScope,
}));
jest.mock('@/components/ui/app-screen', () => ({
  AppScreen: ({ children }: { children: React.ReactNode }) => children,
}));
jest.mock('@/features/queue/components/queue-policy-editor', () => ({
  QueuePolicyEditor: () => null,
}));
jest.mock('@/hooks/use-business-date', () => ({
  useBusinessDate: () => ['2026-10-06', jest.fn(), 'Europe/Istanbul'],
}));
jest.mock('@/components/ui/app-date-time-field', () => ({ AppDateTimeField: () => null }));
jest.mock('@/services/api/owner-api', () => ({
  ownerApi: {
    getEmployees: jest.fn(), getSchedules: jest.fn(), getServices: jest.fn(),
    addService: jest.fn(), approveService: jest.fn(), rejectService: jest.fn(),
  },
}));

const api = jest.mocked(ownerApi);
const queryClients: QueryClient[] = [];
const proposedService: EmployeeService = {
  id: 'service-a', employeeId: 'employee-a', serviceName: 'Test hizmet',
  proposedDurationInMinutes: 30, proposedBufferInMinutes: 15,
  durationInMinutes: null, bufferInMinutes: null, price: null,
  approvalStatus: ServiceApprovalStatus.Pending, rejectionReason: null, isActive: true,
};

function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((onResolve) => { resolve = onResolve; });
  return { promise, resolve };
}

async function renderTeam() {
  const client = new QueryClient({
    defaultOptions: {
      queries: { retry: false, gcTime: Infinity },
      mutations: { retry: false, gcTime: Infinity },
    },
  });
  queryClients.push(client);
  const view = await render(<QueryClientProvider client={client}><OwnerTeamScreen /></QueryClientProvider>);
  await view.findByRole('button', { name: 'Hizmeti yayınla' });
  return { client, view };
}

async function prepareAddForm() {
  const result = await renderTeam();
  await fireEvent.changeText(result.view.getByLabelText('Hizmet adı'), ' Test hizmet ');
  await fireEvent.changeText(result.view.getByLabelText('Süre (dk)'), '30');
  await fireEvent.changeText(result.view.getByLabelText('Hazırlık (dk)'), '15');
  await fireEvent.changeText(result.view.getByLabelText('Fiyat (₺)'), '1000');
  return result;
}

async function prepareReview() {
  const result = await renderTeam();
  await fireEvent.press(await result.view.findByRole('button', { name: 'İncele' }));
  await fireEvent.changeText(result.view.getAllByLabelText('Fiyat (₺)')[1]!, '1000');
  return result;
}

describe('OwnerTeamScreen service mutations', () => {
  beforeAll(() => { notifyManager.setScheduler((callback) => { queueMicrotask(callback); }); });
  afterAll(() => { notifyManager.setScheduler((callback) => { setTimeout(callback, 0); }); });
  afterEach(async () => {
    await cleanup();
    queryClients.splice(0).forEach((client) => client.clear());
  });
  beforeEach(() => {
    jest.resetAllMocks();
    api.getEmployees.mockResolvedValue([{
      id: 'employee-a', userId: 'user-employee-a', firstName: 'Test', lastName: 'Employee',
      email: 'employee@example.com', title: 'Uzman', isActive: true, createdAt: '2026-10-05T08:00:00Z',
    }]);
    api.getSchedules.mockResolvedValue([]);
    api.getServices.mockResolvedValue([proposedService]);
    api.addService.mockResolvedValue({ message: 'Saved', serviceId: 'new-service' });
    api.approveService.mockResolvedValue({ message: 'Saved' });
  });

  it('adds a service with numeric 30/15/1000 and refreshes the selected employee services', async () => {
    const { client, view } = await prepareAddForm();
    const invalidate = jest.spyOn(client, 'invalidateQueries');

    await fireEvent.press(view.getByRole('button', { name: 'Hizmeti yayınla' }));

    await waitFor(() => expect(api.addService).toHaveBeenCalledWith({
      employeeId: 'employee-a', serviceName: 'Test hizmet',
      durationInMinutes: 30, bufferInMinutes: 15, price: 1000,
    }));
    await waitFor(() => expect(view.getByLabelText('Hizmet adı').props.value).toBe(''));
    expect(invalidate).toHaveBeenCalledWith({
      queryKey: queryKeys.owner.services.byEmployee(mockScope, 'employee-a'),
    });
  });

  it('approves a proposal with numeric 30/15/1000 and closes the review after success', async () => {
    const { view } = await prepareReview();

    await fireEvent.press(view.getByRole('button', { name: 'Onayla ve yayınla' }));

    await waitFor(() => expect(api.approveService).toHaveBeenCalledWith('service-a', {
      durationInMinutes: 30, bufferInMinutes: 15, price: 1000,
    }));
    await waitFor(() => expect(view.queryByRole('button', { name: 'Onayla ve yayınla' })).toBeNull());
  });

  it('shows service-add field errors and clears stale server errors when the input is edited', async () => {
    api.addService.mockRejectedValueOnce(new ApiError(400, 'One or more validation errors occurred.', {
      errors: { Price: ['Fiyat aralık dışında.'], DurationInMinutes: ['Süre aralık dışında.'] },
    }));
    const { view } = await prepareAddForm();
    await fireEvent.press(view.getByRole('button', { name: 'Hizmeti yayınla' }));

    expect(await view.findByText('Fiyat aralık dışında.')).toBeTruthy();
    expect(view.getByText('Süre aralık dışında.')).toBeTruthy();
    await fireEvent.changeText(view.getByLabelText('Fiyat (₺)'), '900');
    expect(view.queryByText('Fiyat aralık dışında.')).toBeNull();
    await fireEvent.press(view.getByRole('button', { name: 'Hizmeti yayınla' }));
    await waitFor(() => expect(api.addService).toHaveBeenCalledTimes(2));
    expect(api.addService).toHaveBeenLastCalledWith(expect.objectContaining({ price: 900 }));
  });

  it('shows approval price and timing errors and clears them when a new review opens', async () => {
    api.approveService.mockRejectedValueOnce(new ApiError(400, 'One or more validation errors occurred.', {
      errors: { price: ['Fiyatı kontrol et.'], BufferInMinutes: ['Hazırlık payını kontrol et.'] },
    }));
    const { view } = await prepareReview();
    await fireEvent.press(view.getByRole('button', { name: 'Onayla ve yayınla' }));

    expect(await view.findByText('Fiyatı kontrol et.')).toBeTruthy();
    expect(view.getByText('Hazırlık payını kontrol et.')).toBeTruthy();
    await fireEvent.press(view.getByRole('button', { name: 'Kapat' }));
    await fireEvent.press(view.getByRole('button', { name: 'İncele' }));
    expect(view.queryByText('Fiyatı kontrol et.')).toBeNull();
    expect(view.queryByText('Hazırlık payını kontrol et.')).toBeNull();
  });

  it.each([
    ['Süre (dk)', '30.5'], ['Süre (dk)', '1441'], ['Süre (dk)', 'Infinity'],
    ['Hazırlık (dk)', '15.5'], ['Hazırlık (dk)', '241'], ['Hazırlık (dk)', ''],
    ['Fiyat (₺)', 'Infinity'], ['Fiyat (₺)', '1000000000'], ['Fiyat (₺)', ''],
  ])('does not submit invalid %s value %s', async (label, value) => {
    const { view } = await prepareAddForm();
    await fireEvent.changeText(view.getByLabelText(label), value);

    const submit = view.getByRole('button', { name: 'Hizmeti yayınla' });
    expect(submit).toBeDisabled();
    await fireEvent.press(submit);
    expect(api.addService).not.toHaveBeenCalled();
  });

  it('does not approve a fractional duration or an out-of-range buffer', async () => {
    const { view } = await prepareReview();
    await fireEvent.changeText(view.getByLabelText('Onaylanan süre'), '30.5');
    expect(view.getByRole('button', { name: 'Onayla ve yayınla' })).toBeDisabled();
    await fireEvent.changeText(view.getByLabelText('Onaylanan süre'), '30');
    await fireEvent.changeText(view.getByLabelText('Hazırlık'), '241');
    expect(view.getByRole('button', { name: 'Onayla ve yayınla' })).toBeDisabled();
    expect(api.approveService).not.toHaveBeenCalled();
  });

  it('explains when a service name exceeds the DTO length limit', async () => {
    const { view } = await prepareAddForm();
    await fireEvent.changeText(view.getByLabelText('Hizmet adı'), 'x'.repeat(201));

    expect(view.getByText('Hizmet adı en fazla 200 karakter olmalı.')).toBeTruthy();
    expect(view.getByRole('button', { name: 'Hizmeti yayınla' })).toBeDisabled();
    expect(api.addService).not.toHaveBeenCalled();
  });

  it('keeps a pending service addition disabled after editing an input', async () => {
    const pending = deferred<Awaited<ReturnType<typeof ownerApi.addService>>>();
    api.addService.mockReturnValueOnce(pending.promise);
    const { view } = await prepareAddForm();
    await fireEvent.press(view.getByRole('button', { name: 'Hizmeti yayınla' }));
    await waitFor(() => expect(api.addService).toHaveBeenCalledTimes(1));

    await fireEvent.changeText(view.getByLabelText('Fiyat (₺)'), '900');
    const submit = view.getByRole('button', { name: 'Hizmeti yayınla' });
    expect(submit).toBeDisabled();
    await fireEvent.press(submit);
    expect(api.addService).toHaveBeenCalledTimes(1);
    await act(async () => { pending.resolve({ message: 'Saved', serviceId: 'new-service' }); });
    await waitFor(() => expect(view.getByLabelText('Hizmet adı').props.value).toBe(''));
  });

  it('keeps a pending approval disabled after editing and reopening the review', async () => {
    const pending = deferred<Awaited<ReturnType<typeof ownerApi.approveService>>>();
    api.approveService.mockReturnValueOnce(pending.promise);
    const { view } = await prepareReview();
    await fireEvent.press(view.getByRole('button', { name: 'Onayla ve yayınla' }));
    await waitFor(() => expect(api.approveService).toHaveBeenCalledTimes(1));

    await fireEvent.changeText(view.getAllByLabelText('Fiyat (₺)')[1]!, '900');
    expect(view.getByRole('button', { name: 'Onayla ve yayınla' })).toBeDisabled();
    await fireEvent.press(view.getByRole('button', { name: 'Kapat' }));
    await fireEvent.press(view.getByRole('button', { name: 'İncele' }));
    const submit = view.getByRole('button', { name: 'Onayla ve yayınla' });
    expect(submit).toBeDisabled();
    await fireEvent.press(submit);
    expect(api.approveService).toHaveBeenCalledTimes(1);
    await act(async () => { pending.resolve({ message: 'Saved' }); });
    await waitFor(() => expect(view.queryByRole('button', { name: 'Onayla ve yayınla' })).toBeNull());
  });
});
