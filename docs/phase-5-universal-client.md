# Phase 5: Universal Expo Client

## Scope

Phase 5 adds a production-shaped Expo SDK 57 application under
`apps/ayarla-client`. Expo Router, React Native Web and TypeScript provide one
codebase for Web, Android and iOS. The application consumes the real API; it
does not ship role dashboards backed by mock data.

The phase includes:

- responsive marketplace discovery, GPS filtering, idempotent booking,
  reason-and-cutoff-aware cancellation and reviews for customers;
- camera QR attendance, daily appointment lifecycle controls and service
  proposals for employees;
- appointment lifecycle, analytics, team, schedule, service, QR and attendance
  management for business owners;
- read-only platform observability for Super Admins; and
- SignalR chat, attendance QR and appointment reminder clients with REST
  recovery paths.

## Client architecture

The client uses these boundaries:

- `src/app` contains typed Expo Router routes and role gates;
- `src/features` owns role-oriented screens and components;
- `src/services/api` owns typed HTTP contracts and role APIs;
- `src/services/session` owns authentication state, refresh rotation and secure
  token persistence;
- `src/services/realtime` owns authenticated SignalR connections; and
- `src/services/notifications` provides platform-specific notification adapters.

TanStack Query owns server state and cache invalidation. Zustand owns only the
active authenticated session and selected access mode. Native refresh tokens
are stored with Expo SecureStore. The browser adapter deliberately keeps the
refresh token in memory: a page reload signs the browser out until the backend
provides an HttpOnly refresh-cookie contract.

SignalR access-token factories read the latest session and rotate an expiring
token before reconnecting. Chat sends through SignalR while connected and falls
back to idempotent REST sends plus ten-second polling when disconnected. The
owner QR display falls back to the authenticated QR endpoint every 30 seconds.
Reminder history is always recoverable through REST.

Appointment queries refetch every 30 seconds while the application is in the
foreground. After a lifecycle `409 Conflict`, the client closes stale action UI,
invalidates the exact active appointment query and refetches the server state
before another action is offered.

## Backend client surfaces added in this phase

The universal client required a few role-safe read models that did not exist in
the Phase 4 API:

- `GET /api/appointment/mine` and
  `PUT /api/appointment/{appointmentId}/cancel` derive the customer from JWT;
- customer cancellation carries a validated reason and is available only before
  the configured start-time cutoff;
- `PUT /api/appointment-lifecycle/{appointmentId}/transition` exposes
  `Approve`, `Reject`, `CheckIn`, `StartService`, `Complete`, `Cancel` and
  `MarkNoShow` according to the server-provided allowed-action set;
- `/api/employee-portal` exposes only the current employee profile, services and
  appointments for the selected tenant;
- `GET /api/business/profile` returns the selected owner's business and current
  opening hours; and
- `/api/platform-admin` exposes read-only aggregate and business views under the
  `platform-admin` policy.

Customer cancellation suppresses undelivered reminder rows in the same
transaction. Employee and platform queries explicitly preserve tenant and role
boundaries. SQL Server integration scenarios cover these query shapes when the
test connection is available.

## Local setup

Install the workspace dependencies and copy the environment template:

```bash
cd apps/ayarla-client
pnpm install
cp .env.example .env
```

For local browser development, use `http://localhost:5165` with the backend's
`--launch-profile http`. An unconfigured development web bundle opened on a
loopback host also uses this profile. An explicit `EXPO_PUBLIC_API_URL` takes
precedence; use `https://localhost:7181` for `--launch-profile https` and trust
the development certificate. Native and production defaults are unchanged;
deployed builds must explicitly configure a reachable HTTPS API. See the
[local connection fix](local-api-connection-fix.md) for the fallback boundaries.
The API CORS allowlist includes Expo Web's local port in Development.
A deployed web origin must be added through
`Cors__AllowedOrigins__0`, `Cors__AllowedOrigins__1`, and so on.

A physical phone cannot reach the computer through `localhost`. For LAN
development, bind the API to all interfaces and use the computer's LAN address:

```bash
dotnet run --project Ayarla.WebAPI --urls http://0.0.0.0:5181
```

Then configure the client locally:

```dotenv
EXPO_PUBLIC_API_URL=http://192.168.1.50:5181
EXPO_PUBLIC_ALLOW_HTTP=true
```

Replace the example IP with the development computer's current LAN IP. The
phone and computer must share a network and the firewall must allow the chosen
port. Cleartext transport is enabled only when
`EXPO_PUBLIC_ALLOW_HTTP=true`; preview and production builds must use an HTTPS
API and leave it false.

Start each target with:

```bash
pnpm web
pnpm start:dev-client
```

Expo Go remains useful for early screen checks, but development builds are the
phase acceptance target because camera, secure storage and notification behavior
must match the compiled application.

## EAS build profiles

`eas.json` defines four practical paths:

| Profile | Target | Output |
| --- | --- | --- |
| `development` | physical Android/iOS | internal development client |
| `development-simulator` | iOS Simulator | unsigned simulator development client |
| `preview` | tester devices | Android APK and iOS internal distribution |
| `preview-simulator` | iOS Simulator | bundled preview application |
| `production` | stores/TestFlight | signed store artifacts with auto-increment |

The repository intentionally does not claim an Expo account or commit an EAS
project ID. The project owner performs the one-time ownership setup:

```bash
npx eas-cli@latest login
npx eas-cli@latest init
```

Configure `EXPO_PUBLIC_API_URL` in the corresponding EAS environment before
building. It must be a reachable HTTPS endpoint for preview and production.
Then create installable builds:

```bash
npx eas-cli@latest build --profile preview --platform android
npx eas-cli@latest build --profile development --platform ios
npx eas-cli@latest build --profile preview-simulator --platform ios
```

The Android preview artifact is an APK that can be installed directly. A
physical iOS internal build requires an Apple Developer account, registered test
devices and signing credentials. TestFlight uses the `production` profile and
EAS Submit:

```bash
npx eas-cli@latest build --profile production --platform ios
npx eas-cli@latest submit --profile production --platform ios
```

These external account and credential steps cannot be completed by source code
alone.

## Phase 5 notification acceptance boundary

The Phase 4 notification gateway publishes durable Hangfire reminder delivery
through SignalR. Phase 5 presents those events as in-app history and, when the
user grants permission, as a local Android/iOS notification while the client is
connected. Web keeps the durable in-app history without importing native
notification code.

At the Phase 5 boundary, true background remote delivery while the application
was terminated still required a device-token registration contract and a push
provider. Phase 6 subsequently added Expo device-token registration and remote
push delivery. The historical Phase 5 boundary does not affect foreground
testing, REST history recovery or Hangfire durability.

## Verification

Run the client gates from the client directory:

```bash
pnpm verify
pnpm export:web
pnpm export:native
```

Run backend gates from the repository root:

```bash
dotnet build Ayarla.slnx --configuration Release --no-restore --warnaserror
dotnet test Ayarla.slnx --configuration Release --no-build --no-restore
```

The optional `AYARLA_TEST_SQLSERVER` suite remains the source of truth for
provider-specific spatial queries, locking and migration execution.
