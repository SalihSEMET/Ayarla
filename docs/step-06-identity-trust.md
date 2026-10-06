# Step 6 — Identity, business trust and moderation

Started 2026-10-06 on `codex/step-06-identity-business-trust` from `f1d36ac`.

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

## Decision still awaiting the user

Production email provider/domain/secrets: requested asynchronously. No provider account will be created and no real email sent without configuration/authorization. The development sink must not be usable in production.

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

### Actual blocker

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

Status: **step 6 incomplete; checkpoint on its own branch, main intentionally unchanged**. User direction is needed for the Windows execution-policy boundary and the email decision. Step 7 is not authorized.
