# TP-MCP 1.1.0-beta.1 — feature freeze and live qualification

**Unpublished testing candidate, not a stable release.** Alpha.1 through alpha.4 are incorporated. No feature groups added. Stable 1.0.16 and both VCC indexes remain unchanged. Qualification produces an installable package and a separate live-QA kit, not a public release or tag.

## Changes since alpha.4

- Correct the outdated live smoke tool-count expectation (43) and test compact discovery, context, read-only operation receipts and duplicate suppression.
- Add native Unity fixtures for the actual clip binding resolver and installed Avatar SDK fresh parameter construction. No optional SDK is required to compile the fixtures; absent Avatars SDK skips that specific case.
- Expression edits require a main asset; optional inspected revision rejects stale edits. Correct the outdated Creator Companion text.
- Update version and documentation. No new capability milestone is planned before release candidate.

## Testing

Use [BETA-1.1.0-LIVE-QA.md](BETA-1.1.0-LIVE-QA.md) and the qualification artifact. Native compilation, Unity EditMode tests, and real SDK behavior are pending, regardless of portable CI status. No real project changes are claimed. Preserve the current stable package and a complete project backup; use separate disposable Worlds and Avatars projects. A different scene in a production project is not isolation for SDK compilation.

Do not upgrade to RC or publish until live failures are classified, corrected and retested. Report exact package checksum, Unity/SDK versions, actual tool arguments and sanitized results. Do not include private tokens, paths or world/avatars in public reports.
