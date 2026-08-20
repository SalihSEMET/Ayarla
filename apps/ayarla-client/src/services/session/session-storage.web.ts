// Browsers do not provide a SecureStore equivalent. Until the API exposes an
// HttpOnly refresh cookie, web sessions intentionally end when the page reloads
// instead of placing the long-lived credential in localStorage.
export const sessionStorage = {
  readRefreshToken: async () => null,
  writeRefreshToken: async (_refreshToken: string) => undefined,
  clearRefreshToken: async () => undefined,
};
