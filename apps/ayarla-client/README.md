# Ayarla Client

Universal Expo application for Ayarla customers, employees and business owners.
The same strict TypeScript codebase targets web, Android and iOS.

## Requirements

- Node.js 22.13 or newer
- pnpm 11
- an Ayarla API reachable from the device or browser

## Configuration

For local web development, copy `.env.example` to an ignored `.env.local`
file and match the backend's `http` launch profile:

```bash
EXPO_PUBLIC_API_URL=http://localhost:5165
```

When the setting is absent, a development web bundle opened on `localhost`,
`127.0.0.1` or `[::1]` also defaults to this HTTP profile. This fallback is
limited to local web development; it does not change native or production
transport settings. An explicit API setting always takes precedence. Only
loopback HTTP API hosts are aligned with the local browser host; remote API
addresses are not rewritten.

Start the API and client in separate terminals from the repository root,
after configuring the backend's database and signing secrets:

```bash
dotnet run --project Ayarla.WebAPI --launch-profile http
```

```bash
pnpm --dir apps/ayarla-client exec expo start --web --localhost --port 8081
```

Open `http://localhost:8081`. If using the backend's `https` launch profile
instead, explicitly set `EXPO_PUBLIC_API_URL=https://localhost:7181` and trust
the local development certificate. Restart Expo after changing an API setting
and fully reload the page to discard an older bundle.

Physical devices cannot reach the computer through `localhost`. Use the
computer's LAN address or a deployed HTTPS staging API for device testing.
Preview and production builds must explicitly configure a reachable HTTPS API.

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
