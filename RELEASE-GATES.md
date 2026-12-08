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

## 0.20.1 public preview — autonomous live qualification update

- Installed Unity 2022.3.22f1 / SDK 3.10.6; all 35 built-ins matched the live catalog. Existing sample extension executed via `project.extension_call` and was rejected in Play Mode. Direct discovery/execution, duplicate registration and exception behavior still need wire evidence.
- 25/25 status calls succeeded: client median/p95/max 196/224/231 ms; server queue median/max 82.7/95.8 ms; 23 wake / 1 update executions; zero pre-start cancellation or unknown-result deltas. Window state unverified. This is not four-state responsiveness qualification.
- Four Python packaging tests and 126 local manifest entries passed. Unity EditMode runner was unavailable; raw transport probes could not reach the local listener. No new reload was observed. `project.compile` ended `idle_without_terminal_event` rather than establishing a no-op or reload.
- GitHub v0.20.1 is published as a prerelease. Hosted ZIP digest independently verified via release metadata: `277bb870ceb8e36de288286fcb26f34a20280b8b82b1dfae3897bf5933bbe932`. Live Unity update discovery and VCC remain open.
- Trusted editor API compilation still returned CS0012 for UnityEngine.CoreModule. Pending source change adds explicit engine module candidates and diagnostics; live retest required.
- NDMF 1.15.1 opens its own additive preview scene and exposes `NDMFPreviewSceneManager.IsPreviewScene(Scene)`. Unity-native preview classification alone cannot identify it. Pending source change reports the package identity while deliberately retaining the global bake block; no bake lifecycle is qualified. Investigate isolation or document the unsupported combination before claiming full bake support.
- Follow-up source changes are candidates, not a new published release or Unity-tested fixes. The tagged 0.20.1 ZIP remains unchanged.

## 0.21.0 lighting development branch gates

- Compile on Unity 2022.3.22f1 with no optional packages installed first; 35 tools and existing native lighting behavior must remain available.
- Verify actual Bakery API signatures, component field types, no concurrent native/external bake, overwrite acknowledgements, single-scene guard, all three dispatch modes, completion evidence and error/reload handling on a disposable project. No cancel support claimed.
- Test Light Volumes authoring, manager uniqueness, scene IDs, allowlisted values, point/spot/area type selection, and AudioLink binding with the installed package. Verify native inspector values and actual Udon proxy/runtime behavior separately. No volume atlas/bake automation claimed yet.
- Existing NDMF additive-preview rejection is intentional. No automatic package scene closure. Complete remaining 0.20.1 live gates or explicitly de-scope them.

## 0.21.0 lighting follow-up

- Live baseline: Unity 2022.3.22f1 with SDK Worlds and Base 3.10.6, 35 built-in tools, Bakery public render entry points and VRC Light Volumes 3.0.1. AudioLink was absent during qualification.
- The baseline trusted editor job returned CS0433 for GameObject and other core types. Rerun the exact GameObjectUtility static-flags snippet with the revised modular reference list, then confirm actual execution.
- Scene isolation correctly rejected a dirty active scene. Qualify native and Bakery bake completion, output assets and mutual exclusion in a clean disposable scene. Qualify Light Volumes authoring and Udon backing sync, atlas/volume/shadow lifecycle, and AudioLink runtime separately.

- Final live retest of the revised trusted compiler passed: the static-flags snippet compiled without warnings or errors and returned LightmapStatic. A new regression guard expires Bakery requests that remain queued in a background editor for 30 seconds; live-test the expiry on the final package.

- Bakery 1.98 created a lightmap and a reflection-probe asset with completion events. A probe-only job reported idle without its completion event after the renderer fell back to OptiX9; the probe asset was rewritten and four probes were present. Both native/Bakery concurrency directions rejected overlap.
- Light Volumes 3.0.1 generated six volume textures and an atlas via the tracked Unity Progressive bake. The public editor API also produced a spot-shadow asset. Retest the new MCP atlas and shadow actions live before promoting them beyond experimental.

## 0.21.0 preview feature freeze

Maintainer-supplied live Codex evidence: Unity 2022.3.22f1, SDK Worlds/Base 3.10.6, eeb9797 loaded with 35 built-ins and zero compile errors/warnings. Trusted static-flags compilation and execution returned LightmapStatic. Disposable scene isolation, Bakery 1.98 authoring, GI bounces readback, lightmaps and reflection assets with completion events, native/Bakery mutual exclusion passed. Probe-only rendering rewrote its asset and produced four probes without the tracked completion event; retain local review. Bakery documents OnFinishedProbes for Legacy probes, not all probe modes.

