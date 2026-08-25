import * as Location from 'expo-location';

import { getBusinessDeviceLocation } from '../business-device-location';

jest.mock('expo-location', () => ({
  Accuracy: { High: 4 },
  PermissionStatus: { GRANTED: 'granted' },
  getCurrentPositionAsync: jest.fn(),
  requestForegroundPermissionsAsync: jest.fn(),
}));

const requestPermission = jest.mocked(Location.requestForegroundPermissionsAsync);
const getCurrentPosition = jest.mocked(Location.getCurrentPositionAsync);

describe('business device location', () => {
  beforeEach(() => {
    jest.clearAllMocks();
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
});
