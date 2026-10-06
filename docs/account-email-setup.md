# Account email — Gmail setup and operation

Gmail is the selected first provider for Ayarla account verification, password recovery and account-security notifications. The protected outbox stays provider-neutral. A future transactional provider can replace the transport without changing token storage or the client.

## Local configuration (no mail sent)

Create a dedicated Gmail account, enable two-step verification and generate an application password named `Ayarla SMTP`. Never share the account password, application password, recovery codes or contents of User Secrets in chat, tickets, screenshots or Git.

In your own PowerShell terminal, run the saved helper from the repository directory:

```powershell
.\tools\configure-gmail.ps1 -SenderAddress 'your-project-account@gmail.com'
```

The helper asks for the application password with hidden input. It passes only the email settings through the secret-manager process's standard input, preserves unrelated secrets and leaves `AccountEmail:DeliveryEnabled=false`. It does not start the application or make any SMTP connection. The sender address is also local configuration, not a hardcoded repository value. Spaces between Google's password groups are removed. Do not use `dotnet user-secrets list` in a shared/logged terminal; that prints all credentials.

.NET User Secrets live outside the repository but **are not encrypted at rest**. They are a Development convenience, not a production vault. Use your hosting platform's secret store for deployment, protect the machine/user profile, and revoke the app password from Google if it is exposed. Do not disable PowerShell's system execution policy to run this helper; inspect a policy error and choose an approved setup method instead.

## Deployment settings

Set these with hosting configuration; password values must come from the hosting secret store:

| Key | Value / requirement |
| --- | --- |
| `AccountEmail:Provider` | `Gmail` (the local sink is rejected outside Development) |
| `AccountEmail:DeliveryEnabled` | `false` until live delivery is explicitly authorized |
| `AccountEmail:ClientBaseUrl` | Public client HTTPS origin/base path, no credentials/query/fragment |
| `AccountEmail:Gmail:SenderAddress` | The dedicated Gmail address |
| `AccountEmail:Gmail:SenderName` | `Ayarla` |
| `AccountEmail:Gmail:AppPassword` | Application password from the secret store, never the normal account password |
| `AccountEmail:AttemptsPerMinute` | Default `5`, supported `1–30` |
| `AccountEmail:AttemptsPer24Hours` | Default `400`, supported `1–450` |

Environment variable keys use double underscores, e.g. `AccountEmail__Gmail__AppPassword`. Missing/invalid configuration fails startup without printing credentials. SMTP is pinned to `smtp.gmail.com:587`, with required STARTTLS and normal certificate validation; the authenticated account is also the From address. There is no arbitrary host override, insecure TLS fallback, protocol logger, mailbox-reading permission or test-mail endpoint.

Persist and protect the ASP.NET Data Protection key ring when deploying or moving instances. Its keys protect both queued email payloads and MFA secrets; losing them makes pending protected payloads unusable. All instances sharing this database must use the same protected key ring and `Ayarla` application name.

## Delivery and failure semantics

- Default delivery is **paused**. A paused dispatcher does not claim messages or consume retries. A separate retention job still discards expired protected payloads and old attempt metadata while the API is running; it never sends mail and leaves active delivery leases alone. Recovery links can still expire while paused; request a fresh link after enabling delivery. Reconfiguring with the helper always pauses delivery again.
- Once separately authorized, enabling `AccountEmail:DeliveryEnabled=true` and restarting the API lets the worker send actual pending account messages. It is not merely a connectivity check and must not be done during the current no-local-tests phase.
- The shared SQL delivery-state row serializes claims and rolling 60-second/24-hour attempt budgets across workers/restarts. Every claimed Gmail attempt consumes budget, including an authentication failure; deferral does not. The log contains only timestamps/IDs and is pruned after 48 hours. Local limits are not a guarantee against Google's own abuse or quota controls.
- A 2-minute per-message lease, 20-second delivery timeout, maximum 8 attempts and bounded exponential retry avoid runaway requests. Authentication rejection pauses the provider for 1 hour; SMTP enhanced quota status `5.4.5` pauses it for 24 hours. Transient SMTP rejections (including `4.4.5`, busy server) pause it for 15 minutes; other permanent provider rejections pause it for 1 hour. Permanent recipient rejections stop that queued message. Logs contain IDs and fixed classifications only, never SMTP responses, recipients, links or credentials.
- Expired, accepted and permanently failed messages lose their protected content. The outbox retains non-sensitive attempt/status metadata.
- `DeliveredAtUtc` means the SMTP server **accepted** the message, not that the recipient received/read it. There is no Gmail bounce webhook or inbox delivery guarantee. Stable Message-IDs help identify retries but SMTP cannot provide exactly-once delivery; an ambiguous disconnect during DATA can cause duplicates.
- Monitor the dedicated sender inbox manually for delivery-status messages, keep addresses clean and inspect safe outbox status codes operationally. Never automatically follow a recovery link from a bounce. Do not grant Ayarla IMAP/inbox-reading access just to monitor bounces. Durable bounce/suppression automation requires a later approved provider/webhook integration; it is not implemented or claimed here.
- Personal Gmail can hit its sending limit above 500 emails/day; consider a purpose-built transactional provider before traffic grows. TLS protects the Google connection, not end-to-end recipient delivery. Message content and recipient addresses are necessarily disclosed to Google when live delivery is authorized.

## Verification boundary

Compile and source review are permitted. No SMTP connection, real email, local behavioral test, test database or UI scenario was run for this integration. Added regression specifications are deferred locally under the user's rule; automatic GitHub CI remains unchanged.

Sources: [Google application passwords](https://support.google.com/accounts/answer/185833), [Google SMTP settings](https://knowledge.workspace.google.com/admin/gmail/send-email-from-a-printer-scanner-or-app), [Google SMTP errors](https://knowledge.workspace.google.com/admin/support/troubleshooting/gmail-smtp-errors-and-codes), [personal Gmail limits](https://support.google.com/mail/answer/22839), [Microsoft User Secrets](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets?view=aspnetcore-10.0), [MailKit](https://github.com/jstedfast/MailKit).
