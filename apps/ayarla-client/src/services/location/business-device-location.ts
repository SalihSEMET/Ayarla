import * as Location from 'expo-location';
import { Platform } from 'react-native';

export const businessLocationPermissionTimeoutMs = 15000;
export const businessLocationTimeoutMs = 20000;

const permissionDeniedMessage =
  'İşletme adresini doğrulayabilmek için cihaz konumu izni vermelisin. Tarayıcı veya cihaz ayarlarından konum iznini açıp tekrar dene.';
const locationTimeoutMessage =
  'Cihaz konumu zamanında alınamadı. Konum iznini, tarayıcı ve Windows/cihaz konum ayarlarını kontrol edip tekrar dene.';
const locationUnavailableMessage =
  'Cihaz konumu belirlenemedi. Cihazında konum hizmetlerini açıp tekrar dene.';

export type BusinessDeviceLocation = {
  accuracyMeters: number;
  latitude: number;
  longitude: number;
};

function locationAbortError() {
  const error = new Error('Konum doğrulaması iptal edildi.');
  error.name = 'AbortError';
  return error;
}

function withLocationDeadline<T>(
  operation: () => Promise<T>,
  timeoutMs: number,
  timeoutMessage: string,
  signal?: AbortSignal,
): Promise<T> {
  return new Promise((resolve, reject) => {
    if (signal?.aborted) {
      reject(locationAbortError());
      return;
    }

    let settled = false;
    const finish = (callback: () => void) => {
      if (settled) return;
      settled = true;
      clearTimeout(timeout);
      signal?.removeEventListener('abort', abort);
      callback();
    };
    const abort = () => finish(() => reject(locationAbortError()));
    const timeout = setTimeout(
      () => finish(() => reject(new Error(timeoutMessage))),
      timeoutMs,
    );
    signal?.addEventListener('abort', abort, { once: true });

    // The OS/browser cannot always cancel a location request. Attach both handlers
    // and settle once so late permission/location results never resume registration.
    try {
      operation().then(
        (result) => finish(() => resolve(result)),
        (error: unknown) => finish(() => reject(error)),
      );
    } catch (error) {
      finish(() => reject(error));
    }
  });
}

function readWebLocation(signal?: AbortSignal) {
  if (globalThis.isSecureContext === false) {
    throw new Error('Konum doğrulaması için siteyi HTTPS veya localhost üzerinden açmalısın.');
  }
  if (typeof navigator === 'undefined' || !navigator.geolocation) {
    throw new Error('Bu tarayıcı cihaz konumunu desteklemiyor. Konum destekleyen bir tarayıcı veya cihaz kullan.');
  }

  // Expo's web permission request obtains a position without a timeout and then
  // obtains another position. One bounded browser request also asks permission.
  return withLocationDeadline(
    () => new Promise<GeolocationPosition>((resolve, reject) => {
      navigator.geolocation.getCurrentPosition(resolve, (error) => {
        const message = error.code === 1
          ? permissionDeniedMessage
          : error.code === 3
            ? locationTimeoutMessage
            : locationUnavailableMessage;
        reject(new Error(message));
      }, {
        enableHighAccuracy: true,
        maximumAge: 0,
        timeout: businessLocationTimeoutMs,
      });
    }),
    businessLocationTimeoutMs,
    locationTimeoutMessage,
    signal,
  );
}

export async function getBusinessDeviceLocation(
  signal?: AbortSignal,
): Promise<BusinessDeviceLocation> {
  if (signal?.aborted) throw locationAbortError();

  if (Platform.OS === 'web') {
    const position = await readWebLocation(signal);
    return toDeviceLocation(position.coords);
  }

  const permission = await withLocationDeadline(
    () => Location.requestForegroundPermissionsAsync(),
    businessLocationPermissionTimeoutMs,
    'Konum izni zamanında alınamadı. Cihazdaki izin penceresini ve konum ayarlarını kontrol edip tekrar dene.',
    signal,
  );
  if (permission.status !== Location.PermissionStatus.GRANTED) {
    throw new Error(permissionDeniedMessage);
  }

  const position = await withLocationDeadline(
    () => Location.getCurrentPositionAsync({
      accuracy: Location.Accuracy.High,
      mayShowUserSettingsDialog: true,
    }),
    businessLocationTimeoutMs,
    locationTimeoutMessage,
    signal,
  );

  return toDeviceLocation(position.coords);
}

function toDeviceLocation(coords: {
  accuracy: number | null;
  latitude: number;
  longitude: number;
}): BusinessDeviceLocation {
  const accuracyMeters = coords.accuracy ?? 5000;
  if (!Number.isFinite(coords.latitude) || Math.abs(coords.latitude) > 90 ||
      !Number.isFinite(coords.longitude) || Math.abs(coords.longitude) > 180 ||
      !Number.isFinite(accuracyMeters) || accuracyMeters < 0) {
    throw new Error(locationUnavailableMessage);
  }

  return {
    accuracyMeters,
    latitude: coords.latitude,
    longitude: coords.longitude,
  };
}
