# TP-MCP 1.0.2

Improves Unity background jobs, domain reload recovery, client setup and package upgrades.

## Highlights

- Pending-job-only editor wakeups and fair dispatch for deferred UdonSharp imports, explicit compilation and Poly Haven jobs.
- Verified staged Poly Haven downloads can survive Unity domain reload; interrupted imports are not replayed.
- Explicit reimport can recover stale script jobs without changing the source; compilation timeout reporting.
- Windows Claude Desktop configuration discovery supports the migrated Claude-Data directory, MSIX LocalCache and legacy roaming locations.
- Distinct deterministic release timestamps to address Unity incremental import/cache issues during VCC updates.
- Optional ProBuilder arch `pivot_mode=arc_center`.
- Verified Undoable spawn-list replacement via `vrchat_world.set_spawns` or `world_network.set_spawns`.
- Compact component add/set and material assign responses by default; `response_detail=full` restores full field detail.

All 35 tool groups, legacy package identity and permission boundaries are preserved.

## Upgrade and validation

**Validation:** exact Windows and Linux source/portable CI passed. Live Unity background dispatch, reload recovery, SDK spawn replacement, arch placement and VCC upgrade qualification remain pending. Save your scene, close Unity before updating through VCC, and restart your MCP client to refresh the tool catalog.
