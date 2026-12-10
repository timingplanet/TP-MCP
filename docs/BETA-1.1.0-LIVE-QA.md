# TP-MCP 1.1.0-beta.1 — live QA runbook

Status: pending native validation. This document is a test plan, not test evidence.

## Install exact candidate

Download the Linux-produced qualification artifact from the beta.1 workflow. Extract the outer archive, then verify the inner com.timingplanet.projectbridge-1.1.0-beta.1.zip against the checksum supplied with the package. Keep the ZIP and checksum for the report. Do not install the automatic GitHub source archive. Create a disposable VRChat Worlds project and a separate Avatars project, or use full backed-up clones; preferably Unity 2022.3.22f1. Record SDK Base/Worlds/Avatars, UdonSharp, ClientSim and optional package versions. Keep production projects closed. Stop the existing listener, use a distinct port, close the editor before switching dependencies, and install only one copy of com.timingplanet.projectbridge via Window > Package Manager > Add package from disk, selecting extracted package.json. Retain stable 1.0.16 separately.

Wait for compilation, inspect Console for TP-MCP errors, open Tools > TP-MCP > Control Center. Use the private loopback URL and reconnect the client to refresh schemas. Do not share the URL or tokens. Keep writes/source/package permissions off unless needed for a reviewed case. Do not enable trusted C# or extensions for the initial smoke.

## Stage 1 — mandatory startup (each project)

| ID | Test | Pass evidence |
|---|---|---|
| B01 | Native Unity compile | No TP-MCP compile errors; correct package and server version beta.1; report exact errors/lines and stop if compile fails. |
| B02 | Live tool catalog | 43 built-ins; project.context and project.schema index_only/summary_only/named match tools/list. |
| B03 | Raw wire smoke | Run tests/Test-ReleaseSmoke.ps1 (included separately); exact server identity, read-only receipts, duplicate rejection, Origin/token/media-type/UTF-8/JSON guards. |
| B04 | Unity EditMode tests | Run TimingPlanet.ProjectBridge.Tests in Test Runner in disposable project; record pass/fail/skip counts and reasons, including both new fixtures. If needed add only the package ID to manifest testables in this disposable copy and restore afterwards. |
| B05 | Baseline evidence | Record scene setup, domain, scene token, permissions, catalog hash, package ZIP SHA-256, console baseline. |

Windows PowerShell: open the extracted QA kit folder and run `Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass`, then `.\Test-ReleaseSmoke.ps1 -ExpectedVersion 1.1.0-beta.1 -ExpectedBuiltIns 43`. The script asks for the private endpoint masked. No asset or scene writes. It records only PASS/FAIL; a failure is not automatically safe to ignore. Native fixtures create disposable in-memory preview objects and some pre-existing fixtures create temporary assets; never run them on production data.

## Stage 2 — Worlds (saved clean disposable scene)

| ID | Test | Required checks |
|---|---|---|
| W01 | Baseline authoring | Create, inspect, update, save/reopen and Undo representative GameObjects, materials, scene components, prefabs, ProBuilder mesh, terrain and lights. Verify actual Inspector and scene state. |
| W02 | Alpha.1 ProBuilder collider | Run existing two native collider tests; save authored PB prefab with missing persistent render mesh. Audit, preview/create exact persistent collision mesh, reacquire GUID/revision, fix, reopen/instantiate. Verify correct geometry, child collider, reference/local IDs preserved, stale token/destination/geometry rejection. |
| W03 | Alpha.1 ambient v2 | Generate disposable legacy and v2 Udon templates; compile real UdonSharp. Test body/head/feet sampling, metres edge, nonuniform box scale, uniform sphere, shear rejection, overlap and re-entry, disable, actual volume and playback observations. Do not migrate existing scripts. |
| W04 | Alpha.1 cubemap | Six asymmetric labeled LDR faces, exact orientation/rotation/flip, seams, importer settings, native Cubemap size/mips, stale source/destination rejection. Verify source bytes/importer metadata unchanged. |
| W05 | World descriptor and runtime | Reject second descriptor including inactive; same owner idempotent. In ClientSim use fresh domain/scene token for teleport; reject stale or paused mode; observe actual backing Udon variable and AudioSource, scenarios interrupt on reload with no replay. |
| W06 | Alpha.2 import lifecycle | Create a managed disposable Udon source; verify active receipt blocks overwrite, queue/compile status, permission revocation, partial result/retry rules, attachment after compile only. Compare project-wide scripts/program assets before/after. |
| W07 | Reviewed Udon cleanup | In managed Assets/ProjectBridge only: preview actual linked source/program/generated asset, reject live/saved external dependencies, stale plan, dirty/unknown state, missing manual code review. Confirm only when fixture isolated and backup verified. Verify exact removed files, no unrelated edits. |
| W08 | Generic asset cleanup | Dirty shader/importer and unresolved object reference classification; do not exempt unknown live dependencies. Preview, stale revision, backup and trash only known disposable assets. |
| W09 | Scene and property safety | Invalid later batch call causes zero writes, missing inputs, cross-scene/preview/Prefab Mode restrictions, confirm deletion, strict scalar types, explicit null reference and Undo. |
| W10 | Optional integration regression | ProBuilder, native lighting, Bakery, Light Volumes, AudioLink, Poly Haven and Sketchfab only where installed and previously approved. Test isolated real imports and dependency evidence; record missing packages as not tested. No credentials or network purchases. |

