# TP-MCP 1.1.0-beta.2 — live Worlds QA fixes

Unpublished, feature-frozen candidate. Public stable 1.0.16 and both VCC indexes remain unchanged. These changes respond to actual Worlds editor evidence from locally repaired beta.1, not a claim of native validation of beta.2.

## Corrected behavior

- World-space button labels now initialize anchoredPosition3D at zero after parenting and stretching. This removes retained local depth caused by world-pose-preserving parenting beneath a translated and rotated canvas. Existing authored labels are not automatically migrated.
- Persistent button listener inspection preserves the legacy string_argument and state fields while exposing mode, typed argument, and argument_observed. Object references include observed identity and lossless GUID/local file ID when available. EventDefined and Void do not contain a static argument. Missing/unresolved or unsupported values are not represented as known values.
- Asset subasset inspection adds local_file_id_exact, an invariant signed decimal string. The existing numeric local_file_id remains for compatibility; use the string plus GUID for identity in JavaScript and other JSON clients. No asset IDs are modified.
- Scene and saved-prefab collider audit/fix skip generated TextMeshPro and Unity TextMesh geometry rather than treating signage as a collision hole. Use manually reviewed physical collider geometry instead.
- Existing clean-scene gates now identify blocking scene paths/handles and warn against saving unrelated scenes without approval. No dirty-scene guard relaxation.
- Capture reports loaded-scene scope and scene count; a scene token is not a rendering filter. ProBuilder schema lists exact face/vertex/edge projection names and unknown-field errors list available names. Mirror and tinted image creation guidance clarifies remaining manual setup. No new scene capture isolation, automatic mirror material or sprite authoring feature.
- Retains beta.1's native CS0136 scope repair and compiler binding regression guard.

## Live retest

Use a clean, licensed disposable Worlds project with only the QA scene loaded. Verify real translated/rotated world canvas button rendering and reopened RectTransform, typed true/false listener inspection vs native SerializedObject, exact subasset IDs against native GUID/local identifier and ordinary JSON parsing, and text collider skip with other geometry still eligible. Run the package EditMode tests including the three added regression fixtures. Verify the blocked scene diagnostic without saving a dirty unrelated scene. Retest captures, ProBuilder field projection, and the earlier core safety cases.

Prior phase-two QA reached 187/333 catalog actions, with 163 passed, 3 failed, 10 partial, 80 blocked and 77 not tested. These are observed action coverage counts, not a pass rate or proof of all branches. The remaining UdonSharp compile/import/reload and cleanup, ClientSim interactions, persistent ProBuilder collider export, six-face cubemap orientation, raw wire, optional bake/provider paths, native tests and separate Avatar SDK gates remain open. Preserve before/after project settings and unrelated asset hashes in the next disposable run; earlier file timestamps alone do not establish content changes or tool causality. No production project edits or release promotion are authorized by this candidate.
