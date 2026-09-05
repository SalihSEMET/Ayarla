// Browsers do not provide a SecureStore equivalent. Until the API exposes an
// HttpOnly refresh cookie, web sessions intentionally end when the page reloads
// instead of placing the long-lived credential in localStorage.
export const sessionStorage = {
  clearCredential: async () => undefined,
  readCredential: async (): Promise<string | null> => null,
  writeCredential: async (_serializedCredential: string) => undefined,
};
