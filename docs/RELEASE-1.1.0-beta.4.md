# TP-MCP 1.1.0-beta.4 — Expression editing safety

Unpublished feature-frozen candidate. Public stable 1.0.16 and both VCC indexes remain unchanged. Native beta.4 validation remains required.

## Changes

- B3AV-01: Expression-specific opaque revisions combine the existing physical asset/dependency token with Unity's live EditorJsonUtility serialization. Mutations refresh the serialized view and check the supplied revision before registering Undo. The response returns a fresh live revision after applying changes. A disk save, dependency change or reload can invalidate a token; inspect again. General asset revisions are unchanged. No implicit save, no mandatory new argument.
- B3AV-02: Existing parameters with ordinary SDK representations can receive valid legacy default changes. Compare the installed SDK's fresh same-kind parameter serialization, excluding the standard name/type/default/save/sync fields, with the edited parameter. Customized and uninspected complex representations remain protected. Omitted values, flags, order and advanced settings remain intact. Existing type changes still require Inspector review. Advanced ranges are not introduced.
- B3AV-03: An omitted control value preserves the existing value for same-kind edits, including icon changes and clears. New or changed-kind controls default to 1 unless a value is supplied. Existing submenu and parameter validation remains in force.
- Duplicate puppet-axis errors explicitly identify the distinct-name constraint. The existing NDMF preview scene warning and scene-handle protocol are unchanged; do not relax scene guards for this candidate.

## Required targeted Avatar regression

Install the exact beta.4 package in the same disposable Avatar project. Verify Unity compilation and 43 groups/333 actions. Test interleaved unsaved menu and parameter mutations using old and current revisions, stale update and confirmed remove, native Inspector changes, saved state, Undo/Redo and reload. Test Bool/Int/Float default updates with stock SDK fields, preservation of flags and advanced settings, invalid ranges and a genuinely customized representation that remains guarded. Exercise a Button value 2 with icon-only change and clear, explicit value, new control and changed-kind semantics. Confirm duplicate axis diagnostics and atomic rejection. Run the six prior Avatar fixtures and the new native revision, stock-default and control-value fixtures. Check native serialized state rather than response success alone.

## Qualification remaining

Beta.3 Avatar QA exercised all 19 deferred actions: 16 passed and three expression actions failed. Cumulative coverage is 315 PASS, 3 FAIL, 8 PARTIAL, 5 BLOCKED and 2 NOT TESTED. Only promote the three failures after native beta.4 regressions pass. Remaining Worlds qualification includes ProBuilder direct prefab edit and selection, mixer assignment, bake cancellation, compatible Sketchfab import, artifact size, trusted extension, direct Light Volumes capability decisions and interrupted-job acknowledgement. Actual headset/client behavior and processed target-build parity remain outside the completed editor qualification. No public release until explicit approval.
