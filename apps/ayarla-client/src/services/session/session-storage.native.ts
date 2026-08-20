import * as SecureStore from 'expo-secure-store';

const refreshTokenKey = 'ayarla.refresh-token';

export const sessionStorage = {
  readRefreshToken: () => SecureStore.getItemAsync(refreshTokenKey),
  writeRefreshToken: (refreshToken: string) =>
    SecureStore.setItemAsync(refreshTokenKey, refreshToken, {
      keychainAccessible: SecureStore.WHEN_UNLOCKED_THIS_DEVICE_ONLY,
    }),
  clearRefreshToken: () => SecureStore.deleteItemAsync(refreshTokenKey),
};
