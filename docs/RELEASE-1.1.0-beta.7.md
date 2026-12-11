# TP-MCP 1.1.0-beta.7 — Non-modal workflow recovery

Unpublished candidate. Public stable 1.0.16 and VCC indexes remain unchanged.

Beta.6 live QA reported 329/333 PASS, zero FAIL, two PARTIAL and two BLOCKED. Native ProBuilder prefab and consecutive Test Runner regressions passed. Atlas generation produced a persistent texture, but mandatory local acknowledgement blocked downstream verification. Beta.7 removes this routine human intervention.

- Direct Light Volumes operations observe persistent, identified outputs automatically. Require stable evidence for three seconds; atlas requires changed output identity/hash, shadows require all selected target outputs. Report outputs_observed, not certified vendor completion. A 120-second observation window without adequate evidence reports output_unverified. Unknown receipts no longer freeze unrelated editing, and can be acknowledged through lighting_status with acknowledge=true, confirm=true and the exact expected_job_id. This also recovers a beta.6 pending-review receipt after upgrade. No automatic replay.
- Uncertain Bakery receipts can be acknowledged through bakery_status with the same arguments. No mandatory local review. Known active operations still block concurrent writes.
- packages.acknowledge and test_runner.acknowledge retain exact job identity, permissions and confirmation parameters but remove modal human dialogs.
- Authentication, permission opt-ins, stale-reference checks, Undo/backup behavior and actual active-operation exclusion remain unchanged. Optional dashboard review buttons remain available.
- No new tool groups or action names; one optional integrations acknowledgement argument.

## Targeted native qualification

Upgrade the same disposable Worlds project from beta.6 with its pending atlas receipt. Inspect actual output and use the API acknowledgement, without clicking a review button. Save and reopen the scene to verify persistence. Generate the atlas again from a fixture without a previous atlas (or changed source/output), verify outputs_observed and automatic write-lock release. Run shadow generation, verify real persistent texture outputs and manager collection, and save/reopen. Exercise unknown and unchanged evidence without claiming success; verify exact ID, permissions and no replay after reload. Run VolumeOutputEvidenceRequiresPersistentIdentifiedTextures and the installed API signature fixture. Recheck package and Test Runner recovery with genuine interrupted receipts; no dialogs. Do not fabricate state. Qualify artifact_size on a real local SDK build without uploading. Retain the documented Unity 2022 cancellation evidence limitation. Report cumulative evidence honestly.

No stable release until maintainer approval.
