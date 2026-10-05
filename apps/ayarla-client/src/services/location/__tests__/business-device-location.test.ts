import * as Location from 'expo-location';
import { Platform } from 'react-native';

import {
  businessLocationPermissionTimeoutMs,
  businessLocationTimeoutMs,
  getBusinessDeviceLocation,
} from '../business-device-location';

jest.mock('expo-location', () => ({
  Accuracy: { High: 4 },
  PermissionStatus: { GRANTED: 'granted' },
  getCurrentPositionAsync: jest.fn(),
  requestForegroundPermissionsAsync: jest.fn(),
}));

const requestPermission = jest.mocked(Location.requestForegroundPermissionsAsync);
const getCurrentPosition = jest.mocked(Location.getCurrentPositionAsync);
const originalPlatform = Platform.OS;
const originalNavigator = Object.getOwnPropertyDescriptor(globalThis, 'navigator');
const originalSecureContext = Object.getOwnPropertyDescriptor(globalThis, 'isSecureContext');
const coordinates = { accuracy: 12, latitude: 41.0082, longitude: 28.9784 };

function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (reason: unknown) => void;
  const promise = new Promise<T>((onResolve, onReject) => {
    resolve = onResolve;
    reject = onReject;
  });
  return { promise, reject, resolve };
}

function configureWeb(geolocation?: Partial<Geolocation>) {
  Platform.OS = 'web';
  Object.defineProperty(globalThis, 'navigator', {
    configurable: true,
    value: { geolocation },
  });
  Object.defineProperty(globalThis, 'isSecureContext', {
    configurable: true,
    value: true,
  });
}

