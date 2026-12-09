# TP-MCP 1.0.13 — Physics and automated testing

## Physics

- Native 3D raycasts and sphere, box and capsule casts return the closest hit in the active scene physics world.
- Sphere, box and capsule overlaps return bounded collider results with saturation indicators.
- Configurable upright player-clearance capsule estimates obstruction at a foot position; does not reproduce actual VRChat player physics.
- Read the current Unity 3D layer collision matrix.
- Create new physics materials and assign or clear shared collider materials.
- Inspect, add and configure fixed, hinge and spring joints; existing Rigidbody required, same-scene body references, confirmed scene edits use Undo.

## Automated testing

- Bounded Play Mode scenarios combine ClientSim teleportation, button invocation, observations and condition waits; stop on failed assertions, timeout, canceled job, revoked permission or changed scene/domain. Teleport is dispatched once and position can be observed over subsequent frames.
- Optional installed Unity Test Framework integration runs explicitly selected Edit Mode test names via its public API. Requires trusted editor access because tests execute code. Results report observed matching test names and statuses; mismatched global callbacks or interrupted jobs remain unknown. No package installation or automatic replay.
- All automated operations have bounded session receipts; no multiplayer verification claim.

## Reliability and recovery

- Incompatible queued import receipts from older versions are retired on migration rather than replayed. Source and program assets are not removed. Dispatched work with uncertain outcome is marked interrupted.
- Expire queued and asset-wait records independently of import dispatch, with pump attempts, dispatch counters and blocking reasons in health diagnostics.
- Control Center Activity exposes script import records, confirmed local cancellation and explicit reimport.
- Catalog-fingerprint-checked project.tool_call now supports ordinary built-in actions, excluding project, batch, editor_code and extensions; preserves strict nested schemas and local permissions.
- Optional lighting inspection and configuration resolve exact object paths or global IDs to a unique optional component; specify kind or component ID if ambiguous.
- Preserve existing package identities, opt-in settings and release history.

## Qualification

Source/portable tests and packaging CI are distinct from live Unity 2022.3 and SDK testing. Test Framework integration is optional, currently Edit Mode only, and depends on installed public API and managed callback support. Global test callbacks cannot establish unique run attribution if other test runs overlap; do not run other tests concurrently. Physics queries include additive scenes sharing a physics world and do not simulate frames. Direct VPM changes remain manual. Back up projects and save work before updating.
