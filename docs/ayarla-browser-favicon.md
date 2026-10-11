# Ayarla browser favicon — 2026-10-11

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
