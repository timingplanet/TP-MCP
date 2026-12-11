# TP-MCP 1.1.0-beta.6 — Direct Light Volumes output qualification

Unpublished candidate; stable 1.0.16 and VCC indexes remain unchanged. Includes beta.5 ProBuilder, bake cancellation and consecutive test-run callback changes.

The two existing integration actions now queue an exact public Light Volumes 3.0.1 editor call. The vendor's Editor context and legacy manager extension are signature-checked in the named editor assembly. Require one active manager, one saved clean scene, valid registered inputs, positive eligible targets, explicit non-Undoable/overwrite acknowledgement, previous job identity and idle editor. No vendor code is redistributed. Both operations use a durable write lock and local review because a void return does not establish completion. Poll lighting_status.volume_output_job; confirm outputs independently in Unity and review in the Control Center Lighting page. Reload never replays a dispatched job. Other versions remain unsupported for these two operations until qualified.

## Focused native retest

- Reproduce beta.4's ProBuilder collision-equipped prefab preview/edit, verify authored geometry and persistent collider reference through save/reopen, stale plan rejection and backup.
- Native bake cancel vs completion: verify event flags, output identity snapshots and honest cancel_outcome_unknown where applicable.
- Consecutive exact-name Test Runner batches and callback identity/review behavior.
- Direct atlas: positive fixture with persistent baked Texture0/1/2 and one manager; inspect actual vendor packing, saved atlas and dimensions, source textures, receipt and lock through local review.
- Direct shadows: valid registered light with Shadows and RebakeShadows, actual occluder, verified saved shadow texture and manager collection; verify local review.
- Negative cases: missing/duplicate manager, absent textures/eligible shadows, dirty/additive scene, omitted confirmations, stale previous ID, permission change before dispatch, repeated request, reload; never bypass locks.
- Complete pending local package acknowledgement and measure a real SDK-built local world artifact without upload.

Beta.4 cumulative qualification was 326/333 passed; the two direct actions were blocked. Do not count implementation or a queued job as passing. No new tools/actions. No release until maintainer approval. Public documentation removed two obsolete development handoffs from current source, not Git history.
