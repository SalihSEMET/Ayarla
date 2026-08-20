# Ayarla Client

Universal Expo application for Ayarla customers, employees and business owners.
The same strict TypeScript codebase targets web, Android and iOS.

## Requirements

- Node.js 22.13 or newer
- pnpm 11
- an Ayarla API reachable from the device or browser

## Configuration

Copy `.env.example` to an ignored `.env.local` file and set the API origin:

```bash
EXPO_PUBLIC_API_URL=https://localhost:7181
```

Physical devices cannot reach the computer through `localhost`. Use the
computer's LAN address or a deployed HTTPS staging API for device testing.

## Commands

```bash
pnpm install
pnpm start
pnpm web
pnpm typecheck
pnpm lint
pnpm test
pnpm export:web
```

Expo SDK 57 development builds are the release target. Expo Go can be useful
for early UI work, but production features such as remote push notifications
must be verified with a development build.
