# Foundation Baseline

This document records the verified project state before the Phase 0 foundation
changes. It separates pre-existing failures from regressions introduced later in
the phase.

## Environment

- Date: 2026-08-28
- Operating system: Windows 11 Pro
- Baseline commit: `99c7ca1` (`main`)
- Working branch: `codex/step-01-foundation`
- .NET SDK: `10.0.400`
- SQL Server instance: `localhost\SQLEXPRESS` (`17.0.1000.7`)
- Local Node.js runtime: `24.19.0`
- pnpm: `11.19.0`

## Local database preparation

The Windows-authenticated `master` connection was used only to reach the local
SQL Server instance. The application connection targets a separate `Ayarla`
database so application objects are never installed into `master`.

`dotnet ef database update` created `Ayarla` and applied all 12 migrations. The
latest applied migration is
`20260825213646_AddAppointmentNoShowConcurrency`. The application connection is
stored in .NET user secrets and no connection secret was committed to the
repository.

## Backend baseline

| Check | Result |
| --- | --- |
| `dotnet restore Ayarla.slnx` | Passed for all 7 projects |
| Release build with `--warnaserror` | Passed, 0 warnings and 0 errors |
| Solution tests without SQL Server opt-in | 97 passed, 9 skipped |
| Infrastructure tests with local SQL Server | 36 passed, 0 skipped |

The 9 skipped tests are all guarded by `SqlServerFactAttribute` and cover:

- tenant-bound booking and locking;
- queue quota, ordering, and ownership;
- attendance QR replay and concurrency;
- tenant chat and idempotent messages;
- appointment reminders and retry behavior;
- automatic no-show processing;
- push token uniqueness and deactivation;
- spatial migration compatibility;
- spatial search, open-now filtering, and pagination.

All 9 ran successfully after setting `AYARLA_TEST_SQLSERVER` to the local
Windows-authenticated `master` connection. Each test created its own GUID-named
database and removed it in a `finally` block.

## Client baseline

`pnpm install --frozen-lockfile` completed successfully from the committed
lockfile.

| Check | Result |
| --- | --- |
| TypeScript (`pnpm typecheck`) | Passed |
| ESLint (`pnpm lint`) | Passed with 0 warnings |
| Jest (`pnpm test`) | 7 suites and 14 tests passed |
| Combined `pnpm verify` | Failed during `expo install --check` |

The combined verification did not reach typecheck, lint, or Jest because Expo
reported 16 packages outside its current SDK 57 compatibility set. This is a
pre-existing dependency alignment issue, not a source-code failure. The affected
packages are `@expo/ui`, `expo`, `expo-constants`, `expo-crypto`,
`expo-dev-client`, `expo-font`, `expo-linking`, `expo-location`,
`expo-notifications`, `expo-router`, `expo-secure-store`, `expo-splash-screen`,
`expo-system-ui`, `react-native`, `eslint-config-expo`, and `jest-expo`.

## Baseline conclusion

The backend and real SQL Server test baseline is green. Client source checks are
green individually; the only initial failure is Expo dependency compatibility.
Phase 0 changes must keep the backend/SQL checks green and make the combined
client verification green.

## Phase 0 completion verification

Phase 0 was re-verified on 2026-09-06 on `codex/step-01-foundation` after the
interrupted work was resumed.

| Check | Final result |
| --- | --- |
| SQL Server Express service | Running; `Ayarla` has all 12 migrations applied |
| Release build with `--warnaserror` | Passed, 0 warnings and 0 errors |
| Solution tests without SQL Server opt-in | 130 passed, 9 SQL tests skipped |
| Infrastructure tests with local SQL Server | 49 passed, 0 skipped |
| Frozen pnpm install and supply-chain policy | Passed |
| Expo compatibility, TypeScript, ESLint and Jest | Passed; 8 suites and 19 tests |
| NuGet vulnerability audit | No vulnerable direct or transitive packages |
| pnpm vulnerability audit | Only the documented build-time UUID exception remains |

The API now emits a single Problem Details contract with stable error codes for
400, 401, 403, 404, 409, 429, 500 and dependency failures. Responses include a
validated or generated correlation ID, internal exception details are hidden,
and the client can bind field validation errors to forms. Controller-level broad
exception catches were removed; the two remaining controller catches are scoped
to external HTTP provider failures.
