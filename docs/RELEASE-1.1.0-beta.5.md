# TP-MCP 1.1.0-beta.5 — Prefab and editor recovery hardening

Unpublished qualification candidate. Public stable 1.0.16 and both VCC indexes remain unchanged. Native beta.5 validation is required.

## Changes

- Ordinary reviewed prefab edits use the existing narrow ProBuilder generated render mesh reference verification policy. Authored geometry fingerprints must remain unchanged across load, edit and save. Persistent external meshes (including generated collision assets), unresolved references and other component references retain strict identity checks. This is not a general exemption for transient references.
- Native bake cancellation receipts record the request time, completion/cancellation event evidence where observable, idle outcome, and bounded pre/post output asset identities. If cancellation cannot be distinguished from completion, report cancel_outcome_unknown rather than claim cancellation. Identity snapshots do not prove byte preservation. Never replay or infer successful lighting from idle state.
- Test Runner callback proxies are detached before a subsequent run; each callback is scoped to its original job identity. Global callback ambiguity remains fail-closed. Retest consecutive batches; the reported intermittent callback issue is not yet proven resolved.
- Extended the existing native ProBuilder fixture with persistent collision asset reference verification and a prefab edit/save round trip.

## Required native verification

Reproduce the earlier collision-equipped ProBuilder prefab preview and edit on a disposable copy. Verify active and transform edits, original geometry, persistent collision reference and file IDs, stale token rejection, source preservation on preview, and backup availability. Run the native fixture. Exercise a running bake cancel and a normal completion, record actual callback and output evidence, and confirm no success is inferred from an ambiguous idle result. Run consecutive exact-name remote test batches and verify receipt attribution. Retest existing safety gates and ensure an unknown test job still requires local review.

## Remaining qualification

Cumulative beta.4 evidence: 326 PASS, 4 PARTIAL, 3 BLOCKED, no untested or deferred actions (333 total); 196 native cases have passing evidence across both SDK projects. The partial prefab and bake cases need targeted beta.5 verification. The interrupted package operation requires actual local review; artifact measurement requires a legitimate local VRChat build. Direct Light Volumes atlas generation and shadow baking remain intentionally unavailable pending a verified asynchronous vendor adapter. Do not count disabled actions as passes. No public release without maintainer approval.
