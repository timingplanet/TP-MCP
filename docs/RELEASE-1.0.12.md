# TP-MCP 1.0.12 — Developer workflow and reliability

- Script import jobs expose real pending counts, use a shared bridge domain, have bounded undispatched timeouts and explicit cancellation. New-source reconciliation requires matching bytes, a concrete imported class and successful later compilation across a domain change; updates still require their normal import/compile evidence.
- Advanced editor code and installed-extension opt-ins persist per project until explicitly disabled. Parent scene/source permissions continue to gate use. Old compiled code jobs are not replayed.
- Bakery light creation accepts exact scene paths or global IDs. Last bake receipt has a project-scoped fallback; interrupted bakes remain unknown and are not replayed.
- Batch rejection identifies the zero-based offending index and action.
- Native Unity package inventory and conservative official-registry version review/install/update/remove with explicit local permission, exact version, unchanged manifest/graph, compatibility checks and already-resolved exact dependencies. VPM inventory is read-only; use VCC for VPM changes. No arbitrary Git/URL installs or dependency auto-upgrades.
- Public loaded API signature discovery, a limited catalog-fingerprint-checked fallback for stale client discovery, prefab root orientation evidence and additive parent-local yaw, and runtime position/movement assertions.
- Editor busy errors request a fresh main-thread wake; inspect health and script import evidence before retrying.

Validation: source checks, portable tests and packaging CI are separate from actual Unity/SDK interoperability. Full Unity qualification is required. Package compatibility depends on installed Unity registry metadata; missing evidence fails closed. This stateless HTTP bridge cannot push tool-list refresh notifications; reconnect/reopen the client for fresh discovery. Package changes and trusted editor execution can have non-Undoable effects; back up the project first.

Additional hardening: explicit default-registry verification via Unity 2022.3 APIs, local package manifest/lock backups, timed-out search handling, independent manual revocation of persistent access, and executable regression tests for source-recovery and registry policies.
