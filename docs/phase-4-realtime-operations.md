# Phase 4: Realtime Operations

## Scope

Phase 4 adds three operational capabilities to the Phase 3 marketplace and
booking path:

1. rotating, signed QR attendance with tenant-bound check-in and check-out;
2. persistent customer-to-business chat over SignalR with REST fallbacks; and
3. durable one-day and two-hour appointment reminders scheduled by Hangfire.

Attendance records, conversations, messages and reminder outbox rows live in the
shared `ops` schema and carry a required `TenantId`. The public contracts never
accept an effective tenant identifier.

## QR attendance

The attendance display can connect to `/hubs/attendance-qr` with a
`BusinessOwner` access token. The server sends a `QrCodeRefreshed` event
immediately and at each UTC 30-second boundary. `GET /api/attendance/qr` provides
an authenticated HTTP fallback.

Each token contains a version, public business identifier, UTC time-step and
random token identifier. The complete payload is signed with HMAC-SHA256 using a
dedicated secret. Validation uses a constant-time signature comparison. The
default token lifetime is 45 seconds, which provides a 15-second overlap between
correctly aligned rotations without allowing long-lived screenshots.

The employee sends only the displayed token to `POST /api/attendance/scan`. The
API derives the employee and tenant from the authenticated identity, validates
that the token's business belongs to that tenant, then updates the employee's
attendance revision inside a SQL transaction. This row update serializes
concurrent scans.

`ops.AttendanceScans` has a unique `(TenantId, EmployeeId, TokenId)` index, so a
token may be used once by each employee while remaining usable by all employees
who see the shared display. `ops.AttendanceShifts` has a filtered unique index
that allows one open shift per employee. A scan starts a shift when none is open
and closes the existing shift otherwise.

Attendance endpoints:

- `GET /api/attendance/qr` — current owner-display token;
- `POST /api/attendance/scan` — employee check-in or check-out;
- `GET /api/attendance/me/shifts?date=YYYY-MM-DD` — employee history; and
- `GET /api/attendance/shifts?date=YYYY-MM-DD` — owner tenant report.

Date filters use the business's IANA time zone and return UTC timestamps.

## Realtime chat

A customer starts or retrieves the single conversation for a business through
`POST /api/chat/conversations` with a public `BusinessId`. The server resolves
the business to its internal tenant. Conversation and message DTOs never expose
`TenantId`.

REST fallbacks are available at:

- `GET /api/chat/conversations`;
- `GET /api/chat/conversations/{conversationId}/messages` with `beforeUtc` and a
  page size of 1–100; and
- `POST /api/chat/conversations/{conversationId}/messages`.

Realtime clients connect to `/hubs/chat`, call `JoinConversation`, and receive
`MessageReceived`. A send request contains a caller-generated `ClientMessageId`.
The unique `(TenantId, ConversationId, ClientMessageId)` index makes retries
idempotent. A repeated send receives `MessageAcknowledged` and does not broadcast
a duplicate message.

The hub does not trust group membership alone. `JoinConversation`, history reads
and every message send reload current authorization data. The customer must own
the conversation; owners and employees must have an active membership in the
conversation's tenant. Cross-customer and cross-tenant reads are rejected.

## SignalR authentication

All hubs require JWT authentication. Browser SignalR transports may provide the
bearer value through `access_token`; the server accepts that query value only for
paths below `/hubs`. Connections close when the token expires. SignalR user
routing uses the unique JWT `sub` claim.

Hub principals remain cached for a connection lifetime, so chat methods also
check current database memberships. The attendance display has no caller methods
after connection and receives only short-lived tokens for its own tenant.

## Durable appointment reminders

Booking creates reminder outbox rows in the same database transaction as the
appointment when the one-day or two-hour due instant is still in the future. A
failed Hangfire scheduling call therefore cannot remove the durable intent. The
`appointment-reminder-reconciliation` recurring job runs every five minutes and
schedules rows that do not yet have a Hangfire job identifier. Intents remain
unscheduled while the appointment is `Pending`; approval opens the scheduling
gate, and delivery occurs only while the appointment remains active and
`Approved`.

Hangfire 1.8 uses the same SQL Server database under the separate `jobs` schema.
The processing server is registered as a hosted service. `/ops/jobs` exposes the
dashboard only to the `SuperAdmin` policy and also applies a Hangfire dashboard
authorization filter.

Reminder delivery states are:

- `Pending` — durable intent exists;
- `Processing` — a dispatcher holds the current processing lease;
- `Delivered` — the provider accepted the idempotent notification;
- `Failed` — the provider failed and Hangfire can retry; and
- `Suppressed` — the appointment is no longer both active and `Approved`, or the
  business is no longer active.

`rowversion` protects concurrent state changes. The reminder identifier is also
the provider idempotency key. Duplicate Hangfire executions return after a
delivered or suppressed state; stale processing leases may be retried.

The current `IReminderNotificationGateway` implementation publishes
`AppointmentReminderReceived` through `/hubs/notifications`. Customers can
recover reminder state after reconnecting with
`GET /api/notifications/appointment-reminders`. A production SMS, APNs or FCM
adapter can implement the same interface and must honor the supplied idempotency
key. No provider credential or vendor-specific endpoint is committed to source.

## Configuration

The QR signing key must be independent from the JWT signing key:

```bash
dotnet user-secrets set --project Ayarla.WebAPI \
  "AttendanceQr:SigningKey" \
  "<a-separate-random-secret-of-at-least-32-bytes>"
```

Tracked configuration contains only non-secret QR timing values. Production uses
`AttendanceQr__SigningKey` through its secret manager. The SQL login needs
permission to create or update Hangfire's `jobs` schema. A dedicated least-
privilege Hangfire login can be introduced when application and job connections
are separated operationally.

## Verification

The normal suite covers domain state machines, HMAC tamper/expiry handling,
authorization metadata and model constraints:

```bash
dotnet build Ayarla.slnx --configuration Release --no-restore --warnaserror
dotnet test Ayarla.slnx --configuration Release --no-build --no-restore
```

The opt-in SQL Server suite additionally:

- races the same employee and QR token and commits one scan;
- rejects token replay and another business's token;
- proves customer, employee, owner and tenant chat boundaries;
- proves message retry idempotency;
- creates reminder intents with the winning concurrent booking;
- proves pending intents are neither scheduled nor delivered and approval opens
  the scheduling gate;
- reconciles missing background-job identifiers;
- records provider failure and succeeds on retry without duplicate delivery;
- suppresses undelivered reminders after rejection, expiry, cancellation or
  no-show; and
- applies the complete migration chain to isolated temporary databases.

```bash
AYARLA_TEST_SQLSERVER="Server=localhost,1433;Database=master;User Id=sa;Password=<password>;TrustServerCertificate=True" \
dotnet test tests/Ayarla.Infrastructure.Tests/Ayarla.Infrastructure.Tests.csproj \
  --configuration Release \
  --filter SqlServer
```

Each test database is deleted in `finally`. Without the environment variable,
these SQL Server tests are skipped.
