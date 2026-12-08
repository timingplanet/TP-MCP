# TP-MCP 1.0.5 — Unity compilation hotfix

Fixes two Unity compiler errors reported after updating to 1.0.4:

## Fixes

- PolyHavenOps.cs: CS0266, explicitly cast cloned JObject data.
- ToolCatalog.cs: CS0136, avoid conflicting local variable names in component inspection.

## Upgrade and validation

The secondary missing editor test assembly error may resolve when compilation succeeds. All 1.0.4 functionality is retained. Save and close Unity, update via VCC, reopen Unity and restart your MCP client. Live Unity compilation has not yet been independently confirmed.
