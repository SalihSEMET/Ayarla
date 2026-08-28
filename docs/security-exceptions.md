# Security exceptions

Every ignored advisory must be narrowly scoped, have a named owner and review
date, and state the condition that removes the exception. High and critical
runtime vulnerabilities are never eligible for a silent exception.

## GHSA-w5hq-g745-h8pq

- **Dependency path:** `expo -> @expo/config-plugins -> xcode@3.0.1 -> uuid@7.0.3`
- **Severity:** Moderate
- **Scope:** Local iOS project-generation tooling; it is not bundled into the
  Ayarla application runtime.
- **Applicability:** The advisory concerns buffer-based UUID v3, v5 and v6
  generation. `xcode@3.0.1` calls only `uuid.v4()` in its project identifier
  generator, without a caller-provided output buffer.
- **Constraint:** `xcode@3.0.1` declares `uuid ^7.0.3`; forcing `uuid@11.1.1`
  would cross an unsupported major-version boundary in Expo's transitive
  toolchain.
- **Owner:** Mobile platform maintainers
- **Recorded:** 2026-08-28
- **Review by:** 2026-11-28
- **Removal condition:** Remove the ignore as soon as Expo replaces `xcode`, or
  `xcode` publishes a compatible release that resolves to `uuid >=11.1.1`.
- **Advisory:** <https://github.com/advisories/GHSA-w5hq-g745-h8pq>
