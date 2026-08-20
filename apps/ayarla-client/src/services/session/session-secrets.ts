import { sessionStorage } from './session-storage';

let refreshTokenInMemory: string | null = null;

export async function loadRefreshToken() {
  refreshTokenInMemory ??= await sessionStorage.readRefreshToken();
  return refreshTokenInMemory;
}

export async function saveRefreshToken(refreshToken: string) {
  refreshTokenInMemory = refreshToken;
  await sessionStorage.writeRefreshToken(refreshToken);
}

export async function clearRefreshToken() {
  refreshTokenInMemory = null;
  await sessionStorage.clearRefreshToken();
}
