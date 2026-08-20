# ADR 0001: Multi-Tenancy Strategy

- Status: Accepted
- Date: 2026-08-19
- Decision owners: Ayarla engineering

## Context

Ayarla combines a global marketplace with business-specific operational data. The
prototype uses one SQL Server schema per tenant and changes the EF Core model at
runtime with `IModelCacheKeyFactory`.

That approach creates a separate EF model for every schema, requires custom
provisioning, and does not provide a reliable migration path for existing tenant
schemas. It also makes it easy for application code to select a schema from an
untrusted route or request value.

The current development database contains no data that must be preserved, so the
data model can be rebuilt around an enforceable tenant boundary.

## Decision

Ayarla will use a shared-database, logically isolated multi-tenant model for its
standard plans.

### Data placement

- The `dbo` schema contains platform-level data such as users, tenants,
  businesses, branches, subscriptions, authentication sessions, and the global
  marketplace read model.
- The `ops` schema contains operational tables such as employees, services,
  schedules, appointments, attendance, queues, messages, and reviews.
- Every tenant-owned row in `ops` has a required `TenantId` column.
- Tenant-aware indexes and uniqueness constraints start with `TenantId` unless a
  documented query or invariant requires another order.

### Isolation rules

- Authenticated tenant operations derive `TenantId` from the trusted request
  context. They never accept the effective tenant boundary from a route, query
  string, or request body.
- Public marketplace endpoints may accept a public business identifier. The API
  resolves that identifier through the platform catalog before reading tenant
  data.
- EF Core global query filters provide the default application-level boundary.
- SQL Server Row-Level Security will be added as a defense-in-depth boundary once
  the shared operational model is established.
- Authorization policies verify both the caller's platform role and their tenant
  membership before an operation is executed.
- Cross-tenant administrative operations use explicit platform-admin use cases;
  they do not bypass filters inside ordinary tenant services.

### Enterprise isolation

Database-per-tenant may be introduced for enterprise customers that require
physical isolation. Application use cases remain storage-agnostic so the tenant
database can be selected by infrastructure without changing domain behavior.

Schema-per-tenant is not a supported deployment model after the transition.

## Migration strategy

1. [Complete] Introduce a trusted tenant context and authorization policies.
2. [Complete] Replace the prototype entities with platform and operational models.
3. [Complete] Remove dynamic schema selection and `TenantModelCacheKeyFactory`.
4. [Complete] Replace prototype migrations with a clean development baseline.
5. [Complete] Add real SQL Server integration tests for fail-closed tenant reads and
   concurrency-safe booking writes.
6. [Planned] Add SQL Server Row-Level Security and verify it independently from EF
   filters before production rollout.

The migration reset must not be used against an environment containing data that
has not been explicitly approved for deletion.

The first five transition steps were completed in Phase 2. Operational entities
now live in the shared `ops` schema, require `TenantId`, use tenant-aware foreign
keys, and deny filtered reads when no tenant context is present. Public booking
queries bypass filters only with explicit tenant predicates. Row-Level Security
remains a separate defense-in-depth milestone and is not implied by the current
EF Core boundary.

Phase 3 evaluated the Row-Level Security boundary against public marketplace
flows. Those flows resolve `BusinessId` to an internal tenant and can share pooled
SQL connections with authenticated tenant operations. RLS is therefore deferred
until a connection interceptor can set and reliably clear SQL Server
`SESSION_CONTEXT`, privileged cross-tenant paths have an explicit bypass model,
and dedicated integration tests prove that connection pooling cannot retain a
previous request's tenant. Until then, the enforced controls are fail-closed EF
filters for ordinary operational reads, explicit tenant predicates for public
flows, tenant-aware composite foreign keys, and real SQL Server isolation tests.

## Consequences

### Positive

- One deterministic migration history covers all standard tenants.
- EF Core uses one model instead of caching a model for every tenant schema.
- Tenant isolation can be tested consistently at application and database levels.
- Aggregate queries and operational maintenance are simpler.
- Enterprise database isolation remains possible without forcing it on every
  customer.

### Trade-offs

- Physical separation is not provided for standard plans.
- Every operational query and unique constraint must be tenant-aware.
- Row-Level Security requires reliable SQL session-context handling and dedicated
  integration tests.
- Platform reporting must use explicit, privileged paths for cross-tenant data.

## Rejected alternatives

### Schema per tenant

Rejected because EF Core does not directly support this migration model and the
prototype would require custom schema provisioning, version tracking, and model
cache management for every tenant.

### Database per tenant for all plans

Rejected as the default because provisioning, connection management, migrations,
backups, and cross-tenant marketplace reporting would add unnecessary operational
cost at the current stage.
