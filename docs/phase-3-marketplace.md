# Phase 3: Marketplace and Location Discovery

## Scope

Phase 3 completes the public path from finding a business to booking and
reviewing it:

1. A customer searches the global business catalog by text, category, area,
   distance, rating or current opening state.
2. The customer opens a public business detail containing opening hours,
   employees and approved services.
3. The client requests availability and books with the public `BusinessId`.
4. The API resolves that identifier to the internal tenant boundary and executes
   the existing concurrency-safe booking flow.
5. After a completed appointment, the customer submits a review with the same
   public identifier and the business rating summary is updated atomically.

Queue booking, payments, attendance, chat and notifications remain outside this
phase.

## Spatial catalog

`dbo.Businesses.Location` is a SQL Server `geography` value with SRID 4326 and an
`IX_Businesses_Location` spatial index. Application points follow the
NetTopologySuite coordinate order `(longitude, latitude)`. Public DTOs expose
those values as named longitude and latitude properties.

The `AddSpatialBusinessCatalog` migration:

- renames the legacy `AvarageRating` column to `AverageRating`;
- converts every Phase 2 latitude/longitude pair with
  `geography::Point(latitude, longitude, 4326)` before dropping the old columns;
- adds `ReviewCount`, rating and SRID constraints;
- adds the spatial and marketplace filter indexes; and
- creates the normalized weekly opening-hours table.

An opt-in real SQL Server upgrade test inserts a legacy Phase 2 business, applies
the spatial migration, and verifies that coordinates, rating and SRID survive.

## Discovery API

`GET /api/Discovery/businesses` accepts these query values:

| Parameter | Behavior |
| --- | --- |
| `search` | Matches business name, category or neighborhood. |
| `category`, `city`, `district` | Apply exact catalog filters. |
| `latitude`, `longitude` | Must be supplied together; enables distance projection. |
| `radiusKilometers` | Requires coordinates; defaults to 25 km and is capped at 100 km. |
| `openNow` | Evaluates the business's local opening hours; requires coordinates or a city filter. |
| `sort` | `Recommended`, `Distance`, `Rating` or `Name`; distance requires coordinates. |
| `page`, `pageSize` | One-based page; page size is capped at 50. |

With coordinates, `Recommended` orders by distance, then rating and name. Without
coordinates it orders by rating, review count and name. Every order has a stable
tie-break path before paging. The response includes total item/page counts,
distance in kilometers when available, and `IsOpenNow`.

`GET /api/Discovery/businesses/{businessId}` returns the full public address,
time zone, seven opening-hour entries, active employees and their active,
approved services. Internal `TenantId` values are not part of either public
contract.

## Opening hours

An authenticated business owner replaces the complete weekly schedule through
`PUT /api/business/opening-hours`. The request must contain each `DayOfWeek`
exactly once. A day is one of:

- closed, with no times;
- open 24 hours, with no times; or
- regular, with distinct opening and closing local wall times.

A closing time earlier than the opening time represents an overnight interval.
Opening is inclusive and closing is exclusive. “Open now” converts the current
UTC instant with the business's IANA `TimeZoneId`; an invalid zone or missing
schedule is treated as closed.

## Public-to-tenant boundary

Public and customer marketplace contracts use `BusinessId`, never `TenantId`:

- `GET /api/Appointment/available-slots?businessId=...`
- `POST /api/Appointment/book`
- `GET /api/Review/business/{businessId}`
- `POST /api/Review`

The API first resolves an active business in `dbo`, then applies the resolved
tenant to employee, service, schedule, appointment and review queries. Public
detail reads that bypass global filters include explicit tenant and active-row
predicates. A service or employee belonging to another business is rejected even
when its identifier is otherwise valid.

Reviews require a completed appointment belonging to the caller and resolved
tenant. The business row is locked before inserting the review; review creation
and recalculation of `AverageRating` and `ReviewCount` commit in one transaction.
If the caller has an active owner or employee membership in that same tenant,
the review is rejected and the attempt is recorded with a fixed audit code and
summary that omit the user-supplied comment. A privileged membership in another
tenant does not block a genuine customer review.

Anonymous discovery, availability and review-list endpoints use the discovery
rate-limit policy. Owner schedule updates and customer writes retain their
authorization policies.

## Isolation and RLS evaluation

SQL Server Row-Level Security remains planned as defense in depth, not as an
implicit property of the current model. It will be introduced only with a
request-scoped `SESSION_CONTEXT` interceptor, an explicit privileged bypass, and
pooling tests that prove the tenant value is always cleared. The current enforced
boundary consists of trusted JWT tenant context, fail-closed EF query filters,
explicit public-flow tenant predicates, composite same-tenant foreign keys and
real SQL Server isolation tests. The rationale is recorded in
[ADR 0001](architecture/adr/0001-multi-tenancy-strategy.md).

## Verification

Run the regular suite with:

```bash
dotnet build Ayarla.slnx --configuration Release --no-restore --warnaserror
dotnet test Ayarla.slnx --configuration Release --no-build --no-restore
```

For migration, spatial-index, search, cross-tenant and concurrent-booking checks,
provide a SQL Server login that can create temporary databases:

```bash
AYARLA_TEST_SQLSERVER="Server=localhost,1433;Database=master;User Id=sa;Password=<password>;TrustServerCertificate=True" \
dotnet test tests/Ayarla.Infrastructure.Tests/Ayarla.Infrastructure.Tests.csproj \
  --configuration Release \
  --filter SqlServer
```

Each test replaces the catalog with a unique temporary database name and deletes
that database in `finally`. Without the environment variable, SQL Server tests
are skipped.
