# Account email — Gmail setup and operation

Gmail is the selected first provider for Ayarla account verification, password recovery and account-security notifications. The protected outbox stays provider-neutral. A future transactional provider can replace the transport without changing token storage or the client.

Current local acceptance record: [2026-10-08 delivery investigation and tests](account-email-delivery-fix-2026-10-08.md). This prompt alone authorized live SMTP tests; it does not grant permission for future agent-run emails.

## Local configuration (no mail sent)

Create a dedicated Gmail account, enable two-step verification and generate an application password named `Ayarla SMTP`. Never share the account password, application password, recovery codes or contents of User Secrets in chat, tickets, screenshots or Git. Revoke any application password previously shared in chat before enabling this integration.

In your own PowerShell terminal, run the saved helper from the repository directory:

```powershell
.\tools\configure-gmail.ps1 -SenderAddress 'your-project-account@gmail.com'
```

The helper asks for the application password with hidden input. It passes only the email settings through the secret-manager process's standard input, preserves unrelated secrets and, without opt-in flags, leaves `AccountEmail:DeliveryEnabled=false`. It does not start the application or make any SMTP connection. The sender address is also local configuration, not a hardcoded repository value. Spaces between Google's password groups are removed. Do not use `dotnet user-secrets list` in a shared/logged terminal; that prints all credentials.

## Enable the user-authorized live workflow safely

After revoking the old Google application password and creating a replacement, run this in your own local terminal:

```powershell
.\tools\configure-gmail.ps1 -SenderAddress 'your-project-account@gmail.com' -ApplicationPasswordRotated -EnableDelivery
```

Type the NEW application password into the hidden prompt; never send it through chat. The explicit flags save both `DeliveryEnabled=true` and `Gmail:ApplicationPasswordRotationAcknowledged=true` for the next Development API start. The acknowledgement is the operator's statement, **not a Google password-revocation check**. The helper makes no SMTP connection, sends no email, and does not start a server. Starting the API afterward will allow its worker to send valid pending messages, including earlier still-valid account notifications/invitations. Expired messages are discarded, not resent. Re-run the helper without `-EnableDelivery` to pause delivery again. Do not use the old `AccountEmail__DeliveryEnabled=false` startup override when deliberately running the newly enabled workflow.

Live Gmail startup fails closed if password-rotation acknowledgement is absent. This protects this project's known exposed-credential handoff; it is not proof that credentials are safe or that Google will authenticate them. Live delivery/inbox acceptance remains unverified until a separately authorized SMTP/manual acceptance check.

### Diagnose a save/profile mismatch without sharing credentials

The setup helper now reads this profile's API secret store after `dotnet user-secrets set` and compares all eight saved email settings in memory before reporting success. The secret is never printed. A zero subprocess exit code alone no longer counts as a verified save. The subprocess runs in the API project directory, and the store path follows .NET's environment-first profile resolution.

If the reported result and the API's settings disagree, run this **in the same PowerShell window that performed setup**:

```powershell
& 'C:\Users\semet\Software\Ayarla\tools\configure-gmail.ps1' -CheckOnly
```

This mode takes no password, changes no settings and makes no SMTP/server connection. Its output contains only the secret-store path, dotnet executable path, boolean Gmail configuration statuses and the non-secret SMTP port. Do not send `secrets.json`, `dotnet user-secrets list`, a password or screenshots of other terminal contents. Compare the safe status output to the API process's profile before deciding whether setup must be repeated; an unexplained mismatch must not silently enable an older saved password.

## Account user journeys

