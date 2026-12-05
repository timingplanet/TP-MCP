# Release gates — 0.20.1 source candidate

Evidence below comes from the user's live QA reports for earlier versions, not a new Unity run in this environment. 0.20.0 must compile and receive targeted live regression coverage. Keep 1.0 feature-frozen; do not re-run full audits without a regression.

| Area | Evidence / status |
|---|---|
| Core Worlds, Udon, ProBuilder | Prior live passes, including real light toggle, reload, bridge, material defaults and scoped cleanup. ClientSim EventSystem warning remains a known non-blocking issue in tested interaction. |
| Poly Haven | Fresh single-material import and rendering passed; multi-material automatic reconstruction not fully supported. |
| Sketchfab | Authenticated metadata, filtering and pagination passed in 0.18.0; downloading not implemented. |
| Avatar authoring | Expressions, clips, blendshape ID/index, PhysBones/Contacts, append-only merge authoring passed. |
| Processed avatar FX | 0.19.1 descriptor FX contained all three QA Bools; root Animator and exposed graph did not. Baton worked through both setters. Evaluated merged toggles remain unverified; no claim of full runtime qualification. |
| Scene management | 0.19.1 saved/reopened/restored two scenes; dirty/unsaved/overwrite/path guards passed. |
| Trusted C# | 0.19.1 permission, compilation, confirmed execution, exception, stale job, repeat rejection and reload revocation passed. Editor CoreModule reference gap corrected in source; retest. Not a sandbox. |
| Extensions | Registration and reload revocation passed; actual invocation, duplicate-name and validation/exception tests still required. Fresh tools/list, direct call and fallback must be tested. |
| Lighting | 0.19.1 blocked with package preview loaded. Revised normal-scene gate not live-tested. Bake progress, terminal evidence, generated lightmaps, concurrent rejection, cancellation and reference detach remain open. |
| Protocol | 35 tools, basic invalid requests and health passed; raw handshake and wire discovery need direct verification; client caches can be stale. No push catalog notifications supported. |
| Background responsiveness (0.20.1) | New event-driven wake-up and queue-wait evidence. Not live-tested. Requires foreground/unfocused/minimized/throttled runs of `tests/Test-Responsiveness.ps1` with zero pre-start cancellations or unknown results. |
| Transport diagnostics (0.20.1) | 403 JSON reasons and `localhost` Host acceptance unit-tested under Mono; actual Unity HTTP stack behavior for `localhost` URLs must be recorded live. |
| EditMode tests (0.20.1) | 87 tests executed under Mono 6 with NUnit 3.14 against the real pure source (plus 3 catalog tests that need Unity). Must run in Unity Test Runner; record whether `testables` was needed. |
| UI and distribution | Check dashboard live; independent Claude review and client qualification, VCC install/upgrade, GitHub release/checksum/listing and update checking still open. |

0.20.1 source changes: event-driven queue wake-up with queue-wait/cancellation evidence in health, transport admission moved to a pure `RequestGuard` with diagnostic 403 bodies and `localhost` host acceptance, explicit invalid-scene-handle rejection in the bake gate, extension registration refactored into testable functions with type/method/tool-name diagnostics, EditMode test assembly, security-model documentation and the lighting description fix. All require Unity compile and the targeted live checks in TESTING.md.

0.20.0 source changes: preview-aware bake gate, live catalog hash and extension fallback, additional targeted editor compilation references, tracked explicit compile request, project identity and connection guidance, docs consolidation. All require live confirmation. Prior two dirty shaders remained unsaved during cleanup; conservative dependency guards are intentional. The QA project may retain prior generated assets.

Before RC/stable: compile 0.20.1 in Unity 2022.3.22f1 and pass its EditMode tests; qualify background responsiveness; qualify direct extension invocation and local permission revocation, isolated bake (or explicitly disable/de-scope unqualified automation), exact editor-reference reproduction and compile tracking, independent review, package installation and update path. Document runtime graph limits, ClientSim warning, optional integrations and unsandboxed trusted features. No published repository or feed yet; no credentials or real project content in source releases.
