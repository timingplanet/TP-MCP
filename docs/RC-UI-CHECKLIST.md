# RC Control Center review

0.22.3 source candidate. Maintainer screenshots show the 0.22.2 Overview and Asset library rendering in Unity with restored blue-gray/teal colors, compact sidebar and no Classic footer button. The native dropdowns and text fields still differ from the dashboard palette; 0.22.3 styles their existing input containers, focus outlines and labels without replacing native Unity controls or changing the Overview layout. Live confirmation of this final control styling and remaining pages is pending. The prepared 0.21.0 preview remains unchanged.

## Navigation

- Workspace: Overview, Connections, Tools.
- Create: Asset library (Poly Haven / Sketchfab), Lighting, Integrations.
- Manage: Permissions, Activity, Updates, Settings.
- Narrow windows below 400 logical pixels use a page selector instead of a sidebar; wider windows retain grouped navigation. Resize without recreating page controls.
- Notices remain visible outside the scrolling page and can be dismissed. The header describes local server state, not client connection status.

## Focused Unity acceptance checklist

1. Compile in Unity 2022.3.22f1; inspect Console. Verify both current and legacy menu paths open the same dashboard, no Classic Control Center entry remains, and all 35 built-in tools are available. Close any old Classic window before upgrading.
2. Open every page at 320, 400, 480, 579, 620, 800 and 1200 logical pixels, both docked and floating. Check light/dark themes, field contrast, focus outlines, editable text/caret, dropdown menus, disabled states, keyboard navigation, scroll, text wrapping and no clipped controls. Resize across the breakpoint with unsaved search text.
3. Overview: start/stop server; configure client; inspect project identity. Connections: default approval stays off, copy operations work, token is not displayed, cancel rotation and configuration dialogs without side effects.
4. Tools: filter, search, select a tool, copy schema. Integrations must not be classified as an extension.
5. Asset library: switch providers; search Poly Haven, paginate, select job, review plan and cancel download/import; test existing job selection and notices. Sketchfab: optional credential foldout, masked token field, search, metadata, next page and auth test. Verify disabled providers cannot initiate requests. No Sketchfab download claim.
6. Lighting: inspect package availability, clean/dirty scene readiness and tracked Bakery status; refresh after changes. Preserve existing uncertain-result review guard. Do not launch new bakes solely for UI testing.
7. Permissions: dependent toggles and confirmation dialogs; confirm disabled trusted features cannot be enabled without the existing local gates. Activity: inspect, copy diagnostics, clear. Updates: check GitHub status and checksum action, planned VCC links clearly marked unhosted. Settings: change port only while stopped, copy setup diagnostics.
8. Follow-up regressions: paginate an MCP-originated Sketchfab search using a nondefault limit and downloadable=false; return to its original results through the job selector after inspecting metadata. Disable Poly Haven and scene writes with ready jobs present; plan/pagination/download/import controls must reflect available permissions, while discard remains usable. Test explicit Apply port, including invalid values and a recovering server. Check that automatic approval is clearly indicated and reset when navigating away. Open/close the dashboard repeatedly and verify foldouts survive ordinary refresh.
9. Verify that the old 0.21.0 package, public releases and draft assets are unaffected. Record screenshots of narrow/wide layouts and actual defects, not mockups. No need to repeat full Worlds or Avatar QA unless a regression is observed.

## Boundaries

No RPC tools, authorization rules, asset operations, optional vendor APIs or transport paths are changed by the dashboard refactor. The server version and manifest are bumped together to distinguish this unpublished package from the prepared 0.21.0 bytes. Source guards are not Unity API compilation or visual verification.

## One consolidated release smoke
Use a disposable project in idle Edit Mode with the exact candidate installed. From the full source checkout on Windows, run the following; the endpoint prompt is masked.

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\tests\Test-ReleaseSmoke.ps1 -ExpectedVersion 0.22.3
```

To qualify the already prepared 0.21.0 ZIP with this newer test script, explicitly pass `-ExpectedVersion 0.21.0`. The test checks the live MCP identity/catalog, health, optional lighting readback and malformed-request rejection without project writes. It is not a Unity compilation test, saturation/slow-body stress test, bake test, or full UI check. Existing deeper scripts accept the same version override; their default is the source manifest version. Run mutation switches only in a disposable project with explicit permission. Record only redacted PASS/FAIL output; never share the endpoint.
