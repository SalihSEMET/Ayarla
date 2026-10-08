import { act, fireEvent, render, waitFor } from '@testing-library/react-native';
import * as Location from 'expo-location';

import type { RegisterBusinessRequest } from '@/services/api/contracts';
import { locationApi } from '@/services/api/location-api';
import {
  businessLocationPermissionTimeoutMs,
  businessLocationTimeoutMs,
} from '@/services/location/business-device-location';

import { RegisterBusinessScreen } from '../register-business-screen';

const mockReplace = jest.fn();
const mockRegister = jest.fn<Promise<void>, [RegisterBusinessRequest]>();
const mockSessionState = { busy: false, error: null, mode: 'owner', registerBusiness: mockRegister };
jest.mock('@tanstack/react-query', () => ({ useQuery: () => ({ data: { categories: [{ id: 'hair', label: 'Kuaför' }] }, isPending: false }) }));
jest.mock('@/services/api/marketplace-api', () => ({ marketplaceApi: { catalog: jest.fn() } }));

jest.mock('expo-crypto', () => ({
  randomUUID: () => '019cba83-5d7a-7000-8000-000000000003',
}));
jest.mock('expo-router', () => ({
  Link: () => null,
  useRouter: () => ({ replace: mockReplace }),
}));
jest.mock('@/features/auth/components/auth-shell', () => ({
  AuthShell: ({ children }: { children: React.ReactNode }) => children,
}));
jest.mock('@/components/ui/app-select-field', () => ({
  AppSelectField: ({ disabled, label, loading, onChange, options }: {
    disabled?: boolean;
    label: string;
    loading?: boolean;
    onChange: (value: number) => void;
    options: { value: number }[];
  }) => {
    const { Pressable, Text } = jest.requireActual<typeof import('react-native')>('react-native');
    return <Pressable
      accessibilityLabel={label}
      accessibilityRole="button"
      accessibilityState={{ disabled: disabled || loading }}
      disabled={disabled || loading}
      onPress={() => onChange(options[0]!.value)}>
      <Text>{label}</Text>
    </Pressable>;
  },
}));
jest.mock('@/services/session/session-store', () => ({
  useSessionStore: Object.assign(
    (selector: (state: typeof mockSessionState) => unknown) => selector(mockSessionState),
    { getState: () => mockSessionState, setState: jest.fn() },
  ),
}));
jest.mock('@/services/api/location-api', () => ({
  locationApi: {
    getDistricts: jest.fn(),
    getNeighborhoods: jest.fn(),
    getProvinces: jest.fn(),
    verifyBusiness: jest.fn(),
  },
}));
jest.mock('expo-location', () => ({
  Accuracy: { High: 4 },
  PermissionStatus: { GRANTED: 'granted' },
  getCurrentPositionAsync: jest.fn(),
  requestForegroundPermissionsAsync: jest.fn(),
}));

const api = jest.mocked(locationApi);
const requestPermission = jest.mocked(Location.requestForegroundPermissionsAsync);
const getPosition = jest.mocked(Location.getCurrentPositionAsync);
const position = { coords: { accuracy: 12, latitude: 41.0082, longitude: 28.9784 } } as Location.LocationObject;
const verification = { verificationToken: 'verified-location-token' } as never;

function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (reason: unknown) => void;
  const promise = new Promise<T>((onResolve, onReject) => { resolve = onResolve; reject = onReject; });
  return { promise, reject, resolve };
}

async function fillRegistration() {
  const view = await render(<RegisterBusinessScreen />);
  for (const [label, value] of [
    ['Ad', 'Test'], ['Soyad', 'Owner'], ['E-posta', 'owner@example.com'],
    ['Şifre', 'StrongPassword123!'], ['İşletme adı', 'Test business'],
    ['Cadde / Sokak', 'Test sokak'], ['Adres detayı', 'No: 4'],
  ]) {
    await fireEvent.changeText(view.getByLabelText(label!), value!);
  }
  await fireEvent.press(view.getByRole('button', { name: 'Kategori' }));
  await waitFor(() => expect(view.getByRole('button', { name: 'Şehir' })).toBeEnabled());
  await fireEvent.press(view.getByRole('button', { name: 'Şehir' }));
  await waitFor(() => expect(view.getByRole('button', { name: 'İlçe' })).toBeEnabled());
  await fireEvent.press(view.getByRole('button', { name: 'İlçe' }));
  await waitFor(() => expect(view.getByRole('button', { name: 'Mahalle' })).toBeEnabled());
  await fireEvent.press(view.getByRole('button', { name: 'Mahalle' }));
  return view;
}

