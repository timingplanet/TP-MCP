# TP-MCP 1.0.14 — Prefab and asset workflows

## Prefabs

- Inspect authored Assets prefabs, relative hierarchy paths, nested prefab roots, source links and LOD groups.
- Preview and save bounded local transform, active-state and LOD edits using isolated prefab contents, exact asset identity, a reviewed plan and explicit confirmation.
- Preview and create linked prefab variants at a reviewed destination without modifying the base or active scene.
- Inspect property overrides and review the exact current value via override_inspect; apply or revert an individual supported property on a selected instance using the matching plan token. Structural overrides, ambiguous targets and unsupported property types remain manual.
- Audit and repair eligible mesh colliders inside prefab assets. Skip nested prefab sources, existing collision coverage, Rigidbody/LOD ancestors and oversized meshes.
- Preserve source identity and report verification of pre-existing GUID/file-ID pairs and observed serialized component object references after saves. Reject ambiguous names and duplicate component types before direct asset edits. Keep local recovery copies; no silent rollback.

## Assets

- Inspect saved dependencies and paged reverse dependencies.
- List subasset GUIDs and local file IDs.
- Preview and perform confirmed native AssetDatabase moves/renames with GUID and loaded subasset identity verification; duplicate supported assets to a new path and GUID. move_preview returns operation- and destination-bound tokens.
- Require clean saved scenes and assets for direct asset operations, exact revision and GUID, safe Assets-relative paths, same extension and unused destination. Keep verified local recovery copies with a recovery.json receipt. Stream file checksums rather than allocating full asset files. Scripts, assemblies, Udon program assets, scenes and folders are excluded from move/copy.
- Asset operations are not scene Undo; path-based/dynamic references and deep-copying dependencies are outside their guarantees.

## LOD authoring

- New lod tool inspects and configures scene LODGroups; creates a group when absent.
- Validate strictly descending transition heights, unique renderer references and subtree ownership; recalculate bounds.
- Configure prefab LODGroups through reviewed prefab edits using prefab-relative renderer paths.
- LOD authoring does not generate simplified meshes.

## Runtime scenarios and diagnostics

- Interact calls the installed SDK's public UdonBehaviour.Interact() on an active enabled backing component in stable Play Mode. Custom Udon events are also supported as scenario steps, with exported-event verification when available and explicit unverified status otherwise.
- Scenario confirmation is inherited by teleport steps; explicit false is rejected.
- Schema fallback mismatch errors identify known_catalog_sha256 and the current catalog fingerprint.
- Direct dispatch is not actual player input or proof of gameplay effects; follow interactions with assertions.

## Qualification and limitations

CI checks source syntax, portable policies, packaging and integrity; Unity compilation, native prefab round trips, SDK interaction dispatch and real headset behavior require live qualification. Reverse dependency pages are saved AssetDatabase observations, not a transactional whole-project snapshot. Direct edits reject ambiguous prefab identities, including duplicate object names/component types and unverifiable serialized references; nested prefab source mutation is not implicit. Reference inspection is bounded and does not prove arbitrary runtime or string-based reference correctness. Optional Unity Edit Mode fixtures cover native prefab round trips, LODs, interaction argument mapping and confirmation; run them in a disposable saved project. Portable tests exercise plan identity, override paths and LOD range policy. VPM mutations and real multiplayer automation remain outside this release. Back up projects and close Unity before updating.