- New customer and new-owner registration stage a 24-hour, single-use verification link and protected outbox message alongside the account/session save. Existing accounts are not marked verified automatically. Existing users can request a verification message from **Hesap güvenliği**. The link opens a confirmation screen; fetching it never consumes it automatically (mail scanners must not verify an account).
- **Şifremi unuttum** requests a six-digit cryptographic code. Enter the code on the same screen that requested it; the challenge ID is kept only in that screen's memory. The code expires after 10 minutes, has five persisted failed attempts, and a 120-second per-account resend cooldown. SMTP budgets/backoff are independent. A new request after the cooldown invalidates the previous code and reset-only grant.
- Every response carries a fresh, randomized Data Protection alias of an internal UUID; real and dummy IDs have equal-size protected payloads. Raw IDs and repeated ciphertexts must not reveal that an email has an account. Within the cooldown, a still-valid challenge is rewrapped without sending another mail or resetting its attempts, so reloading/re-requesting can still use the existing emailed code. Unknown, consumed, ineligible or expired challenges use dummy aliases and the same generic response. Early/repeated requests do not promise another email; after expiry/consumption wait for the resend window and request a fresh code.
- A valid code is exchanged once, under a user SQL lock, for a 256-bit, 10-minute reset-only capability. It is never a login/refresh/MFA token, URL query or persisted client credential. The new password must be entered twice and follow the existing 10–200-character password rule. Reset invalidates old sessions and outstanding account links/codes, verifies the registered mailbox, and queues a security notification. Previously enabled MFA remains enabled; recovery does not bypass it or automatically log in.
- Code hashes use HMAC-SHA256 with a protected random per-challenge key, bound to purpose, user and challenge. Neither the numeric code nor its unkeyed hash is stored in the token table. Protected outbox content is necessary to deliver the message and expires after 10 minutes. Retention clears expired/consumed challenge keys; delivery remains bounded by the existing attempt limits.
- Plain text and escaped HTML bodies are delivered as alternatives, with no external images, tracking pixels or scripts. Old link-based recovery URLs remain consumable until their original expiry, but new forgot-password requests send codes.
- The previous Development-only owner email/password access preference is preserved. This follow-up does not impose new MFA enrollment or start step 7.

.NET User Secrets live outside the repository but **are not encrypted at rest**. They are a Development convenience, not a production vault. Use your hosting platform's secret store for deployment, protect the machine/user profile, and revoke the app password from Google if it is exposed. Do not disable PowerShell's system execution policy to run this helper; inspect a policy error and choose an approved setup method instead.

## Deployment settings

Set these with hosting configuration; password values must come from the hosting secret store:

| Key | Value / requirement |
| --- | --- |
| `AccountEmail:Provider` | `Gmail` (the local sink is rejected outside Development) |
| `AccountEmail:DeliveryEnabled` | `false` by default; opt in after live delivery authorization and credential replacement |
| `AccountEmail:ClientBaseUrl` | Public client HTTPS origin/base path, no credentials/query/fragment |
| `AccountEmail:Gmail:SenderAddress` | The dedicated Gmail address |
| `AccountEmail:Gmail:SenderName` | `Ayarla` |
| `AccountEmail:Gmail:SmtpPort` | Default `465` (implicit TLS); alternatively `587` (required STARTTLS). Other ports are rejected. |
| `AccountEmail:Gmail:AppPassword` | Application password from the secret store, never the normal account password |
| `AccountEmail:Gmail:ApplicationPasswordRotationAcknowledged` | `true` only after the operator revokes exposed credentials and saves a replacement; required for live Gmail |
| `AccountEmail:AttemptsPerMinute` | Default `5`, supported `1–30` |
| `AccountEmail:AttemptsPer24Hours` | Default `400`, supported `1–450` |

Environment variable keys use double underscores, e.g. `AccountEmail__Gmail__AppPassword`. Missing/invalid configuration fails startup without printing credentials. SMTP is pinned to `smtp.gmail.com`, with implicit TLS on `465` or required STARTTLS on `587` and normal certificate validation; the authenticated account is also the From address. There is no arbitrary host override, insecure TLS fallback, protocol logger, mailbox-reading permission or test-mail endpoint. The helper accepts `-SmtpPort 587` when deliberately selecting STARTTLS; omitting it saves `465`. There is no automatic second send on another port after an ambiguous DATA result.

Persist and protect the ASP.NET Data Protection key ring when deploying or moving instances. Its keys protect both queued email payloads and MFA secrets; losing them makes pending protected payloads unusable. All instances sharing this database must use the same protected key ring and `Ayarla` application name.

## Delivery and failure semantics

