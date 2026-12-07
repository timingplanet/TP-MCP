# TP-MCP 1.0.4 — AI-first authoring

A substantial update focused on making AI-assisted Unity and VRChat world development more efficient.

- Native bulk authoring with shared defaults, symbolic parent references, linear/radial/grid/point patterns and compact results.
- Smaller creation and inspection responses, selective fields, bulk exact path resolution, packed terrain height data and catalog fingerprints.
- Standard material keyword and transparency synchronization, texture clearing and tiling, material duplication and bulk edits/assignment.
- Editable hemispheres, lathe profiles, sweeps and lofts, bevels, angle-based smoothing, planar metric UVs and collider options.
- Configured lights and reflection probes, TextMeshPro signage, posed camera captures, component management and explicit asset refresh.
- Domain guards, verified saved-scene global IDs, bounded operation receipts and conservative read-only retry behavior. No automatic write replay.
- One-step Poly Haven acquisition, reviewed Sketchfab GLB downloads using a personal API token (optional OAuth), attribution records and optional local glTF importer support.
- Experimental hydraulic erosion and ridge masks.

**Upgrade:** Save and back up your project, close Unity, update TP-MCP through VCC, reopen Unity, then fully restart the MCP client to refresh its schema. Package identity is unchanged. Optional integrations require their own installed packages.

**Validation and limitations:** Publication uses the exact successful Windows/Linux CI artifact, verified against its source and SHA-256. CI covers source checks, C# syntax, portable behavior, Windows transport and packaging; it is not a full Unity compile or live Claude test. The maintainer approved publication before live qualification. Actual response-size and usage improvements, Sketchfab downloads and optional integration behavior still need live verification. Do not assume operation receipts establish transactional rollback or safe replay. See [AI authoring documentation](https://github.com/timingplanet/TP-MCP/blob/main/docs/1.0.4-AI-AUTHORING.md).
