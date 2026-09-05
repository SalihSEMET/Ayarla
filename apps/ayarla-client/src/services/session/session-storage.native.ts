import * as SecureStore from 'expo-secure-store';

const refreshTokenKey = 'ayarla.refresh-token';

export const sessionStorage = {
  clearCredential: () => SecureStore.deleteItemAsync(refreshTokenKey),
  readCredential: () => SecureStore.getItemAsync(refreshTokenKey),
  writeCredential: (serializedCredential: string) =>
    SecureStore.setItemAsync(refreshTokenKey, serializedCredential, {
      keychainAccessible: SecureStore.WHEN_UNLOCKED_THIS_DEVICE_ONLY,
    }),
};
