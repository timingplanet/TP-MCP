# TP-MCP 1.0.11 — Geometry, references and runtime testing

Improves collision coverage, editable geometry, component reference assignment and local runtime testing.

## Highlights

- ProBuilder creation ensures collision by default and reports collider presence; use collider=none to opt out.
- Collider repair requires the original audited root explicitly. Audit results include paginated skipped prefab roots and optional read-only prefab candidates; bulk repair still excludes prefab instances.
- Closed lathe profiles support simple cross-sections with positive radii. Normalized cylindrical and spherical UV projections use the bounds center and Y axis, with per-face seam handling; shared vertex conflicts are rejected. Existing metric planar projection is unchanged.
- Double-sided revolved geometry supports angle-based smoothing with separate inward/outward groups.
- Serialized reference fields and arrays can resolve a live GameObject to one compatible component. Ambiguous matches require an exact component ID.
- Queued UdonSharp import jobs are reawakened across reloads; already dispatched imports are not automatically replayed. Existing source hashes and permissions remain required.
- Operation receipts cover ordinary direct MCP calls as well as adapter-supplied IDs. List recent bounded session receipts with project.operation_status without an ID; interrupted and completed responses remain distinct. Missing receipts are not proof of cancellation.
- ClientSim-only runtime_test.local_player_position and teleport_local_player use the public SDK API. Teleport requires confirmed writes, unpaused stable Play Mode and one active simulator. Results report immediate position verification; inspect after a frame for actual gameplay effects.

## Upgrade and validation

Back up and save the project, close Unity, update through VCC once released, reopen Unity and restart your MCP client. Optional integrations require their own installed packages. Source/portable CI is not Unity compilation, live ProBuilder, SDK or ClientSim qualification. This candidate requires live testing; do not blindly retry unknown mutations.
