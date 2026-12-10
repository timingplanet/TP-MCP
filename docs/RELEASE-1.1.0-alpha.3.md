# TP-MCP 1.1.0-alpha.3 — Avatar workflows and SDK compatibility

**Unpublished source candidate.** Stable 1.0.16 stays public. No live Unity project or avatar was modified. Builds and uploads remain outside this milestone.

## Expression assets

- `expressions.compare_parameters` takes path and other_path. Compare authored entries in original order, including names, types, sync flags and additional observed serialized fields; paginated differences. This is advisory, not a proof of processed PC/Quest network layout. VRChat recommends sharing one parameters asset across platforms.
- SDK 3.10.6 introduced configurable bit width, representation and interpolation. Prefer the installed SDK's public CalcTotalCost() if the exact zero-argument Int32 method exists; otherwise explicitly report the default-width legacy estimate and an unknown over-budget verdict. No guessed advanced ranges or bit widths. Additional scalar serialized fields are inspected and preserved; unsupported nested values are labeled uninspected. New parameters use a fresh SDK-defined array element, not a duplicate of a preceding parameter. Existing parameter defaults and saved/sync flags remain unchanged when omitted. Advanced default/type changes are deliberately restricted to the SDK inspector until qualified against actual SDK versions. Existing SDK-specific default initialization needs native verification.
- Expression assignment requires an actual asset selection, uses Undo and requires replace=true to replace an existing reference. Entry indices disambiguate duplicate names. Removal requires confirm=true. Submenu links are rejected if bounded graph inspection cannot prove them cycle-free. Existing cycles are reported in audits. Repeated puppet axes are rejected; existing labels/icons are preserved on same-kind updates unless explicitly cleared or replaced.
- Sync cost, unresolved menu parameters, expression/controller type differences, shared custom controller use and missing root Animator are reported as local diagnostics only. VRChat permits some automatic type conversions; differences are advisory.

## Animation and avatar authoring

- `animation.binding_audit` takes path and root_id, reports exact hierarchy-path and component resolution, ambiguous paths, missing blendshapes/material slots, and uncertain special bindings. No animation sampling or scene writes; not a humanoid binding or runtime proof.
- `animation.add_transition` now supports typed Bool, Int, Float and Trigger conditions. Preserve legacy Bool when. Explicit condition_mode and threshold are validated against the parameter type before creating a transition. Reject equivalent duplicates, ambiguous states/parameters and synced-layer edits. This remains one root-layer transition, not a complete state-machine designer.
- `vrchat_avatar.set_blendshapes` takes descriptor id, target_id and weights (1–128 name/index/value rows). Validates all rows, rejects duplicates and mismatches, returns before/after observed values, uses a single Undo operation. Existing single-weight tool remains.
- `vrchat_avatar.dynamics` inventories installed PhysBone/collider/contact sender/receiver types and bounded observed fields. Missing SDK fields are not guessed. Does not claim collision simulation, runtime parameter behavior or performance rank.
- Legacy FX assignment delegates to the same guarded playable-layer assignment used by vrchat_avatar.assign_layer. Duplicate custom controller assignments are refused.

## Native qualification still required

Use a disposable Unity project with the supported older SDK and a separate project with 3.10.6 or newer. Check SDK field types and fresh parameter construction, SDK cost vs inspector, advanced field preservation, menu graph shared children vs cycles, assignment/Undo and explicit removal, PC/Quest comparison, Bool/Int/Float/Trigger transitions, clip binding paths, blendshape bulk Undo and dynamics inventory. Re-run alpha.2 mutation and compiler guards. No official SDK build/upload validation is claimed.

References: https://creators.vrchat.com/releases/release-3-10-6/ and https://creators.vrchat.com/avatars/animator-parameters/ and https://creators.vrchat.com/avatars/playable-layers/
