# Step 6 — Identity, business trust and moderation

Started 2026-10-06 on `codex/step-06-identity-business-trust` from `f1d36ac`.

Current status: **step 6 development and closing review completed on 2026-10-06**.
The last section supersedes the historical incomplete/stopped checkpoints below.
Local behavioral validation remains deferred; step 7 requires new permission.

After completion, the user requested temporary password-only business owner
access for development. Mandatory owner email/MFA setup is disabled only in
Development; configured MFA, admin assurance and publication checks remain.
See the [temporary owner access record](development-owner-access.md) for the
configuration, rollback and validation boundaries.

## Working agreement

- Local behavioral tests, HTTP scenarios and UI/device checks are deferred at the user's request.
- Compilation, type checking and lint are permitted. Automatic GitHub CI remains enabled.
- Use English conventional commits for meaningful slices. Merge/push main only when this step is complete, then stop for permission before step 7.
- Do not send real account details, credentials or location data to external services during development.

## Implementation slices

1. Provider-neutral email delivery, protected durable outbox, development-only sink and recovery tokens.
2. Email verification, password recovery/change, session management, account lockout and privileged MFA.
3. Employee invitations with explicit consent and atomic membership creation.
4. Application-bound, single-use location proof and an approval gate for business publication.
5. Admin decisions, reports, blocks and appeals with actor/reason audit records.
6. Static checks, schema migration, recovery notes and main delivery.

## Email provider decision

The user selected a dedicated personal Gmail account and generated an application password. Local Development email configuration is now saved in User Secrets, outside the repository; no credential or actual sender address is included in this document. Gmail SMTP delivery is implemented but remains explicitly paused. Rotate the application password whenever exposed and before production use. No real email was sent. The development sink remains forbidden in production. See [setup and operation](account-email-setup.md).

## Security references

