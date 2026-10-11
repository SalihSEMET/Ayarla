# Responsive marketplace media — 2026-10-11

## Request and findings

The user requested API/frontend shutdown, better desktop/mobile business photos,
working Discover logos and individual employee photographs. Work was isolated on
`codex/responsive-marketplace-media`; no new roadmap step was started.

- Desktop cover/gallery images used fixed heights with `cover`, cropping a wide
  image strip and cutting off the demo team's heads. Mobile reused fixed heights.
- Cover/gallery enumeration was not explicitly ordered, so gallery could precede
  cover depending on the returned media order.
- The Discover letter squares were actual seeded monogram PNGs, not evidence of
  a failing logo URL. Employees likewise had initials badges, not portraits.
- Static tracing confirmed `Business.LogoUrl` and employee media rows feed the
  public DTOs and the existing allowlisted `mediaUrl` resolver. There was no need
  to weaken the API's publication checks or public-media `no-store` policy.

## Implementation

`ProfileGallery` measures its own available width, not the full desktop viewport.
At >=720 px it places photos in two columns; otherwise it uses one column. Cover
is explicitly first. Frames use the decoded image's aspect ratio (bounded for
extreme uploads) and `contain`, so photo pixels are not cropped or distorted.
Rounded bordered cards, captions, loading feedback and a readable error state
replace the long fixed-height strips. This is shared by the existing profile
extras component, not an independently forked mobile page.

`MarketplaceAvatar` standardizes 64 px Discover logos, 88 px detail logos and
80 px circular employee portraits. Logos use `contain`, portraits use `cover`.
Missing/failed sources show an accessible initials fallback. A new media URL
resets its image error state; media caching remains disabled to respect the
server's existing moderation/removal policy. Booking and service actions remain
unchanged.

The eight fictional businesses now have recognizable category-symbol logos,
drawn with the existing code-native Skia mark system and business brand colors.
All 32 employees have individually generated fictional portrait images with
avatar-friendly framing. Original PNGs are stored in the seeder's assets folder;
runtime JPEG ingestion uses the existing decoded-dimension and 2 MiB limits.
Fresh seeding now uses these assets too. The exact portrait prompts are in
[employee-portraits.md](../tools/Ayarla.DemoSeeder/assets/employee-portraits.md).

## Local data change and recovery

No database DROP/reset or new migration was performed. Before changing media,
`BACKUP DATABASE Ayarla WITH COPY_ONLY, CHECKSUM` and `RESTORE VERIFYONLY ... WITH
CHECKSUM` succeeded for:

```text
C:\Program Files\Microsoft SQL Server\MSSQL17.SQLEXPRESS\MSSQL\Backup\Ayarla_before_media_20261011_4A747289781E4BEC92BC94D9377C397B.bak
```

VERIFYONLY verifies backup readability/checksums; it is not a restore rehearsal.
The old badges remain recoverable in this backup.

The development-only `--refresh-demo-media` mode requires an up-to-date schema,
the fixed local `Ayarla` Windows-auth connection, demo identity/evidence matching
and old seeded badge recognition. It pre-decodes all portraits and uses one
serializable transaction. It refuses custom/unexpected media. Old PNG byte
regeneration initially differed for one badge; local inspection found only 12
of 262,144 pixels changed in the letter region (maximum channel difference 63).
A narrow <=32 text-region pixel / <=64 RGB-channel tolerance permits that
glyph-edge rendering variance; background/border/alpha must remain identical.
Initial refused attempts rolled back; no partial update was committed.

The successful transaction replaced 40 media rows (8 logos + 32 employee badges)
with new media IDs and updated business logo references. It did not change
accounts/passwords, business/employee IDs, cover/gallery content, schedules,
bookings, reviews or other user data. Ten before/after record counts matched.
The existing Git-ignored credential/ID artifacts were not rewritten.

Post-update read-only metadata:

| Record | Count |
| --- | ---: |
| Users / businesses / employees | 89 / 8 / 32 |
| Approved employee-service offerings | 96 |
| Concrete employee schedules | 4,704 |
| Appointments / reviews | 160 / 64 |
| Opening-hour entries / applied migrations | 56 / 24 |
| Cover JPEG / gallery JPEG / logo PNG / employee JPEG | 8 / 8 / 8 / 32 |
| Broken active business logo references | 0 |
| Employees with exactly one active JPEG portrait | 32 |

Portraits are 144,005–233,214 bytes; logos are 19,160–27,416 bytes. All are under
the existing per-image limit. The eight generated logos were exported locally
to an ignored preview for visual inspection; original portrait outputs were
inspected during generation. No real business/person photo was downloaded.

## Checks and limits

- TypeScript `tsc --noEmit` and targeted ESLint for the five touched TSX files
  passed. React skill review kept child components at module scope and used
  keyed image-state reset instead of a prop-sync effect.
- Release seeder build passed with 0 errors and one existing NU1900 warning:
  NuGet vulnerability audit could not reach its service index. An initial
  Windows sandbox build returned failure with no compiler error; elevated build
  completed. This does not establish package-audit freshness.
- Offline Expo export for web, Android and iOS passed (110 static web routes).
  The first sandbox attempt failed on writing Hermes output in the Windows
  temporary directory; rerunning with the required local filesystem access
  passed. Native bundles are not signed installable APK/IPA releases.
- Verification skill was used for the static UI→media URL→API→DTO→data trace.
  Expo 57 image documentation was read before implementation. Imagegen skill
  produced the 32 fictional bitmap portraits; logos extended code-native assets.
- No HTTP, browser UI, SMTP, real-device, acceptance or broad behavior tests were
  run in this package, respecting the user's scope-specific test rule. No claim
  of end-to-end screenshot verification is made.
- API/frontend were stopped after process identity checks and are left stopped.
  No secrets, SMTP settings or live email/push delivery were touched.

Important UI commit: `9eff940` (`fix(ui): preserve responsive marketplace photos
and logo framing`). Asset/tool commit: `8a6f954` (`feat(dev): add fictional staff
portraits and branded demo logos`). Documentation commit follows in the same
branch. Merge normally into `main`, push and wait for the next user instruction.