Light Volumes 3.0.1 regular/additive/point/spot/area authoring and duplicate manager rejection passed; backing Udon intensity matched 0.5. Progressive generated six volume textures and an 8 x 8 x 27 atlas. Vendor shadow API produced a spot shadow. Direct wrapper actions are disabled for release pending safe async tracking, not advertised as working. Standalone and Bakery-backed volume baking remain experimental. AudioLink 3.1.2 prefab placement, binding, Treble band, smoothing and response readback, backing UdonBehaviour and invalid-band rejection passed; runtime response unqualified.

0813905 compiled offline; Windows/Ubuntu CI passed (47553686081, 4 Python tests, 131 manifest entries). No Unity EditMode tests ran: runner could not determine home directory. Final release-preparation changes need CI and a focused Unity smoke when available; no claim of final-package live verification.

Stable 1.0 gates: VCC install/upgrade/rollback and update discovery; clean project compile and Unity EditMode execution; targeted permissions, trusted C# and raw transport review; native bake lifecycle/cancel/detach and uncertain results; extension discovery limitations; documentation and release checks. Disable or document unqualified optional operations rather than block unrelated functionality. No public stable feed until approved.

## Transport hardening and portable behavioral gate

The loopback listener, token route, Origin/Host rejection, separate local permissions and non-sandboxed trusted C# model are retained. New limits bound scheduled HTTP handlers to 96, and request-body reads to a total ten-second deadline and 1 MiB. Invalid UTF-8 and non-JSON media types are rejected before editor dispatch. Saturated or stalled HTTP contexts are aborted; health is not guaranteed reachable during handler saturation. No claim of denial-of-service resistance against arbitrary local processes or Unity runtime qualification. Live slow-body, saturation, rotation and reload behavior remain to be smoke-tested.

The portable .NET 8 NUnit harness links the actual RequestGuard, ClientConfig, EditorWake/LatencyWindow and ReleaseUpdates source and their existing pure fixtures, with throwing shims for Unity-only entry points. CI runs these in both OS jobs. This is not Unity compilation, Unity EditMode execution, HTTP listener integration testing, Windows native wake qualification, or live update discovery. No tests call the real Codex config writer or make network requests.

## Published archive portability gate

The verified listing proposal now rejects Windows device names, invalid path characters, dot and empty path segments, trailing dots/spaces, non-regular ZIP entries, case/Unicode-normalization aliases, and file/directory collisions. This is an archive inspection gate, not proof of installation in VCC. Keep preview and stable hosting unpublished until the maintainer approves a public contact and the release.

## 0.22.0 pre-RC UI and qualification tooling

0.21.0 draft remains unchanged. The 0.22.0 UI source commits through 48b105a passed Windows/Ubuntu push and PR CI, not Unity compilation. The consolidated UI checklist is in [docs/RC-UI-CHECKLIST.md](docs/RC-UI-CHECKLIST.md). The focused read-only release smoke now accepts an explicit candidate version, and older live scripts default to the checked-out package version. Windows CI parses the PowerShell scripts without executing them. No claim of live wire or visual qualification until the maintainer reports results. VCC publication still requires public maintainer-approved contact and hosting.

## 0.22.3 preview publication gate

0.22.3 package source d0665fcd passed Windows/Ubuntu push and PR CI (47588991580 and 47588996875). 0.22.2 live maintainer screenshots show a functioning Overview and Asset library with the restored palette, 35 advertised groups and online listener. The 0.22.3 input-styling changes still need Unity compilation and focused visual/wire verification. No package bytes are changed by this release-notes/verifier follow-up. Before merging/publishing, qualify the exact package, then require the successful exact main push CI and compare its package SHA-256 with the qualified ZIP. Keep the 0.21.0 draft unchanged. GitHub preview publication can precede VCC hosting; stable 1.0 gates remain open.

## Published 0.22.3 baseline and 1.0 work

The maintainer's December 5, 2026 read-only smoke on 0.22.3 reported PASS for all 35 built-ins, live catalog, health, optional lighting inspection, Origin/token/method/media type/UTF-8/JSON rejection. Main 6f1ef0c passed Windows and Ubuntu CI (47590997448), and the published 0.22.3 ZIP digest matches the tested ZIP: 17d617f4565962ef7a0bb72e3eae7a0bda4d98bf806c665ce127214450fae93b. Maintainer accepted the UI as sufficient for preview. Both 0.21.0 and 0.22.3 are public prereleases; 0.21.0 did not receive the separate exact-package live smoke. Do not conflate preview publication with stable qualification. See [1.0 acceptance plan](docs/1.0-ACCEPTANCE.md). No published ZIP or Unity source is changed by the VCC proposal workflow.

