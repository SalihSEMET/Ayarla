# Local showcase dataset

An explicitly invoked development-only console tool. It is **not** an API endpoint,
startup hook, migration seed or production approval bypass. It only connects with
Windows authentication to `localhost\SQLEXPRESS`, database `Ayarla`.

## Run

Stop the project's API/frontend first. Back up and verify the existing database
before any separately authorized reset. This tool never drops a database and
refuses to seed if users, businesses or tenants already exist.

From the repository root, in PowerShell:

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
dotnet run --project tools/Ayarla.DemoSeeder --configuration Release -- --confirm-local-demo --migrate-only
dotnet run --project tools/Ayarla.DemoSeeder --configuration Release -- --confirm-local-demo
```

The first invocation applies the existing EF migrations. The second validates
assets/catalog and inserts the complete dataset in one SQL transaction. It
generates a fresh demo password and writes account details to the Git-ignored
`artifacts/runtime/demo-accounts.md`; IDs/counts go to `demo-dataset.json` beside
it. It refuses to overwrite these files. Preserve or rename them when a **newly
authorized** reset needs a new dataset. Never commit these credentials or use
the common local demo password for real users.

## Contents

| Business | City/district | Category |
| --- | --- | --- |
| Fındık & Makas Saç Atölyesi | Giresun / Merkez | Hair |
| Kıyı Berber Kulübü | Giresun / Merkez | Barber |
| Mavi Ada Güzellik Stüdyosu | Giresun / Bulancak | Beauty |
| Yeşil Rota Pilates | Giresun / Merkez | Fitness |
| Pati Sahil Bakım | Giresun / Görele | Pet grooming |
| Başkent Denge Wellness | Ankara / Çankaya | Spa |
| Moda Çizgi Saç Stüdyosu | İstanbul / Kadıköy | Hair |
| Ege Ritim Pilates | İzmir / Karşıyaka | Fitness |

- 4 employees and 6 distinct service definitions per business, assigned according
  to specialisms: 32 employees and 96 approved employee/service offerings.
- Descriptions, biographies, service detail, TRY prices, durations and buffers;
  seven explicit opening-hour states per business, including closed days.
- 16 generated photographs (one interior/cover and one team/gallery per business),
  8 code-native category-symbol logos and 32 individually generated fictional
  employee portraits. Image ingestion decodes/re-encodes pixels to JPEG/PNG under 2 MiB;
  original generated PNG files remain untouched.
- Weekly templates and concrete split shifts from 35 days before generation to
  60 days after it, in `Europe/Istanbul`; lunch gaps and personal leave records.
- 160 appointments (96 completed, 32 approved future, 32 pending future), with
  lifecycle histories; 64 linked reviews and derived business rating aggregates.
- 32 attendance shifts, barber/pet queue policies, 8 conversations / 24 messages,
  favorites, recent views and one saved Giresun search.
- 89 fictional accounts: 8 owners, 32 employees, 48 sample customers and one
  general manual customer (`musteri@ayarla.test`). Owners/employees also have a
  customer role for session switching. All addresses are `.test` fixtures.

Dates are relative to the generation date, not permanently renewable schedules.
Later database/HTTP/user changes may naturally expire pending requests, change
counts or update notifications. Rerunning is intentionally not an upsert/reset.

## Refresh the original demo badges without reseeding

For an existing **original local demo dataset**, stop API/frontend and make a
verified database backup first. From the repository root:

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
dotnet run --project tools/Ayarla.DemoSeeder --configuration Release -- --confirm-local-demo --refresh-demo-media
```

This opt-in mode does not apply migrations or drop/reseed the database. It
validates all 32 source portraits before opening one serializable transaction,
then verifies the eight demo tenant/business/owner identities, seeder evidence,
four employees per business and existing media references. Only the original
initials badges (or identical already-refreshed assets) are eligible. Windows
font regeneration has a narrowly bounded glyph-edge pixel tolerance: <=32 of
262,144 pixels, <=64 RGB-channel difference, no alpha/background/border change.
This is not a general image-similarity or custom-photo replacement mode.

It replaces 8 logo and 32 employee media rows with new IDs, updates logo URLs,
and preserves accounts/passwords, business/employee IDs, cover/gallery photos,
services, schedules, bookings, reviews and other media. Ten record counts are
compared before committing. Any unexpected identity/content/count change rolls
back the whole transaction. Repeating an identical refresh is a no-op. It never
rewrites the existing demo credential/ID artifacts or sends email/push.

The 2026-10-11 refresh and its verified backup are recorded in
[the media package note](../../docs/responsive-marketplace-media.md).

## Safety and provenance

Businesses are explicitly labeled fictional and locally set to `Verified` solely
to make the requested showcase visible in Discover. This is **not** real address
verification, admin review, identity verification or evidence of email delivery.
Normal registration/publication/security logic is unchanged. Approximate town
coordinates and the street/building descriptions are invented demonstration data;
do not use them for directions. `example.com` links are placeholders; no invented
dialable phone numbers or real social accounts are supplied.

The console has no SMTP/HTTP/push client and never starts servers. Synthetic
in-app notification history is retained, but generated dispatch outbox entries
are removed inside the fresh dataset transaction before commit. Account email
outbox and dispatch outbox must be empty. Existing Gmail/User Secrets are not read
or changed by the seeder. Starting WebAPI afterward enables the project's normal
workers for the user's subsequent actions.

Photo generation used built-in imagegen, not downloaded real businesses or people.
The exact prompt set and original workspace filenames are in
[assets/prompts.md](assets/prompts.md) and
[assets/employee-portraits.md](assets/employee-portraits.md). Photo assets are copied into this project;
no running application depends on a Codex cache path.

Build/catalog/row consistency checks are not a claim of broad behavior, SMTP,
real-device or automated acceptance-test coverage.
