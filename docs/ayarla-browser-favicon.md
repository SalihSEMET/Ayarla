# Ayarla browser favicon — 2026-10-11

## Follow-up: explicit favicon and cache-safe URL

The user still saw the Expo icon after refreshing and requested an API/frontend
restart. A narrow, unauthenticated favicon diagnostic established that the old
frontend already served the correct new ICO (SHA-256
`9127F55BCF510F9F51E492B13F4C64767A76EDA45481E4D1BA28097B0DF7D85C`),
but the development HTML contained **no explicit favicon link**. Restarting alone
did not add one. Browser favicon caching was a plausible contributing factor,
not directly observed in the user's browser.

Branch `codex/explicit-versioned-web-favicon` adds the web-only static document
`src/app/+html.tsx`, preserving the existing viewport and ScrollView reset. It
declares `/favicon.ico?v=ayarla-brand-v1` explicitly so the browser requests a new
icon URL. The generator now uses the installed Expo converter to maintain
`public/favicon.ico` from the same brand PNG. Both development and static export
use this public asset; installed Expo code skips its extra automatic favicon
injection when this file exists. No new image design or dependency was added.
The [Expo root HTML documentation](https://docs.expo.dev/router/web/static-rendering/#root-html)
and the exact SDK 57 configuration documentation were consulted.

TypeScript and targeted ESLint passed. A single root-page diagnostic after the
frontend restart confirmed exactly one versioned icon link; GET of that icon
returned the same SHA-256 as the tracked public asset. No broad application,
authentication, SMTP or browser acceptance tests were run; browser-tab appearance
remains for the user's manual check. No DB reset/migration, account modification
or saved credential change was made.

Both servers were restarted and left open. Latest API PID **584** (dotnet launcher
**34788**); latest frontend PID **24900**. API logs:
`artifacts/runtime/media-manual-api-20261011-160946.*.log`; latest frontend logs:
`artifacts/runtime/versioned-favicon-frontend-20261011-161455.*.log`.
Recheck identities and ports before using these PIDs. Implementation commit:
`a4ce6d5` (`fix(web): declare a versioned favicon in the root HTML document`).
Normal branch/main push follows, then wait for the user's next instruction.

## Original favicon asset replacement

User requested only the missing site logo in the browser tab. The screenshot and
local `assets/images/favicon.png` showed the default Expo symbol. This was a
leftover asset, not a failed business-logo API response.

Work used `codex/ayarla-browser-favicon`. The favicon now reproduces the existing
code-native `BrandMark`: forest-green rounded square, white tilted bar and amber
dot. The 48x48 PNG has transparent corners. No new brand design, AI bitmap,
downloaded image or dependency was introduced. The Windows-only reproducible
renderer is [generate-web-favicon.ps1](../tools/generate-web-favicon.ps1); colors
are read from `theme.ts` and geometry mirrors `brand-mark.tsx`.

The existing `web.favicon` setting remains correct and unchanged. The
[Expo 57 configuration reference](https://docs.expo.dev/versions/v57.0.0/config/app/#favicon)
and installed CLI implementation were consulted. The same configured PNG feeds
the development `/favicon.ico` middleware and static export. Expo's own asset
converter produced an ICO with 16x16, 32x32 and 48x48 entries (14,510 bytes).
The regenerated PNG was visually inspected. Native iOS/Android app/splash icons
are outside this web-only request and were not changed.

Verification skill was limited to asset → config → development/static packaging
trace, generated icon metadata and process/startup-log checks. No HTTP/browser,
SMTP or automated application/acceptance tests were run. No DB, migration,
account or secret was changed. The old default PNG remains recoverable through
Git history.

Frontend alone was restarted with a cleared Metro cache. API remained running
unchanged: actual API PID 35532 (dotnet launcher 15172), new frontend PID 17700.
Always recheck identities and owning ports before a future shutdown. Frontend
logs are `artifacts/runtime/favicon-frontend-20261011-155905.out.log` / `.err.log`.
Both API and frontend are left open for the user's manual checks. A browser
retaining the old icon may need a hard refresh or closing/reopening its tab.

Implementation commit: `d840399` (`fix(web): replace Expo favicon with the Ayarla
brand mark`). Normal branch/main push follows; then wait for the next instruction.