- [OWASP password recovery](https://cheatsheetseries.owasp.org/cheatsheets/Forgot_Password_Cheat_Sheet.html)
- [OWASP authentication](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html)
- [Otp.NET implementation](https://github.com/kspearrin/Otp.NET)

## 2026-10-06 checkpoint — account security foundation, not a completed step

Implemented source code:

- Account verification/reset tokens: 256-bit random values, only SHA-256 hashes persisted, expiration, purpose and account security revision binding; user-row lock serializes consumption.
- Protected account email outbox, bounded leases/retries, expiration and removal of delivered link payloads; a Development-only local sink writes to ignored `Ayarla.WebAPI/App_Data/mail/`.
- Forgot/reset/change-password and email verification endpoints/screens. Recovery requests have a uniform message, a minimum response duration and a per-account resend cooldown.
- Five failed credential/MFA attempts lock the account for 15 minutes. Existing users retain their passwords; no personal data was sent externally.
- MFA via Otp.NET 1.4.1 TOTP, protected setup secrets, 10-minute enrollment, persisted one-time time windows and hashed single-use recovery codes.
- Account security screen, current/other device session families, selected/all-device sign-out, security-revision JWT checks and durable revoked-family tombstones.
- Tenant switching carries the current device family and MFA assurance. Owner/admin policies now require verified email + MFA. Pre-change access JWTs must be refreshed to acquire the new family/revision claims.
- Architecture regression specifications for the new assurance and anonymous recovery boundary were added/updated, but not executed locally.

### Original blocker (resolved in the later checkpoint below)

`dotnet ef migrations add AddAccountSecurityLifecycle --project Ayarla.Infrastructure --startup-project Ayarla.WebAPI` fails with `0x800711C7`: Windows Application Control blocks loading the newly built `Ayarla.Domain.dll`.

- The same failure persists with sandbox escalation.
- CodeIntegrity event **3077**, policy `{0283ac0f-fff1-49ae-ada1-8a933130cad6}`, confirms the signing/reputation policy block.
- Read-only registry inspection reports `VerifiedAndReputablePolicyState = 1` (enforcement).
- The DLL has no `Zone.Identifier` stream; `Unblock-File` is not the appropriate remedy.
- `CiTool -lp -json` policy listing returns access denied. No registry, policy, Defender, Smart App Control or certificate setting was changed.
- **No account-security migration was generated/applied. The snapshot and local DB remain at step 5. Do not start this branch's server or merge it into main until schema generation/application is resolved.** Existing SQL CI scenarios using migrations will also require that missing migration.
- Production currently fails closed because only the Development email transport has been implemented. Provider choice/registration remains pending; this is not a production-ready email integration.

Reference: [Microsoft Smart App Control](https://learn.microsoft.com/en-us/windows/apps/develop/smart-app-control/overview), [trusted code signing](https://learn.microsoft.com/en-us/windows/apps/develop/smart-app-control/code-signing-for-smart-app-control).

### Resume checklist

1. Discuss the Windows execution-policy block with the user. Use an approved development environment or trusted-signing approach; do not disable device protection or install certificates without explicit informed authorization.
2. Generate/review the account-security migration and model snapshot, then apply the approved migration to the real Ayarla development DB (not a test run).
3. Add SQL regression specifications for token consumption races, password reset/revoke/refresh races, lockout and MFA enrollment/replay/recovery. Defer local execution.
4. Complete provider decision, production email transport and bounce/rate-limit operation details; production keys stay in secret configuration, never committed.
5. Continue **6.3 employee invitation consent**, **6.4 location-proof replay/application binding + business review status/publication gate**, and **6.5 moderation/report/block/appeal/admin UI + actor/reason audit**. These are not implemented in this checkpoint.
6. Review all code, run permitted static checks only, record deferred tests, then merge/push main and verify remote commit. Stop for step 7 permission.

### Checks performed

- `dotnet build Ayarla.slnx --no-restore -warnaserror`: successful, 0 warnings/errors.
- `pnpm --dir apps/ayarla-client typecheck`: successful.
- `pnpm --dir apps/ayarla-client lint`: successful (required normal pnpm junction access via escalation).
- `git diff --check`: successful.
- No local dotnet/Jest tests, HTTP/UI scenarios, test DBs or real emails were run. Servers stayed off. CI result is not claimed.

Status at this original checkpoint: **step 6 incomplete; checkpoint on its own branch, main intentionally unchanged**. Windows/provider decisions were pending at that time. Step 7 is not authorized.

## 2026-10-06 continuation — Windows boundary resolved, Gmail prepared

The user independently turned Smart App Control off after the security tradeoff was discussed. A read-only registry check now reports `VerifiedAndReputablePolicyState = 0`, and `dotnet ef dbcontext info` loads the new assembly successfully. No agent command changed Windows protection, execution policy or certificates.

### Delivered development slices

- MailKit **4.18.1**, pinned Gmail SMTP host/port, mandatory STARTTLS, default certificate checks, one recipient and authenticated From account. Recovery links use startup-validated client URL configuration.
- Explicit `DeliveryEnabled=false` default and paused local setup. Credentials alone never enable delivery. Production rejects the Development sink and requires valid explicit Gmail configuration.
- Shared SQL row locking plus a rolling minute/24-hour attempt ledger bound sends across workers/restarts. Default budget is 5/minute and 400/24 hours; deferral consumes no attempts. Authentication/quota rejection adds durable provider-wide backoff. Raw SMTP responses, links, recipients and credentials are not logged or persisted as error details.
- A separate retention job expires protected recovery payloads even while delivery is paused, while leaving live delivery leases alone. Attempt metadata is retained for 48 hours. SMTP acceptance is not an inbox-delivery guarantee; ambiguous failures can produce duplicate messages. Manual Gmail bounce monitoring and future provider/webhook work are documented, not claimed as automated suppression.
- `tools/configure-gmail.ps1` uses hidden password entry and JSON stdin for .NET User Secrets. No password argument/history/temp-file write, secret logging, SMTP check, server start or delivery activation. It preserves unrelated configuration. User Secrets are outside Git but **not encrypted at rest**; use a hosting secret store in production.
- Email configuration, paused-delivery, rolling-budget and safe-rejection regression specifications were added and **not executed locally**.

### Schema delivery

- Generated/reviewed migration **`20261006083925_AddAccountSecurityLifecycle`** and the model snapshot. The forward SQL only adds security columns/tables/indexes and a fixed delivery-state seed; it does not delete existing user/application records. Existing users are not silently marked email-verified or MFA-enabled. Legacy access JWTs need refresh/re-login for family/revision claims.
- Before applying it, SQL Server successfully made a `COPY_ONLY`, checksum backup in its default backup directory: **`Ayarla_before_account_security_20261006_98958a49.bak`**. Restore/recovery testing is deferred, not claimed.
- Applied this exact migration to **`Ayarla` on `localhost\SQLEXPRESS`**, not a test DB. Read-only schema checks confirmed the migration record, six new tables and exactly one expected delivery-state seed.
- `dotnet ef migrations has-pending-model-changes`: no pending model changes. The old migration/DLL blocker no longer applies to this checkpoint.

### Remaining work / resume instructions

1. Local Gmail setup is complete (see the later configuration checkpoint below). Do not ask for the password again or print/list secrets. Delivery must stay paused during the current no-local-tests phase. Production secret rotation and live delivery remain separate decisions.
2. Add the remaining SQL account-security regression specifications (one-use token races, reset/revoke/refresh races, lockout and MFA replay/recovery), without local execution.
3. Continue **6.3 consent-based employee invitations**, **6.4 application-bound single-use location proof + business publication review gate**, and **6.5 moderation/admin decisions/report/block/appeal/audit UI**. These have not been implemented. The existing step-6 authorization covers these slices; step 7 still needs separate permission.
4. Keep working on `codex/step-06-identity-business-trust`, use English conventional commits, perform permitted compilation/type/lint/source checks only. All local behavioral tests and actual SMTP checks are deferred. Do not start API/client unless the user asks.
5. Only after the entire step is implemented and reviewed, merge/push **main**, verify the remote SHA and stop. This checkpoint must not be presented as a completed step 6. Automatic CI stays enabled; no CI result is claimed.

Checks for this continuation: solution compilation with warnings-as-errors (0 warnings/errors), static PowerShell AST parsing without running the setup helper, migration SQL/source/snapshot review and Git whitespace check. No local dotnet/Jest tests, test DB, HTTP/UI scenario, SMTP connection, real email or server start was performed. No client code changed in this slice.

Current status: **step 6 incomplete; Windows blocker resolved, account schema applied and paused Gmail transport prepared; main intentionally unchanged**.

## 2026-10-06 local Gmail configuration checkpoint

After the user explicitly requested local configuration, the existing setup helper ran with hidden password input. It saved only the six account-email settings through .NET User Secrets, preserving unrelated application settings. No password was placed in command-line arguments, repository files or process output. The sender account and password must not be copied into this document or future commits.

A read-only local configuration check returned only booleans: Gmail provider, selected sender, 16-character application-password presence and local client URL are configured; **delivery is disabled**. This verifies saved configuration only, not Google authentication or email delivery. No SMTP connection, real email, local test, server start, execution-policy change or certificate change was performed. Remember that Development User Secrets are not encrypted at rest.

The user was advised to revoke/replace an exposed application password; do not claim that rotation has happened. Local configuration is no longer a pending setup task. Continue the remaining consent/invitation, business trust and moderation slices under the existing step-6 authorization. Keep main unchanged until the full step is complete, and continue to defer local behavioral tests.

## 2026-10-06 continuation — trust features implemented, user-requested stop

The later continuation implemented consent-based employee invitations, application/email-bound
single-use location proofs, independent business approval/publication gates, reports/blocks/appeals,
audited admin sanctions and corresponding client screens. The final security slice also aligned
moderation transaction lock ordering and added database-backed live-session checks for SignalR
calls and sensitive outgoing notifications/QR broadcasts. See local commits `dbb96c3` and `15502ee`.

Migration `20261006092948_AddBusinessTrustAndModeration` was reviewed and successfully applied
to the real local Ayarla development DB after a separate COPY_ONLY checksum backup:
`Ayarla_before_business_trust_20261006_7bf849c3.bak`. Legacy businesses retain their records but
now require independent manual review; migration writes an explicit system audit event.

Compilation, TypeScript, lint and EF pending-model checks passed. New regression specifications
were compiled but not executed. No SMTP connection, real email, HTTP/UI/device scenario, test DB
or server start occurred. Automatic CI results have not been observed.

**The user then requested that development stop and a recovery document be saved. Step 6 is
not yet closed or merged/pushed to main.** The final read-only schema metadata check, source
review, completion documentation and main delivery remain. Current authoritative recovery
instructions are in [step-06-resume.md](step-06-resume.md); resume only when the user returns
and authorizes continuation. Do not start step 7 or enable Gmail delivery.

## 2026-10-06 completion — identity, consent and trust development

The user returned and explicitly authorized completing step 6 and delivering it to main.
All implementation slices above are now developed. Meaningful English commits remain on
`codex/step-06-identity-business-trust`; main delivery is the final Git operation of this
closing turn. Check the assistant's delivery message and remote main SHA for its actual outcome.

### Final review corrections

- Reload tracked business, invitation and moderation state after locking, including the new
  SQL rowversions. Pretracked rows must not silently overwrite a concurrent decision or fail
  with a stale rowversion generated by the locking UPDATE itself.
- Admin/operational actor checks run against current active, non-suspended account state
  inside the ordered transaction locks; suspended recipients cannot receive renewed invitations.
- Business registration persists its initial session inside the same transaction as the
  application and consumed proof, before commit. It no longer writes a session through an
  already-completed transaction or commits a registration without a session response.
- Relevant regression specifications were extended, compiled and **not executed locally**.
  Final correction commit: `fc4cd10`.

### Completed development scope

- Provider-neutral protected email outbox, Development sink, paused Gmail SMTP transport,
  safe templates, durable retries/budgets, retention and documented manual bounce operation.
- Email verification, password recovery/change, account lockout, session-family controls,
  security-revision enforcement, privileged TOTP MFA and one-use recovery codes.
- Recipient-bound expiring invitations; explicit accept/reject; atomic membership/profile
  creation; renew/cancel and audit. No direct employee provisioning without consent.
- Application/email-bound location proof, unique nonce/hash consumption and independent
  business review status. GPS remains a separate location/proximity signal, not identity proof.
- Business decisions/appeals, reports for users/reviews/messages, symmetric user blocks,
  reasoned sanctions and authorized appeals, hidden-content rating exclusion and audit.
- Account/owner/admin trust UI, current-session scoped queries and no plaintext invitation
  token in query-cache keys. Suspended users retain credential recovery and sanction appeal.
- SignalR invocation guards and current-authorized outgoing recipients for sensitive
  notification/reminder/QR content; chat group broadcasts carry only invalidation IDs.

Trust audit entries are append-only through the application persistence guard; this is not
a claim of immutable database storage against a DBA. Evidence is not physically deleted.
Existing appointments, queues and conversation history are preserved; suspension does not
silently cancel existing bookings. Previously received client content cannot be recalled.
Single-process live-connection/presence registries are not a multi-instance backplane.

### Final local schema and static evidence

- Read-only SQL checks confirmed both security/trust migrations, all four new trust tables,
  active/trusted check constraints, restrictive FK relationships, rowversion columns and
  unique application/nonce/hash, pending-invitation, report and block indexes.
- `dbo.Businesses.VerificationStatus` defaults to **1 / PendingVerification**. The one
  existing local business remains present and pending, with one explicit legacy-review system
  audit event. `ops.Reviews` and `ops.ChatMessages` have non-null moderation-hidden flags.
- No new migration was necessary for the final service fixes. EF reports no pending model changes.
- Final solution compilation with warnings-as-errors: successful, **0 warnings / 0 errors**.
  Client TypeScript and lint: successful. Git whitespace checks: successful.
- Previously recorded COPY_ONLY checksum backups are retained. Restore/recovery exercises
  remain deferred. No personal rows, emails or location data were exported during checks.
- **No local tests, test DBs, HTTP/UI/device scenarios, SMTP connections, real emails or
  server starts were performed.** Added specifications are for automatic CI / the later
  user-authorized test phase. Automatic CI remains enabled; no passing CI result is claimed.

### Handoff boundaries

Gmail delivery stays **disabled**. Production secret rotation, protected persistent key-ring,
hosting secrets, independent review operating procedure and live email validation remain
deployment/acceptance gates, not verified production outcomes. Request fresh verification
links after separately authorizing delivery; paused links still expire. Do not auto-approve
the legacy business to make development results look public.

Stop after completing the non-force branch/main delivery and verifying remote SHA. Next is
**step 7 — public beta infrastructure and privacy gate**, only when the user authorizes it.
The updated [resume note](step-06-resume.md) is authoritative for future sessions.
