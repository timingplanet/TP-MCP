# Codex prompt — TP-MCP 0.20.1 live qualification

Paste everything below the line into Codex.

---

You are qualifying **TP-MCP 0.20.1**, a narrow hardening patch on 0.20.0, in a live Unity 2022.3.22f1 editor. Work in the existing disposable `MCP avatar test` project, starting from the saved clean `TPInfraBaseline` scene. Do not create new projects, upload, publish, or modify package source. Never print, paste or store the private MCP endpoint. Do not repeat full Worlds/Avatar audits. Report evidence, not conclusions: when something is inferred rather than observed, say so.

The full procedure is in `TESTING.md` in the source archive; follow it in order and use the scripts it names. Summary of what must be established:

1. **Compile and upgrade integrity.** Upgrade the package in place. Report every compiler error or warning that mentions TP-MCP (an `AssemblyBuilder` obsolete warning is pre-existing; record it anyway). Confirm the endpoint, port, Permissions toggles and Codex config survived the upgrade, that `project.status` reports 0.20.1 and the right project folder, and that a fresh `tools/list` has exactly 35 built-in tools. Run `tests/Test-Bridge.ps1` without mutation switches.

2. **EditMode tests in Unity.** Run the `TimingPlanet.ProjectBridge.Editor.Tests` assembly in Test Runner > EditMode. Expected: 90 cases, all passing. Record whether `"testables": ["com.timingplanet.projectbridge"]` had to be added to `Packages/manifest.json`, then remove it if you added it. Confirm that no assets, scene changes or Codex config changes resulted.

3. **Background responsiveness (primary goal).** Run `tests/Test-Responsiveness.ps1` four times with labels `foreground`, `unfocused`, `minimized` and `throttled`. For `throttled`, note the current Unity Preferences > General > Interaction Mode, temporarily select the lowest-frequency mode, run with Unity unfocused, then **restore the original setting**. Paste each JSON summary in full. Highlight `outcomes`, the client median/max, `server_queue_wait_ms.by_source` (`wake` vs `update`), `editor_wake`, and the `canceled_before_start` and `result_unknown_after_start` deltas. Proposed pass bar: zero pre-start cancellations and zero unknown results in every state, and foreground/unfocused medians under about 250 ms. If time allows, repeat the unfocused and minimized runs on 0.20.0 for comparison. To do that, change only the expected version string in a local copy of the script.

4. **Transport diagnostics.** From the same script, report `origin_probe` (expected: HTTP 403 `browser_origin`) and the exact `localhost_probe` status (200, 400 or -1 are all acceptable; we need the real value). Confirm that the copied `127.0.0.1` endpoint is unaffected.

5. **Bake gate wording.** With the clean baseline scene, confirm that `environment.start_bake` without `allow_lighting_changes` is still rejected. With a second normal scene loaded additively, confirm the multi-scene rejection is still there. Do not bake.

6. **Extension diagnostics.** Only if the earlier disposable duplicate fixture still exists: enable extensions and confirm that issues list `Duplicate tool name ext_… excluded; declared by <Type>.<Method>, <Type>.<Method>` and that malformed declarations show `Type.Method [ext_name]: reason`. Otherwise skip.

7. **Short regression.** Run `tests/Test-Reload.ps1` once. Trigger one domain reload while `Test-Responsiveness.ps1 -Label reload -Count 40` runs with Unity unfocused. Expected: transient `canceled_before_start` or HTTP 503/-1 during the reload, **no** `result_unknown`, and recovery afterwards.

8. **Still-open 0.20.0 gates.** If they have not been completed yet, also run the archived `docs/archive/0.20.0-TESTING.md` items for extension invocation and fallback, isolated bake, trusted C# references, and explicit compile tracking.

Finish by returning to Edit Mode and the saved baseline. Report remaining generated assets, console warnings, the restored Interaction Mode, and a short pass/fail/unknown table for items 1–8.