- Default delivery is **paused**. A paused dispatcher does not claim messages or consume retries. A separate retention job still discards expired protected payloads and old attempt metadata while the API is running; it never sends mail and leaves active delivery leases alone. Recovery links can still expire while paused; request a fresh link after enabling delivery. Reconfiguring without `-EnableDelivery` pauses delivery again; `-CheckOnly` never changes it.
- Once separately authorized, the opt-in helper and subsequent API start let the worker send actual pending account messages. This is not merely a connectivity check. The 2026-10-07 user request authorizes the real email feature, **not agent-run SMTP tests**. The user supplied `-CheckOnly` output from their own setup terminal showing all five Gmail statuses, including delivery and rotation acknowledgement, as True. This is the user-side setup record, not Google authentication or inbox proof. Agent commands still read an older paused configuration at the same displayed path; the cause is unconfirmed. Code is handed off to main with this discrepancy recorded, without rewriting credentials. Before a later user-authorized API start, inspect that process's effective configuration safely; never silently enable an old saved password. Servers remain off.
- The shared SQL delivery-state row serializes claims and rolling 60-second/24-hour attempt budgets across workers/restarts. Every claimed Gmail attempt consumes budget, including an authentication failure; deferral does not. The log contains only timestamps/IDs and is pruned after 48 hours. Local limits are not a guarantee against Google's own abuse or quota controls.
- A 2-minute per-message lease, 20-second delivery timeout, maximum 8 attempts and bounded exponential retry avoid runaway requests. Authentication rejection pauses the provider for 1 hour; SMTP enhanced quota status `5.4.5` pauses it for 24 hours. Transient SMTP rejections (including `4.4.5`, busy server) pause it for 15 minutes; other permanent provider rejections pause it for 1 hour. Permanent recipient rejections stop that queued message. Logs contain IDs and fixed classifications only, never SMTP responses, recipients, links or credentials.
- Expired, accepted and permanently failed messages lose their protected content. The outbox retains non-sensitive attempt/status metadata.
- Network/transport failures have fixed, non-sensitive codes: `smtp-timeout`, `smtp-tls-failed`, `smtp-network-failed`, `smtp-protocol-failed` and `smtp-io-failed`. The dispatcher's overall cancellation deadline still maps to `delivery-timeout`; unexpected failures remain `delivery-failed`. No raw exception message or SMTP response is stored. Startup logs show only the provider, enabled/paused status and TLS port, never the sender or password.
- `DeliveredAtUtc` means the SMTP server **accepted** the message, not that the recipient received/read it. There is no Gmail bounce webhook or inbox delivery guarantee. Stable Message-IDs help identify retries but SMTP cannot provide exactly-once delivery; an ambiguous disconnect during DATA can cause duplicates.
- Monitor the dedicated sender inbox manually for delivery-status messages, keep addresses clean and inspect safe outbox status codes operationally. Never automatically follow a recovery link from a bounce. Do not grant Ayarla IMAP/inbox-reading access just to monitor bounces. Durable bounce/suppression automation requires a later approved provider/webhook integration; it is not implemented or claimed here.
- Personal Gmail can hit its sending limit above 500 emails/day; consider a purpose-built transactional provider before traffic grows. TLS protects the Google connection, not end-to-end recipient delivery. Message content and recipient addresses are necessarily disclosed to Google when live delivery is authorized.

## Verification boundary — 2026-10-07 follow-up

Compile and source review are permitted. Backend compilation, client TypeScript/lint, static PowerShell parsing and migration/schema inspection are used for this follow-up. The two-column additive migration is applied to the real local Development database after a COPY_ONLY checksum backup. No SMTP connection, real email, local behavioral test, test database, HTTP/UI scenario or server start is performed for this integration. Six SQL recovery specifications, eight configuration/template/protection cases and three client journey specifications are added but deferred locally under the user's rule; automatic GitHub CI remains unchanged. Do not describe these as passing tests. Read-only `-CheckOnly` inspection and the user's supplied status establish the configuration handoff only; static checks cannot establish Google authentication or recipient inbox delivery. The helper's write/readback branch was not executed with a real credential by the agent.

Sources: [Google application passwords](https://support.google.com/accounts/answer/185833), [Google SMTP settings](https://knowledge.workspace.google.com/admin/gmail/send-email-from-a-printer-scanner-or-app), [Google SMTP errors](https://knowledge.workspace.google.com/admin/support/troubleshooting/gmail-smtp-errors-and-codes), [personal Gmail limits](https://support.google.com/mail/answer/22839), [Microsoft User Secrets](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets?view=aspnetcore-10.0), [MailKit](https://github.com/jstedfast/MailKit).
