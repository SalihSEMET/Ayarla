# Session Isolation Verification

This document records the implementation and final verification of roadmap
phase 1, **Session and client data isolation**.

## Environment

- Date: 2026-09-06
- Operating system: Windows 11 Pro
- Base commit: `1c3c37d` (`main`)
- Working branch: `codex/step-02-session-isolation`
- SQL Server instance: `localhost\SQLEXPRESS`
- Application database: `Ayarla`

The Windows-authenticated `master` connection was used only to reach the local
SQL Server instance and create isolated integration-test databases. No database
credential or application secret was committed.

## Session-scoped client data

All authenticated query keys now begin with one session scope containing the
session epoch, user ID, tenant ID and selected access mode. Owner, employee,
customer, admin, chat, reminder and queue data use the central key factory.
Public discovery data and device-only permission state remain outside this
private boundary.

On login, logout, tenant selection or access-mode change, the client cancels
active private queries, removes private query and mutation caches, and only then
publishes the new session state. Authenticated HTTP requests capture the active
boundary and reject a late result if the user, tenant, mode or epoch changed.
Abort signals are propagated through all HTTP query functions. Deterministic
4xx query failures are not retried; timeout, throttling, network and server
failures retain bounded retry behavior.

Regression coverage includes user A -> logout -> user B, tenant A -> tenant B,
late tenant selection, late HTTP completion, cache-clear ordering and public or
device cache preservation.

## Refresh rotation and sign-out

REST requests, SignalR token acquisition and application hydration share one
refresh single-flight coordinator. Native credentials are stored as a versioned
SecureStore envelope. The refresh token and a stable attempt ID are persisted
before the request, so a timeout or process restart retries the same logical
rotation. Only definitive 400/401 responses erase an invalid credential;
offline, timeout, 429 and 5xx responses keep it for controlled retry.

The API accepts an optional `refreshAttemptId` for legacy-client compatibility.
Current clients always send it. Repeating the same token and attempt replays the
same replacement; using a rotated token with a different attempt revokes its
entire family. Family revocation is a single conditional SQL update, preventing
a concurrent refresh from leaving an active replacement after sign-out.

Local sign-out handles SecureStore read/delete failures defensively. If both
durable local erasure and server revocation fail, the application keeps the
authenticated state and shows a retryable error instead of reporting a false
successful logout. A successful server family revoke safely completes logout
even when local secure-storage deletion is unavailable.

Migration `20260905224824_AddRefreshAttemptIdempotency` adds the nullable
`dbo.AuthSessions.RefreshAttemptId` column. It was applied successfully to the
local `Ayarla` database and confirmed as the latest migration.

## Realtime recovery

SignalR initial starts and established reconnects use a cancellable, bounded
exponential retry policy with full jitter. Shared NetInfo and AppState tracking
pauses connections while offline or in the background and restarts them when
the application can connect again. Chat group membership and durable REST
caches are reconciled before the channel is reported as connected.

Chat, attendance QR and reminder callbacks reject stale session scopes. Chat
and QR screens retain REST polling and show connection status plus a manual
retry action when automatic attempts are exhausted. Exhaustion logging uses an
allow-listed failure summary and never includes raw errors, URLs or tokens.

## Final verification

| Check | Result |
| --- | --- |
| Release backend build with `--warnaserror` | Passed, 0 warnings and 0 errors |
| Solution tests without SQL Server opt-in | 137 passed; 10 SQL tests skipped |
| Infrastructure tests with local SQL Server | 54 passed, 0 skipped |
| Focused client session/query tests | 8 suites and 63 tests passed |
| Focused client realtime tests | 8 suites and 32 tests passed |
| Full client `pnpm verify` | Expo check, TypeScript and ESLint passed; 26 Jest suites and 121 tests passed |
| NuGet vulnerability audit | No vulnerable direct or transitive packages |
| pnpm vulnerability audit | Only the documented build-time UUID exception remains |

## Deployment order

The migration is additive and must be applied before the new API binaries.
After the migration, drain or replace all older API instances before releasing
clients that rely on idempotent refresh retry. Older API binaries ignore the
additional JSON field but cannot replay a lost rotation response, so a mixed
binary deployment does not provide the new guarantee. Recommended order:

1. Apply `20260905224824_AddRefreshAttemptIdempotency`.
2. Drain and atomically replace all API instances.
3. Run refresh, replay and family-revoke smoke tests.
4. Release the updated client.
