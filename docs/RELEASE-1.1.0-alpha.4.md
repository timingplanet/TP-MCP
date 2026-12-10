# TP-MCP 1.1.0-alpha.4 — usability, performance and recovery

**Unpublished development candidate.** Public stable 1.0.16 remains unchanged. This milestone improves the transport and editor workflow without changing package identity or bypassing local permissions.

## Recover an interrupted request

- For a direct MCP built-in call, optionally include `request_id` (a fresh 32-character lowercase hexadecimal identifier) in its arguments before sending. The server normalizes it to the existing `_meta["timingplanet/operation_id"]` convention; conflicting or invalid IDs fail before dispatch. Nested batch/fallback items must not contain request_id; use the outer call's ID. Trusted extension schemas are unchanged and use the metadata convention.
- The HTTP server assigns an ID before enqueuing ordinary calls without one. Structured JSON-RPC error data carries operation_id and dispatch_state where the server can return a timeout/rejection response. An absent response or client-side timeout can still lose a generated ID, so supply your own before sending a mutation.
- `project.operation_status` with operation_id returns a cached immutable receipt without waiting for the Unity main-thread queue; omit the ID to list recent retained receipts. The exact simple query still requires the authenticated loopback endpoint and existing request validation. Other argument combinations follow normal dispatch. Cached receipt reads never touch Unity APIs or SessionState from an HTTP worker.
- Retained duplicate IDs are rejected; no automatic replay and no cached mutation results. An unknown receipt can mean queued, evicted, never received or lost after restart. A returned success only means the call returned without an MCP error, not that an asynchronous job completed. An error can include partial changes. Retention is 64 receipts in the current editor session; this is not an exactly-once or persistent idempotency guarantee. Status queries (health/schema/status/context/operation_status) do not consume receipt slots and do not accept request IDs.
- Control Center Activity displays recent operation IDs and receipt states with a copy action. No arguments, credential strings, URLs or result bodies are persisted in the receipt journal.

## Reduce discovery and startup calls

- `project.context` combines active/loaded scene setup, current domain and scene token, catalog fingerprint, write permissions, compilation/play state and important active-job indicators without running full integration discovery. It is a live observation, not a lease or authorization.
- `project.schema {index_only:true}` returns tool names, available actions and top-level required fields. Fetch one named schema for full argument details and action requirements. `summary_only:true` returns the cached fingerprint and counts without cloning the full catalog. The index and summary modes are mutually exclusive with a named tool.
- The stale-client fallback uses the same cached catalog digest. Extension permission/generation changes still invalidate it. Corrected the read-only annotation on the mixed performance tool: benchmark actions are not read-only.
- Public API reflection search caches only successful visible-type lists for non-dynamic assemblies (bounded at 512 assemblies/100,000 types). Incomplete reflection results and dynamic assemblies are not cached. Searches see newly loaded assemblies and return next_offset. The first search may still be expensive.

## Editor responsiveness and evidence

- Queue drains dispatch at most four requests, stopping between calls after an 8ms slice budget. A single synchronous native action cannot be preempted. Pending work requests a coalesced wake; automation/deferred pumps continue after the drain. Nested dispatch while pumping is refused. Windows native wake messages are coalesced when the synchronization-context callback is already posted. Shutdown prevents further timer scheduling.
- Health reports separate bounded queue-wait and main-thread dispatch duration windows, including mean and p95. These are observed timings, not a claim of improved FPS or a real-project benchmark. Dashboard overview no longer builds the full project status every refresh; Activity retains a main-thread in-memory view instead of parsing its SessionState JSON on every call.
- Reverse-dependency scans persist in-progress counters at most twice per second (terminal state still persisted immediately), avoid repeat GUID lookup, and label a completed scan stale on project change. Retained matches are historical and not proof of a clean dependency graph.

## Qualification boundary

Portable regression tests and source integrity checks are the automatic gate. Real Unity semantic compilation and live SDK fixtures are still required, including all alpha.1–alpha.3 cases. Before beta, test concurrent requests under a modal/compilation delay, receipt lookup during queue blockage, timeout/reload and stale-domain handling, duplicate suppression, actual deferred-work fairness, dashboard responsiveness, reflection cache behavior, dependency-scan invalidation and latency evidence in a disposable project. No native performance measurements or actual VRChat project changes are claimed. Do not publish from qualification CI.