describe('RegisterBusinessScreen address verification', () => {
  beforeEach(() => {
    jest.resetAllMocks();
    jest.useFakeTimers();
    mockSessionState.busy = false;
    mockSessionState.error = null;
    api.getProvinces.mockResolvedValue([{ id: 28, name: 'Giresun' }]);
    api.getDistricts.mockResolvedValue([{ id: 1, name: 'Merkez' }]);
    api.getNeighborhoods.mockResolvedValue([{ id: 2, name: 'Gaziler' }]);
    requestPermission.mockResolvedValue({ status: 'granted' } as never);
    getPosition.mockResolvedValue(position);
    api.verifyBusiness.mockResolvedValue(verification);
    mockRegister.mockResolvedValue(undefined);
  });

  afterEach(() => { jest.useRealTimers(); });

  it('shows device acquisition separately and recovers when the permission prompt never answers', async () => {
    const permission = deferred<Location.LocationPermissionResponse>();
    requestPermission.mockReturnValue(permission.promise);
    const view = await fillRegistration();
    await fireEvent.press(view.getByRole('button', { name: 'İşletmemi oluştur' }));
    expect(view.getByRole('button', { name: 'Cihaz konumu alınıyor' })).toBeDisabled();
    expect(view.getByLabelText('Cadde / Sokak').props.editable).toBe(false);
    expect(view.getByRole('button', { name: 'Şehir' })).toBeDisabled();

    await act(async () => { await jest.advanceTimersByTimeAsync(businessLocationPermissionTimeoutMs); });
    expect(view.getByText(/Konum izni zamanında alınamadı/)).toBeTruthy();
    expect(view.getByRole('button', { name: 'İşletmemi oluştur' })).toBeEnabled();
    expect(view.getByLabelText('Cadde / Sokak').props.editable).toBe(true);
    expect(api.verifyBusiness).not.toHaveBeenCalled();
    expect(mockRegister).not.toHaveBeenCalled();

    await act(async () => { permission.resolve({ status: 'granted' } as never); });
    expect(getPosition).not.toHaveBeenCalled();
  });

  it('retries after position timeout without accepting an old late position', async () => {
    const oldPosition = deferred<Location.LocationObject>();
    getPosition.mockReturnValueOnce(oldPosition.promise);
    const view = await fillRegistration();
    await fireEvent.press(view.getByRole('button', { name: 'İşletmemi oluştur' }));
    await act(async () => { await jest.advanceTimersByTimeAsync(businessLocationTimeoutMs); });
    expect(view.getByText(/Cihaz konumu zamanında alınamadı/)).toBeTruthy();
    expect(view.getByRole('button', { name: 'İşletmemi oluştur' })).toBeEnabled();

    await act(async () => { oldPosition.resolve(position); });
    expect(api.verifyBusiness).not.toHaveBeenCalled();
    await fireEvent.press(view.getByRole('button', { name: 'İşletmemi oluştur' }));
    await waitFor(() => expect(mockRegister).toHaveBeenCalledTimes(1));
    expect(api.verifyBusiness).toHaveBeenCalledTimes(1);
    expect(mockRegister).toHaveBeenCalledWith(expect.objectContaining({
      ownerEmail: 'owner@example.com', street: 'Test sokak', locationVerificationToken: 'verified-location-token',
    }));
  });

  it('recovers after location denial and never bypasses verification', async () => {
    requestPermission.mockResolvedValue({ status: 'denied' } as never);
    const view = await fillRegistration();
    await fireEvent.press(view.getByRole('button', { name: 'İşletmemi oluştur' }));
    expect(view.getByText(/cihaz konumu izni vermelisin/)).toBeTruthy();
    expect(view.getByRole('button', { name: 'İşletmemi oluştur' })).toBeEnabled();
    expect(api.verifyBusiness).not.toHaveBeenCalled();
    expect(mockRegister).not.toHaveBeenCalled();
  });

  it('cancels location work and ignores a late error from the canceled attempt', async () => {
    const oldPosition = deferred<Location.LocationObject>();
    getPosition.mockReturnValueOnce(oldPosition.promise);
    const view = await fillRegistration();
    await fireEvent.press(view.getByRole('button', { name: 'İşletmemi oluştur' }));
    await fireEvent.press(view.getByRole('button', { name: 'Doğrulamayı iptal et' }));
    expect(view.getByRole('button', { name: 'İşletmemi oluştur' })).toBeEnabled();
    await act(async () => { oldPosition.reject(new Error('late location error')); });
    expect(view.queryByText('late location error')).toBeNull();
    expect(api.verifyBusiness).not.toHaveBeenCalled();
  });

  it('keeps a new pending attempt intact when a canceled old position arrives', async () => {
    const oldPosition = deferred<Location.LocationObject>();
    const newPosition = deferred<Location.LocationObject>();
    getPosition.mockReturnValueOnce(oldPosition.promise).mockReturnValueOnce(newPosition.promise);
    const view = await fillRegistration();
    await fireEvent.press(view.getByRole('button', { name: 'İşletmemi oluştur' }));
    await fireEvent.press(view.getByRole('button', { name: 'Doğrulamayı iptal et' }));
    await fireEvent.press(view.getByRole('button', { name: 'İşletmemi oluştur' }));
    await act(async () => { oldPosition.resolve(position); });
    expect(view.getByRole('button', { name: 'Cihaz konumu alınıyor' })).toBeDisabled();
    expect(api.verifyBusiness).not.toHaveBeenCalled();
    await act(async () => { newPosition.resolve(position); });
    expect(mockRegister).toHaveBeenCalledTimes(1);
  });

  it('aborts verification on cancel and never registers with a late token', async () => {
    const oldVerification = deferred<Awaited<ReturnType<typeof locationApi.verifyBusiness>>>();
    api.verifyBusiness.mockReturnValueOnce(oldVerification.promise);
    const view = await fillRegistration();
    await fireEvent.press(view.getByRole('button', { name: 'İşletmemi oluştur' }));
    expect(view.getByRole('button', { name: 'Adres doğrulanıyor' })).toBeDisabled();
    const signal = api.verifyBusiness.mock.calls[0]?.[1];
    expect(signal).toBeInstanceOf(AbortSignal);
    await fireEvent.press(view.getByRole('button', { name: 'Doğrulamayı iptal et' }));
    expect(signal?.aborted).toBe(true);
    await act(async () => { oldVerification.resolve(verification); });
    expect(mockRegister).not.toHaveBeenCalled();
    expect(view.getByRole('button', { name: 'İşletmemi oluştur' })).toBeEnabled();
  });

  it('recovers after server verification failure without starting registration', async () => {
    api.verifyBusiness.mockRejectedValueOnce(new Error('Adres doğrulanamadı.'));
    const view = await fillRegistration();
    await fireEvent.press(view.getByRole('button', { name: 'İşletmemi oluştur' }));
    expect(view.getByText('Adres doğrulanamadı.')).toBeTruthy();
    expect(view.getByRole('button', { name: 'İşletmemi oluştur' })).toBeEnabled();
    expect(mockRegister).not.toHaveBeenCalled();
  });

  it('does not offer cancellation after registration starts', async () => {
    const registration = deferred<void>();
    mockRegister.mockReturnValueOnce(registration.promise);
    const view = await fillRegistration();
    await fireEvent.press(view.getByRole('button', { name: 'İşletmemi oluştur' }));
    expect(view.getByRole('button', { name: 'İşletme oluşturuluyor' })).toBeDisabled();
    expect(view.queryByRole('button', { name: 'Doğrulamayı iptal et' })).toBeNull();
    await act(async () => { registration.resolve(); });
    expect(mockReplace).toHaveBeenCalledTimes(1);
  });

  it('aborts on unmount so a late location never verifies or registers', async () => {
    const pendingPosition = deferred<Location.LocationObject>();
    getPosition.mockReturnValueOnce(pendingPosition.promise);
    const view = await fillRegistration();
    await fireEvent.press(view.getByRole('button', { name: 'İşletmemi oluştur' }));
    await view.unmount();
    await act(async () => { pendingPosition.resolve(position); });
    expect(api.verifyBusiness).not.toHaveBeenCalled();
    expect(mockRegister).not.toHaveBeenCalled();
    expect(mockReplace).not.toHaveBeenCalled();
  });
});
