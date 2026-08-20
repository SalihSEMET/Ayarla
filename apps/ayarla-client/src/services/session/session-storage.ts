// TypeScript and non-platform tooling resolve this fallback. Expo's resolver
// prefers `.native.ts` on Android/iOS and `.web.ts` in browsers.
export { sessionStorage } from './session-storage.web';
