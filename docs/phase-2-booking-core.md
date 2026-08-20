# Phase 2: Business and Booking Core

## Scope

Phase 2 establishes the first complete business-to-customer booking path:

1. A customer account creates a business and receives a tenant-scoped
   `BusinessOwner` membership.
2. The owner links an existing Ayarla account as an employee.
3. The employee proposes a service duration and buffer.
4. The owner approves the service and price.
5. The owner defines dated working windows in the business's local time.
6. A customer discovers UTC slots and attempts a booking.
7. SQL Server serializes bookings for the employee and the API revalidates the
   selected slot inside the transaction.

Queue-based, quota-based and free-working-day behavior is outside this phase.

## Tenant and authorization boundary

Authenticated owner and employee operations derive their effective tenant from
the validated JWT. Their request contracts do not accept an effective tenant ID.
Employee, service, schedule and appointment rows all live in `ops` and have a
required `TenantId`. Same-tenant composite foreign keys prevent an operational
row from referencing another tenant's employee or service.

Public discovery and customer booking are cross-tenant marketplace use cases.
They accept a public business identifier, resolve its tenant through the global
business catalog, deliberately bypass the EF filter, and always add explicit
tenant and active-row predicates. A normal operational query without tenant
context returns no rows.

## Employee membership and services

The owner creates an employee profile with an e-mail address and title through
`POST /api/Employee`. The address must belong to an existing Ayarla user. The
profile and tenant-scoped `Employee` role are saved in the same unit of work, so
the user can authenticate through the existing Phase 1 login flow.

Service proposals use three states:

- `Pending`: proposed duration and buffer exist; approved values and price do not.
- `Approved`: approved duration, buffer and non-negative price exist.
- `Rejected`: approved values are cleared and a rejection reason exists.

These invariants are enforced both in the domain and by SQL check constraints.
Only active, approved services can produce slots or appointments.

## Schedule and time contract

`EmployeeSchedule` stores a `WorkDate` plus `StartsAt` and `EndsAt` local wall
times. A business stores a valid `TimeZoneId`, defaulting to `Europe/Istanbul`.
The availability engine converts each working window to UTC and rejects invalid
daylight-saving transitions. For an ambiguous local time it deterministically
chooses the earlier UTC instant.

Public slot responses contain `StartAtUtc` and `EndAtUtc` as `DateTimeOffset`.
Booking requests contain one `StartAt` value with an explicit offset. Appointment
start, service end and buffer end are persisted as UTC; the EF value converter
restores `DateTimeKind.Utc` after SQL Server materialization.

## Availability and concurrency

Slots advance in 15-minute steps. A candidate is available only when both the
service and its buffer fit inside one schedule window. The overlap rule is:

```text
candidate.start < existing.reservedUntil
AND candidate.reservedUntil > existing.start
```

`Pending` and `Approved` appointments block availability. Completed, canceled and
no-show appointments do not.

Booking starts a `ReadCommitted` transaction and increments the employee's
`BookingRevision` with `ExecuteUpdate`. SQL Server keeps the employee row update
lock until commit or rollback. A competing request for the same employee waits,
then reloads schedules and blocking appointments. Consequently it cannot commit
the same slot after the first request succeeds.

## Verification

The default suite covers domain availability rules, appointment transitions,
authorization metadata, tenant model constraints and migration metadata. The
opt-in SQL Server integration test additionally:

- applies every migration to a fresh database;
- proves two tenant contexts see only their own employees;
- proves a missing tenant context returns no operational rows;
- races two separate contexts for the same employee and slot;
- proves exactly one appointment is committed; and
- verifies UTC kind restoration after reading the appointment.

Set `AYARLA_TEST_SQLSERVER` to a SQL Server connection string targeting a server
where the test user can create databases. The test replaces the catalog with a
unique `Ayarla_Phase2_*` name and deletes that temporary database in `finally`.