For W02–W08 inspect exact release notes alpha.1/alpha.2 for tool names and arguments. Never guess IDs or tokens; fetch live schema, preview and readback. Before project-wide compilation or play entry record file hashes of unrelated source/program assets in the clone. Reconcile any changes; no blanket claim of isolation.

## Stage 3 — Avatars (separate project)

| ID | Test | Required checks |
|---|---|---|
| A01 | Expression parameter SDK compatibility | Run fresh parameter fixture; create Bool/Int/Float, inspect SDK budget vs inspector, preserve old parameter settings on omission, compare PC/Quest ordered lists; test advanced bit width/representation on installed SDK without assuming range. |
| A02 | Expressions menu | Toggle/button/submenu and puppet axes; shared submenu accepted, cycle rejected, duplicate names indexed, preserve icon/labels, confirm removal, stale revision, assignment replace guard and Undo. |
| A03 | Animation | Typed Bool/Int/Float/Trigger transitions, invalid thresholds and duplicates rejected; clip binding audit good/missing/ambiguous, native playback where available; blend tree and FX assignment regression. |
| A04 | Avatar inventory | Bulk blendshape 1–128 entries, mismatch/duplicate rejected before writes, actual weights and single Undo; playable controller assignment and duplicate reuse; PhysBone/contact observed fields and missing SDK handling. |
| A05 | SDK preflight | Local diagnostics vs actual SDK Builder validation; no upload; test authored and processed controller differences separately. |

## Stage 4 — Transport, recovery, responsiveness (both projects where practical)

| ID | Test | Required checks |
|---|---|---|
| R01 | Receipt lifecycle | Unique client request ID, returned state, duplicate rejection, unknown/evicted receipt not proof of cancellation. Reconnect/reload and inspect retained receipt. |
| R02 | Busy/modal/reload | During controlled local editor blockage use health and cached operation_status; check pre-dispatch vs unknown result, no blind retry. Verify same endpoint recovers and stale IDs rejected. |
| R03 | Queue and timing | Run tests/Test-Responsiveness.ps1 in focused/unfocused/minimized states; record sample counts, median/p95/max, pre-start cancel/unknown deltas. Single synchronous native calls cannot be preempted. Compare with alpha.4 only on same setup. |
| R04 | Dependency scans | Complete reverse scan, paginate, change fixture asset, verify stale marker; cancel and reload interruption; no automatic replay. |
| R05 | Local UI/client | Control Center overview/activity receipt copy; Codex and Claude reconnect, stale catalog fallback with current hash. Check local permissions, no public tokens. |

## Stage 5 — report and promotion decision

Use one report per project, recording B/W/A/R IDs as PASS, FAIL, BLOCKED, NOT TESTED. Include version, checksum, Unity/SDK, optional packages, exact sanitized args and response, expected/actual, observed Unity state, file changes, cleanup and reproducibility. Stop after compiler errors, unexplained production changes, invalid destructive behavior or lost identity. No upload or public release. Keep all actual test data local; use synthetic names in public notes.

Core compile, startup, wire, native test and relevant safety regressions are mandatory before RC. Missing optional package coverage is not a pass; classify and document scope. Fix observed blockers in coherent beta revisions and retest the exact candidate. RC and stable publication require separate maintainer approval.