The maintainer approved the public VCC author contact on December 5, 2026; both listing workflows now read the tracked contact file. Preview distribution still requires the verified proposal and actual Pages/VCC qualification. Published package bytes remain unchanged.

## Preview listing verification

Workflow 47594162832 passed: all three published ZIPs were verified and the combined proposal artifact SHA-256 was checked independently. The committed preview JSON is byte-identical to the proposal (SHA-256 c07b14b9e60802e587bfceba39af467cde7667302e046a4ee4df01acff949ef1). No stable listing or release package changes. Public Pages response and live VCC install/upgrade/rollback remain to be qualified.

## 0.22.4 VCC compile blocker

Maintainer confirmed VCC recognizes the hosted preview feed, then reported Unity CS0117 on three `Assert.ThrowsAsync` uses in TransportGuardTests.cs and CS0108 on the stalled stream's Read member. 0.22.4 replaces only the affected fixture API and renames the member, with bounded synchronous waits on the production reader (which uses ConfigureAwait(false)) and finally cleanup. No runtime transport changes. Existing release ZIPs remain immutable. Live VCC compile, full EditMode run and 0.22.4 smoke are required before declaring this blocker resolved.

## 1.0.0 direct stable candidate

0.22.4 source a40cf229 passed Windows and Linux CI (47595321731); it has not been installed live. The maintainer requested skipping another preview and moving directly to a 1.0.0 candidate. The candidate includes the test compatibility fix, version and approved public author metadata, and corrected VCC link wording. No new tools or runtime mutation paths. Require exact candidate CI, Unity compilation, focused live smoke and EditMode qualification where available before release approval. Remaining optional lifecycle and migration coverage is not claimed as passed. Stable VCC listing remains unpublished until exact public release verification.

## 1.0.0-rc.1 qualification checkpoint

Maintainer clarified that an actual prerelease RC should precede final 1.0.0. The previous unpublished stable-version source failed packaging tests because the test fixtures assumed a preview manifest (47595906660). The RC corrects the package/server version, makes the release packaging tests channel-aware, and prepares a prerelease-only draft. No existing release or index changed. Final VCC install, Unity compilation/EditMode and live smoke remain pending. Stable publication must follow actual RC evidence.

RC source 15f0114 passed Windows/Linux CI (47596227507). Public prerelease v1.0.0-rc.1 has ZIP SHA-256 466e1d844902a400073030dc06f5a69e3fbf210f65571b21e372929bf38c302e. Published listing verification 47599651575 succeeded; artifact archive checksum and exact proposed JSON checksum independently matched. Append RC to preview only, preserving previous entries. Unity/VCC qualification pending.

## RC live qualification and fixture correction

Maintainer reported successful VCC installation and verified the installed BridgeServer.cs SHA-256 against the RC source. A stale disk package reference and retained Unity assembly/cache initially displayed 0.22.3; after closing the remaining Unity processes and rebuilding Library, the dashboard reported 1.0.0-rc.1 online. Codex live report: zero compiler errors/warnings, 35 groups, fresh health, representative disposable scene/object/component/material/prefab operations, dirty-scene guard, disabled trusted-C# rejection, invalid IDs/slot rejection, Play Mode assembly-domain change and recovery, optional Bakery/Light Volumes/AudioLink discovery. Persistent asset create/trash, fresh-client initialization, full permission and optional bake qualification not established. Material assignment requires a renderer component ID; inspection also accepts GameObject ID; clarify schema in a later maintenance change. User locally ran the tagged RC smoke: PASS identity/catalog/health/lighting and Origin/token/method/media type/UTF-8/JSON rejection.

Unity EditMode reported one known failing case in CatalogTests.BakeryObservationNeverInventsCompletion: queued at elapsed 1000 seconds expected queued, actual canceled_before_dispatch. Production ObserveBakery and Dispatch intentionally expire at >=30 seconds; existing 29/30-second boundary tests corroborate this. Correct the stale 1000-second fixture expectation only; preserve production code and the published RC ZIP. Retest the full TP-MCP assembly with the corrected fixture before stable promotion. Other vendors' suite failures are not established TP-MCP regressions. No complete EditMode pass is claimed yet.

## Stable promotion decision

The maintainer reports all TimingPlanet tests green in Unity Test Runner after applying the single corrected CatalogTests.cs expectation from 7fd1497. No exact test count was supplied; do not invent one. The runtime on which live RC checks passed is unchanged by that fixture correction. The previous RC smoke and live evidence are recorded above; unrelated Light Volumes test failures are not evidence of a TP-MCP defect. Stable 1.0.0 candidate changes package/server version only relative to the corrected RC package tree. Require exact final CI and local compile/wire smoke, then maintainer publication and verified stable VCC installation. No claim of additional live evidence before those results.