describe('business device location', () => {
  beforeEach(() => {
    jest.resetAllMocks();
    jest.useFakeTimers();
    Platform.OS = 'ios';
  });

  afterEach(() => {
    expect(jest.getTimerCount()).toBe(0);
    jest.useRealTimers();
    Platform.OS = originalPlatform;
    if (originalNavigator) Object.defineProperty(globalThis, 'navigator', originalNavigator);
    else Reflect.deleteProperty(globalThis, 'navigator');
    if (originalSecureContext) Object.defineProperty(globalThis, 'isSecureContext', originalSecureContext);
    else Reflect.deleteProperty(globalThis, 'isSecureContext');
  });

  it('requests foreground permission before reading a precise location', async () => {
    requestPermission.mockResolvedValue({ status: 'granted' } as never);
    getCurrentPosition.mockResolvedValue({
      coords: {
        accuracy: 12,
        latitude: 41.0082,
        longitude: 28.9784,
      },
    } as never);

    await expect(getBusinessDeviceLocation()).resolves.toEqual({
      accuracyMeters: 12,
      latitude: 41.0082,
      longitude: 28.9784,
    });
    expect(requestPermission).toHaveBeenCalledTimes(1);
    expect(getCurrentPosition).toHaveBeenCalledWith({
      accuracy: Location.Accuracy.High,
      mayShowUserSettingsDialog: true,
    });
    expect(requestPermission.mock.invocationCallOrder[0]).toBeLessThan(
      getCurrentPosition.mock.invocationCallOrder[0]!,
    );
  });

  it('does not read location when foreground permission is denied', async () => {
    requestPermission.mockResolvedValue({ status: 'denied' } as never);

    await expect(getBusinessDeviceLocation()).rejects.toThrow(
      'İşletme adresini doğrulayabilmek için cihaz konumu izni vermelisin.',
    );
    expect(getCurrentPosition).not.toHaveBeenCalled();
  });

  it('bounds a permission prompt which never settles and ignores its late grant', async () => {
    const permission = deferred<Location.LocationPermissionResponse>();
    requestPermission.mockReturnValue(permission.promise);
    const result = getBusinessDeviceLocation();
    const rejection = expect(result).rejects.toThrow('Konum izni zamanında alınamadı');
    await jest.advanceTimersByTimeAsync(businessLocationPermissionTimeoutMs);
    await rejection;

    permission.resolve({ status: 'granted' } as never);
    await Promise.resolve();
    expect(getCurrentPosition).not.toHaveBeenCalled();
  });

  it('bounds an unavailable native position and permits a new successful attempt', async () => {
    const position = deferred<Location.LocationObject>();
    requestPermission.mockResolvedValue({ status: 'granted' } as never);
    getCurrentPosition.mockReturnValueOnce(position.promise);
    const rejection = expect(getBusinessDeviceLocation()).rejects.toThrow('Cihaz konumu zamanında alınamadı');
    await jest.advanceTimersByTimeAsync(businessLocationTimeoutMs);
    await rejection;

    getCurrentPosition.mockResolvedValue({ coords: coordinates } as never);
    await expect(getBusinessDeviceLocation()).resolves.toMatchObject({ accuracyMeters: 12 });
    position.reject(new Error('late provider failure'));
    await Promise.resolve();
  });

  it('cancels before permission and does not start OS work', async () => {
    const controller = new AbortController();
    controller.abort();
    await expect(getBusinessDeviceLocation(controller.signal)).rejects.toMatchObject({ name: 'AbortError' });
    expect(requestPermission).not.toHaveBeenCalled();
  });

  it('cancels pending native acquisition and ignores its late success', async () => {
    const position = deferred<Location.LocationObject>();
    requestPermission.mockResolvedValue({ status: 'granted' } as never);
    getCurrentPosition.mockReturnValue(position.promise);
    const controller = new AbortController();
    const result = getBusinessDeviceLocation(controller.signal);
    const rejection = expect(result).rejects.toMatchObject({ name: 'AbortError' });
    await Promise.resolve();
    controller.abort();
    await rejection;
    position.resolve({ coords: coordinates } as never);
    await Promise.resolve();
  });

  it('reads a fresh web position in one permission-capable bounded request', async () => {
    const readPosition = jest.fn((success: PositionCallback) => {
      success({ coords: coordinates } as GeolocationPosition);
    });
    configureWeb({ getCurrentPosition: readPosition });
    await expect(getBusinessDeviceLocation()).resolves.toEqual({
      accuracyMeters: 12, latitude: 41.0082, longitude: 28.9784,
    });
    expect(readPosition).toHaveBeenCalledTimes(1);
    expect(readPosition).toHaveBeenCalledWith(expect.any(Function), expect.any(Function), {
      enableHighAccuracy: true,
      maximumAge: 0,
      timeout: businessLocationTimeoutMs,
    });
    expect(requestPermission).not.toHaveBeenCalled();
    expect(getCurrentPosition).not.toHaveBeenCalled();
  });

  it.each([
    [1, 'cihaz konumu izni vermelisin'],
    [2, 'Cihaz konumu belirlenemedi'],
    [3, 'Cihaz konumu zamanında alınamadı'],
  ])('provides an actionable web geolocation error for code %s', async (code, message) => {
    configureWeb({ getCurrentPosition: jest.fn((_success, failure) => {
      failure?.({ code } as GeolocationPositionError);
    }) });
    await expect(getBusinessDeviceLocation()).rejects.toThrow(message);
  });

  it('bounds a silent browser including unanswered permission and ignores late callbacks', async () => {
    let success!: PositionCallback;
    let failure!: PositionErrorCallback;
    configureWeb({ getCurrentPosition: jest.fn((onSuccess, onFailure) => {
      success = onSuccess;
      failure = onFailure!;
    }) });
    const rejection = expect(getBusinessDeviceLocation()).rejects.toThrow('Cihaz konumu zamanında alınamadı');
    await jest.advanceTimersByTimeAsync(businessLocationTimeoutMs);
    await rejection;
    success({ coords: coordinates } as GeolocationPosition);
    failure({ code: 2 } as GeolocationPositionError);
    await Promise.resolve();
  });

  it('cancels pending browser acquisition without consuming a late callback', async () => {
    let success!: PositionCallback;
    configureWeb({ getCurrentPosition: jest.fn((onSuccess) => { success = onSuccess; }) });
    const controller = new AbortController();
    const result = getBusinessDeviceLocation(controller.signal);
    const rejection = expect(result).rejects.toMatchObject({ name: 'AbortError' });
    controller.abort();
    await rejection;
    success({ coords: coordinates } as GeolocationPosition);
    await Promise.resolve();
  });

  it('explains unsupported browsers without trying Expo permission APIs', async () => {
    configureWeb();
    await expect(getBusinessDeviceLocation()).rejects.toThrow('Bu tarayıcı cihaz konumunu desteklemiyor');
    expect(requestPermission).not.toHaveBeenCalled();
  });

  it('explains insecure web contexts without starting a location request', async () => {
    const readPosition = jest.fn();
    configureWeb({ getCurrentPosition: readPosition });
    Object.defineProperty(globalThis, 'isSecureContext', { configurable: true, value: false });
    await expect(getBusinessDeviceLocation()).rejects.toThrow('HTTPS veya localhost');
    expect(readPosition).not.toHaveBeenCalled();
  });

  it.each([
    { accuracy: NaN, latitude: 41, longitude: 28 },
    { accuracy: -1, latitude: 41, longitude: 28 },
    { accuracy: 12, latitude: Infinity, longitude: 28 },
    { accuracy: 12, latitude: 91, longitude: 28 },
    { accuracy: 12, latitude: 41, longitude: -181 },
  ])('rejects invalid device coordinates: %p', async (coords) => {
    requestPermission.mockResolvedValue({ status: 'granted' } as never);
    getCurrentPosition.mockResolvedValue({ coords } as never);
    await expect(getBusinessDeviceLocation()).rejects.toThrow('Cihaz konumu belirlenemedi');
  });
});
