# Phase 6: Free Operations and Trust

## Scope

Phase 6 completes the first free operating model. Every business receives the
same feature set; subscriptions, payments, commissions and publishing work are
outside this phase. The implementation is split into the following ordered
milestones.

### 6.1 Free platform model

Subscription plan fields and the `SubscriptionPlan` enum were removed from the
domain, database, API and client. Platform administration now reports real
business activity without assigning a commercial tier. The migration removes
the obsolete columns so application behavior has one source of truth.

### 6.2 Service quotas and customer waitlists

An approved employee service can expose a queue policy with either one daily
quota or separate morning and afternoon quotas. Customers can inspect remaining
capacity, join once, see their queue number and estimated wait, list their own
entries and cancel while waiting. SQL Server locking and unique constraints
protect quota admission and duplicate entry rules under concurrency.

The primary routes are:

- `GET /api/queue/availability`
- `PUT /api/queue/policy`
- `GET /api/queue/policy/{employeeServiceId}`
- `DELETE /api/queue/policy/{employeeServiceId}`
- `POST /api/queue/entries`
- `GET /api/queue/entries/mine`
- `PUT /api/queue/entries/{queueEntryId}/cancel`

### 6.3 Call-next service workflow

Queue staff can view tenant-scoped entries, call the next waiting customer and
move the called entry through service start and completion. State transitions
are explicit and invalid repetitions are rejected. Owners can operate across
their tenant while employees are restricted to their own approved services.

The staff routes are:

- `GET /api/queue/staff/entries`
- `POST /api/queue/staff/services/{employeeServiceId}/call-next`
- `PUT /api/queue/staff/entries/{queueEntryId}/start`
- `PUT /api/queue/staff/entries/{queueEntryId}/complete`

### 6.4 Android push delivery

Authenticated native clients register an Expo push token together with a
stable installation identifier. Tokens are unique, can be revoked during
sign-out and are deactivated when Expo reports `DeviceNotRegistered`.
Appointment reminders and queue calls use a composite gateway: durable in-app
delivery remains available even when best-effort remote push fails.

The device routes are:

- `POST /api/push-devices`
- `DELETE /api/push-devices/{deviceInstallationId}`

The Android notification channel uses the operating system default sound; no
nonexistent custom sound is declared in the native bundle.

### 6.5 Automatic no-show processing

Hangfire runs `appointment-no-show-automation` every five minutes. Approved
appointments that remain unresolved after their service end plus the configurable
15-minute grace period transition to `NoShow` in bounded batches. The process is idempotent,
uses `rowversion` concurrency protection, suppresses undelivered reminders and
emits the corresponding customer notification.
Only `Approved` rows are candidates; `CheckedIn` and `InProgress` appointments
are excluded from automatic no-show processing.

Configuration lives under `NoShowAutomation`:

```json
{
  "GracePeriodMinutes": 15,
  "BatchSize": 100
}
```

### 6.6 Tenant and role hardening

Business owner, employee and queue-staff policies now require both an allowed
role and a syntactically valid non-empty `tenant_id` claim. Customer and
platform-admin policies keep their platform scope. Automated tests cover policy
metadata, selected-tenant sessions, wrong-role access and cross-tenant queue
operations against SQL Server.

### 6.7 Verified business addresses

Business registration uses searchable, cascading province, district and
neighborhood selectors. The hierarchy comes from TurkiyeAPI and is validated
again on the server. When the user submits the form, the client requests
foreground location permission and reads one high-accuracy device position.

The verification service then:

1. rejects invalid coordinates, locations outside Turkey and device accuracy
   worse than the configured limit;
2. resolves the selected administrative hierarchy;
3. geocodes the complete address through Nominatim;
4. compares the device and address positions with the Haversine distance; and
5. returns a protected, address-bound token that expires after ten minutes.

Business creation accepts that token and the selected address identifiers. It
does not accept client-supplied latitude, longitude, city names or time zone.
The verified coordinates and `Europe/Istanbul` time zone are written only by
the server. Changing any address field after verification invalidates the
token. Coordinates and time zone are never rendered in the registration UI.

The public, identity-rate-limited routes are:

- `GET /api/locations/provinces`
- `GET /api/locations/provinces/{provinceId}/districts`
- `GET /api/locations/districts/{districtId}/neighborhoods`
- `POST /api/locations/verify-business`

Provider safeguards include a 24-hour administrative-list cache, a 30-day
geocode cache, a descriptive application user agent, OpenStreetMap attribution
and a process-wide Nominatim rate of at most one request per second. Provider
failure produces a safe `503` response and never bypasses location verification.

## Verification

Run backend gates from the repository root:

```bash
dotnet build Ayarla.slnx --configuration Release --no-restore --warnaserror -m:1
dotnet test Ayarla.slnx --configuration Release --no-build --no-restore
```

Run client gates from `apps/ayarla-client`:

```bash
npm run verify
npm run export:web
```

Provider clients and location-token behavior are covered with deterministic
HTTP fakes and fixed time/location data. SQL Server integration tests remain
the source of truth for quota locking, queue state transitions, push-token
isolation, no-show concurrency and tenant boundaries.

Real Nominatim acceptance testing must use an explicitly approved, non-sensitive
test address and coordinates. It is intentionally not performed with a user's
precise location as part of automated verification.
