# TP-MCP 1.1.0-alpha.2 — source reliability and safety checkpoint

**Unpublished development candidate.** Stable 1.0.16 remains supported. This checkpoint changes shared validation and mutation boundaries, not the public package listing.

## Reliability changes

- All built-in batch items are schema-preflighted before any runs, including continue-on-error batches. Action-specific required arguments are enforced before dispatch and exposed through project.schema action_requirements. Presence validation is not a promise of valid runtime state; handlers still validate types, permissions, identity, plans and SDK behavior.
- Native integer arguments declare Int32 bounds where applicable; log sequence cursors retain Int64. Untyped extension arguments are not blanket-narrowed. Serialized primitive edits reject implicit string coercion; reference clearing retains explicit JSON null.
- Reject Windows device names, ambiguous path aliases and unsafe path segments consistently for source and asset operations. Remote scene writes are refused in Prefab Mode; preview objects are excluded. Object deletion requires explicit confirm=true. Same-scene reparenting/reference restrictions, protected identity/prefab/Udon fields and Undo boundaries reduce accidental mutations.
- Generic asset trash retains existing dependency scanning and can require an expected_revision supplied by preview. Dirty-reference evidence fails closed; generated objects receive diagnostics, not a blanket exemption. Back up individual assets and recheck before trash. Folder cleanup remains separate.
- Udon source writes validate queue capacity and active receipts before writing. An unexpected post-write queue failure reports source_written_import_unconfirmed, including the written SHA, instead of inviting blind replay. Pending imports and compile operations respect permission and editor-state gates; explicit compile queues expire rather than wait indefinitely.
- Udon attach validates its target before program preparation, rejects ambiguous proxies and defers compilation only with current permissions. Inspect is a serialized proxy snapshot rather than a hidden CopyUdonToProxy mutation. Runtime dispatch requires stable unpaused Play Mode.
- Managed Udon teardown: udonsharp.cleanup_preview identifies an exact source/program pair and an actually linked canonical generated program, if present, using the SDK's public non-refreshing getter. It scans saved external dependencies and dirty live references, binds identities and current domain/scene into a reviewed token, and refuses unverified cases. udonsharp.cleanup requires the token, source permission, confirm=true and reviewed_code_references=true. Manual code/dynamic-reference review is essential; AssetDatabase dependencies are not a proof of absence of arbitrary code references. Only managed Assets/ProjectBridge scripts are eligible. Verified raw backups precede a grouped Unity trash operation. Partial results are reported, never automatically replayed or rolled back. Version control providers may affect trash retention. Preserve backups.
- Compilation/Play entry remain project-wide operations. Test in a separate project or backed-up clone; a disposable scene is not isolation.

## Scope and outstanding qualification

Catalog/dispatch inventory covers all 43 groups; focused source review and changes cover shared RPC, argument schemas, batching, asset/scene mutation, import receipts, compilation and Udon lifecycle. Existing avatar, optional integrations, geometry, terrain, lighting, runtime observations and networked download paths retain their own native guards. This is not a formal proof of every action branch, nor a full native SDK compatibility audit. No live project has been touched by this checkpoint. Portable and static qualification must pass at the exact sealed commit. Unity semantic compilation, Edit Mode fixtures and real SDK workflows remain required.

## Native QA in a separate project or backed-up clone

1. Verify missing and wrong-type later batch calls cause zero mutations; verify valid batches preserve existing stop/continue runtime semantics.
2. Exercise ID/path/global ID alternatives, explicit-null component references, protected fields, delete confirmation, Undo, cross-scene and Prefab Mode rejection.
3. Review dirty generated and unresolved references, stale asset revisions, live and saved references, and verified backup receipts.
4. Use only disposable managed Udon scripts: attach, inspect, revoke permissions before queued compile, test active job conflicts, and preview cleanup with/without dependent scene objects or code references. Confirm exact group cleanup and test stale plan rejection. Inspect partial failure reporting without replay.
5. Exercise existing alpha.1 collider, ambient zones, cubemap, teleport and observation regressions. Confirm stable listing is unchanged.

Avatar maturity, broader usability/performance/recovery and comprehensive live qualification remain subsequent development stages. No release or tag is created by the qualification workflow.
