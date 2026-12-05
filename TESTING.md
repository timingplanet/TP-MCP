# 0.20.1 targeted live qualification

0.20.1 is a narrow hardening patch on 0.20.0. Qualify only what changed, plus a short regression. The 0.20.0 items that remain open (extension invocation, isolated bake, trusted C# references, explicit compile tracking) are still described in [docs/archive/0.20.0-TESTING.md](docs/archive/0.20.0-TESTING.md); run them in the same session if not yet done, but do not repeat full audits.

Use the existing disposable `MCP avatar test` project and the saved clean TPInfraBaseline scene. Upgrade the package in place (no second copy). Re-add the client connection and start a new client session. Verify `project.status` reports version `0.20.1` and the expected project folder before anything else. Never paste the private endpoint into a report.

## 1. Compile and upgrade integrity

1. After upgrading, confirm the console has **no compiler errors or new warnings from TP-MCP** (the `AssemblyBuilder` obsolete warning in `AdvancedCode.cs`, if present, is pre-existing — record it).
2. Confirm the existing token, port, permissions and Codex configuration were preserved (the endpoint did not change, Permissions toggles kept their values, extension and trusted C# opt-ins are off after the reload as before).
3. `tools/list` still has exactly the 35 built-in tools (`tests/Test-Bridge.ps1` checks this). `lighting`'s description now points to `environment.start_bake`.

## 2. EditMode tests in Unity

1. Make sure `com.unity.test-framework` is present (Package Manager > Unity Registry). If the TP-MCP tests do not appear in Window > General > Test Runner > EditMode, add `"testables": ["com.timingplanet.projectbridge"]` to `Packages/manifest.json` (record whether this was needed — it tells us how VCC-installed packages behave).
2. Run all tests under `TimingPlanet.ProjectBridge.Editor.Tests`. Expected: all pass (87 run under Mono outside Unity, plus 3 `CatalogTests` that need the real catalog: 90 total, counting each `TestCase` separately).
3. Confirm the tests did not create assets, change `~/.codex/config.toml`, or dirty the scene.
4. Then remove `testables` again if you added it, and confirm the test assembly disappears without errors (ordinary users do not need it).

## 3. Background responsiveness (the main 0.20.1 change)

Use `tests/Test-Responsiveness.ps1` (read-only: `project.status` and `GET health`). Run it four times, one per editor state, with the same `-Count` (default 20). The script gives you 10 seconds after start to put Unity into the state under test; do not touch Unity while it runs.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\Test-Responsiveness.ps1 -Label foreground
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\Test-Responsiveness.ps1 -Label unfocused
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\Test-Responsiveness.ps1 -Label minimized
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\Test-Responsiveness.ps1 -Label throttled
```

- **foreground**: keep the Unity window focused (do not click into it during the run; just leave it focused).
- **unfocused**: focus the PowerShell/Codex window; Unity visible but in the background.
- **minimized**: minimize Unity.
- **throttled**: in Unity Preferences > General, note the current *Interaction Mode*, set it to the lowest-frequency option available (e.g. *Monitor Refresh Rate* or a *Custom* setting with a long frame time), then run with Unity unfocused. **Restore the original Interaction Mode afterwards.** TP-MCP never changes this setting itself; you change it temporarily for the test.

For each run report: `outcomes`, client median/max round trip, `server_queue_wait_ms` (especially `by_source`: `wake` vs `update`), the `editor_wake` block (`main_thread_callback`, `windows_thread_message`, counters), and the two deltas.

**Pass criteria (proposed; tell us if the numbers say otherwise):**
- Zero `canceled_before_start` and zero `result_unknown` in all four states.
- Foreground and unfocused median client round trip under ~250 ms.
- Minimized/throttled: no cancellations; record medians even if higher.
- `editor_wake.main_thread_callback` is `true` and `callbacks_run` increases. If most samples have source `update` rather than `wake` in background states, the callback is not what is waking Unity — report that; it is the key evidence for the design.

**Comparison:** if time allows, repeat the *unfocused* and *minimized* runs with 0.20.0 installed (same script; the version check will throw, so temporarily edit the expected version in your local copy only). That separates "0.20.1 improved it" from "it was never a problem on this machine".

## 4. Transport diagnostics

The responsiveness script also probes:
- `origin_probe`: must be `HTTP 403 browser_origin` (JSON body, no token or headers echoed).
- `localhost_probe`: record the status. `200` means a `localhost` URL reached TP-MCP. `400` means Unity's HTTP stack rejected the `localhost` host header before TP-MCP saw it (expected per CHANGELOG analysis). `-1` means connection refused (e.g. `localhost` → `::1`). All three are acceptable; we need the actual value to finalize documentation.

Also confirm a normal request with the copied `127.0.0.1` endpoint is unaffected.

## 5. Bake gate wording (no bake required)

With the clean baseline scene open, call `environment` `start_bake` with **no** `allow_lighting_changes` and confirm it still rejects (as in 0.20.0). With a second normal scene additively loaded, confirm the multi-scene rejection message is unchanged. An invalid scene handle cannot be produced deliberately; this path is covered by code review only.

## 6. Extension diagnostics (quick)

If the earlier disposable duplicate-extension fixture is still available, enable extensions and confirm the Integrations/Permissions issue list now shows `Duplicate tool name ext_… excluded; declared by <Type>.<Method>, <Type>.<Method>`, and that malformed declarations show `Type.Method [ext_name]: reason`. Otherwise skip; registration behavior itself is covered by EditMode tests.

## 7. Short regression

Run `tests/Test-Bridge.ps1` (no mutation switches) and `tests/Test-Reload.ps1` once. Trigger one domain reload (e.g. touch a script) while `Test-Responsiveness.ps1 -Count 40` is running in the unfocused state; expect individual `canceled_before_start` or HTTP 503 during the reload, **no** `result_unknown`, and recovery afterwards. Return to Edit Mode, the saved baseline, and report remaining generated assets, warnings and limitations.
