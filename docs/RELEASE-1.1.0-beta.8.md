# TP-MCP 1.1.0-beta.8 — Targeted audit corrections

Unpublished candidate. Stable 1.0.16 and the existing VCC indexes are unchanged.

Beta.7 completed native targeted release checks: 331/333 passing, zero confirmed failures, one partial (Unity 2022 cancellation evidence) and one environmentally blocked (signed-out SDK, no local artifact). Both direct Light Volumes actions produced persistent textures; automatic write-lock release passed. An independent source audit identified the following narrow defects.

- Ready output settling takes precedence over the missing-output timeout, including the first idle poll after a long import.
- Status polling and the existing deferred wake pump advance observation in an unfocused editor.
- Exact interrupted Test Runner receipt acknowledgement requires idle Edit Mode and scene writes, not trusted C# or source-write permissions. Actual test execution retains its original permissions.
- A terminal uncertain Bakery receipt does not block direct Light Volumes work; an active bake still blocks.
- Valid unchanged atlas evidence settles for fifteen seconds and returns outputs_observed_unchanged, without claiming new generation. Changed evidence settles for three seconds. No documented vendor completion callback is assumed. A stable snapshot is not a guarantee of completed packing, new contents, or saved scene references.
- Import, compile, health, package acceptance and play-transition timestamps use invariant-culture round-trip parsing. Portable regressions cover late outputs, unchanged outputs, missing outputs and non-Gregorian locales.
- Follow-up audit correction: a 600-second ceiling begins at the first valid output observation and bounds continuously unstable evidence, not an import before the first valid sample. Stable evidence wins over the ceiling. Known active editor operations are never acknowledged automatically.
- Retire obsolete one-off qualification/publication/implementation workflows and patch script; preserve source history, deterministic timestamps and public VPM metadata.

## Minimal native verification

Use the existing disposable Worlds fixture. Verify compilation, then generate a changed atlas with Unity unfocused and poll lighting_status. Verify automatic terminal observation, real persisted texture and write-lock release. Rerun the atlas unchanged; accept explicit unchanged evidence without new-generation claims or acknowledgement, or changed evidence if the vendor rewrites it. Verify one shadow output only if necessary. Reuse a genuine unknown Test Runner receipt, if available, and acknowledge with trusted C# and source edits disabled while scene writes are enabled. Do not manufacture a receipt or long import. Portable tests cover timeout ordering; report the long-import native case as unverified if not naturally reproducible. Existing successful actions are not repeated. No upload or release until maintainer approval.

The exact installed 3.0.1 vendor packing lifecycle remains unverified beyond observed output evidence; do not claim authoritative completion.
