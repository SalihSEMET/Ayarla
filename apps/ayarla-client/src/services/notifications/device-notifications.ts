// TypeScript and non-platform tooling resolve this safe fallback. Expo selects
// `.native.ts` for Android/iOS and `.web.ts` in browsers.
export * from './device-notifications.web';
