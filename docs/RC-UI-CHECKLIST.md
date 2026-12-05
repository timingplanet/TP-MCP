# RC Control Center review

0.22.1 source candidate. The maintainer rejected the first 0.22.0 rendered layout: the 579-pixel screenshot showed dropdown navigation and excessive vertical stacking, unlike the illustrative layout. The revised source keeps the sidebar at widths >=400 logical pixels, narrows it below 700, uses neutral colors and tighter outlined cards, and removes the duplicated full-width server panel. Visual acceptance remains pending. The prepared 0.21.0 preview remains unchanged. This is a UI-only milestone, not a final release candidate or a claim of visual qualification.

## Navigation

- Workspace: Overview, Connections, Tools.
- Create: Asset library (Poly Haven / Sketchfab), Lighting, Integrations.
- Manage: Permissions, Activity, Updates, Settings.
- Narrow windows below 400 logical pixels use a page selector instead of a sidebar; wider windows retain grouped navigation. Resize without recreating page controls.
- Notices remain visible outside the scrolling page and can be dismissed. The header describes local server state, not client connection status.

## Focused Unity acceptance checklist

1. Compile in Unity 2022.3.22f1; inspect Console. Verify menu, classic fallback and 35 built-in tools.
2. Open every page at 320, 400, 480, 579, 620, 800 and 1200 logical pixels, both docked and floating. Check light/dark themes, focus, keyboard navigation, scroll, text wrapping and no clipped controls. Resize across the breakpoint with unsaved search text.
3. Overview: start/stop server; configure client; inspect project identity. Connections: default approval stays off, copy operations work, token is not displayed, cancel rotation and configuration dialogs without side effects.
4. Tools: filter, search, select a tool, copy schema. Integrations must not be classified as an extension.
5. Asset library: switch providers; search Poly Haven, paginate, select job, review plan and cancel download/import; test existing job selection and notices. Sketchfab: optional credential foldout, masked token field, search, metadata, next page and auth test. Verify disabled providers cannot initiate requests. No Sketchfab download claim.
6. Lighting: inspect package availability, clean/dirty scene readiness and tracked Bakery status; refresh after changes. Preserve existing uncertain-result review guard. Do not launch new bakes solely for UI testing.
7. Permissions: dependent toggles and confirmation dialogs; confirm disabled trusted features cannot be enabled without the existing local gates. Activity: inspect, copy diagnostics, clear. Updates: check GitHub status and checksum action, planned VCC links clearly marked unhosted. Settings: change port only while stopped, copy setup diagnostics.
8. Follow-up regressions: paginate an MCP-originated Sketchfab search using a nondefault limit and downloadable=false; return to its original results through the job selector after inspecting metadata. Disable Poly Haven and scene writes with ready jobs present; plan/pagination/download/import controls must reflect available permissions, while discard remains usable. Test explicit Apply port (dashboard) and delayed port input (classic), including invalid values and a recovering server. Check that automatic approval is clearly indicated and reset when navigating away. Open/close the dashboard repeatedly and verify foldouts survive ordinary refresh.
9. Verify that the old 0.21.0 package, public releases and draft assets are unaffected. Record screenshots of narrow/wide layouts and actual defects, not mockups. No need to repeat full Worlds or Avatar QA unless a regression is observed.

## Boundaries

No RPC tools, authorization rules, asset operations, optional vendor APIs or transport paths are changed by the dashboard refactor. The server version and manifest are bumped together to distinguish this unpublished package from the prepared 0.21.0 bytes. Source guards are not Unity API compilation or visual verification.

## One consolidated release smoke
Use a disposable project in idle Edit Mode with the exact candidate installed. From the full source checkout on Windows, run the following; the endpoint prompt is masked.

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\tests\Test-ReleaseSmoke.ps1 -ExpectedVersion 0.22.1
```

To qualify the already prepared 0.21.0 ZIP with this newer test script, explicitly pass `-ExpectedVersion 0.21.0`. The test checks the live MCP identity/catalog, health, optional lighting readback and malformed-request rejection without project writes. It is not a Unity compilation test, saturation/slow-body stress test, bake test, or full UI check. Existing deeper scripts accept the same version override; their default is the source manifest version. Run mutation switches only in a disposable project with explicit permission. Record only redacted PASS/FAIL output; never share the endpoint.