## Maintainer-approved 1.0.0 release

The maintainer explicitly requested publication without another stable-version smoke test following successful RC tests and stable CI. Approved source a70078a215aee175666f088ed9c930cf10c2ddc7, CI run 47604622419, artifact 15968242889, ZIP SHA-256 0134712d501a914c50b4852b536f63b4fdfc68195bb064ec2320ccb1b0372cad. The one-time workflow verifies these exact bytes and uploaded assets before publishing. No further live smoke pass is claimed. Stable VCC hosting and installation remain pending until confirmed.

## 1.0.0 public release and stable listing

Publication workflow 47606014264 succeeded. GitHub API confirms v1.0.0 is public, not draft or prerelease, with package digest 0134712d501a914c50b4852b536f63b4fdfc68195bb064ec2320ccb1b0372cad. Stable listing artifact 15969152537 passed public asset verification; its exact JSON (SHA-256 41dba2b2b86e147d0200bbc94b7a2cccb5e345fff62a6b0f5149a789bbd202ea) is committed as docs/index.json. Existing preview index and package bytes are unchanged. Pages deployment and live stable VCC installation are distinct from verified listing generation; no independent stable installation or smoke pass is claimed.

## 1.0.1 client compatibility source candidate

Maintainer identified the missing Claude Desktop configuration and overemphasis on Codex. Add backed-up JSON configuration for Claude Desktop (Windows), Claude Code, Cursor, VS Code and local Copilot, preserve Codex configuration and all 35 tools. The bundled Windows PowerShell adapter forwards stdio JSON-RPC to the fixed private loopback URL; no external downloads, redirects, proxy, automatic retries or global policy changes. It is not a cloud connector. No non-Windows bundled desktop adapter claimed. Exact CI, Windows adapter mock transport tests and at least a live Claude Desktop initialize/catalog/read check are release gates; other clients require their own live qualification before claiming tested support.

The Windows CI suite now exercises the actual bundled stdio script against a temporary mock HTTP listener (initialize, notification, tool catalog request with UTF-8, failed and redirect responses, no retry and endpoint rejection). Copilot's portable config explicitly enables the server's tools with tools:["*"] without altering client approvals. These are automated transport/configuration checks, not proof of Claude Desktop integration in the user's real Unity project.

## 1.0.1 publication approval

Maintainer requested publication. Exact candidate a964a5b90f2252de92948da78f01c3c7346cd41b, CI run 47611892379, artifact 15971786528: Windows/Linux jobs succeeded; archive SHA-256 ef580a3086bcf87801db84c0dee2bfd011ba6faa42b6cb1e4a03894e1195875e and inner package SHA-256 97219e4e4392a04da7e508b666ba6e161caa731bb2f4b36bf8ac2bb6bc43605c independently verified, including ZIP integrity and manifest version. Live client qualification remains pending; publish with this limitation explicitly stated. Preserve 1.0.0 and prior listings. The one-time publication workflow verifies exact CI bytes, uploads the assets, confirms the public release, and produces a listing proposal preserving the previous stable version.

## 1.0.1 public release and VCC listing

Publication workflow 47612471206 uploaded and published stable v1.0.1; GitHub API confirmed exact package SHA-256 97219e4e4392a04da7e508b666ba6e161caa731bb2f4b36bf8ac2bb6bc43605c. Public asset verification produced listing artifact 15972220733; independently verified archive and exact proposal SHA-256 388156331435c1cc5339a89b83be4bc433625d7abd35afbb8210c03d2d6be8a3. Commit that exact listing preserving 1.0.0 and the preview feed. Live client qualification remains pending.

## 1.0.2 upgrade cache repair candidate

Live Unity testing showed installed 1.0.1 with compiled 1.0.0; no current C# compiler errors were reported. Inspection of the exact prior archives found identical DOS timestamp 1980-01-01 and equal 20,264-byte BridgeServer.cs length in both, with differing version content. This is a strong packaging-side hypothesis consistent with timestamp-based change detection, not a confirmed internal VCC or Unity cause. Introduce committed per-release ZIP timestamps for versions after 1.0.1; preserve historical build behavior. Windows .NET extraction regression is representative, not an assertion about VCC internals. Require actual VCC upgrade from 1.0.1 to 1.0.2 without manual reimport/cache deletion, then verify dashboard and MCP identity match. No change to runtime behavior beyond the version constant, and do not overwrite existing release assets.
