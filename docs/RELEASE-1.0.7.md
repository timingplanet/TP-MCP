# TP-MCP 1.0.7 — Bakery workflow repair

Improves Bakery lighting reliability, deferred bake dispatch and bulk light creation.

## Highlights

- Bakery jobs now use the same event-driven main-thread deferred pump as imports. Status includes dispatch route, queue wait, vendor invocation and return times when observed. Expired or unsafe jobs never automatically replay. Saved clean scene, exact scene, job identity and overwrite confirmation remain required.
- lighting_add now applies supplied allowlisted settings during creation rather than silently ignoring them.
- copy_unity_light=true copies numeric color and intensity from a matching existing Unity Point/Directional light; explicit settings override. It does not guarantee equivalent rendered brightness and never changes Unity light bake mode or disables the light.
- lighting_add_many accepts 1–128 unique GameObject target_ids and a single Bakery kind, settings and optional copy_unity_light. One Undo group with compact IDs. Existing components are refused. Vendor callbacks may have effects outside Undo.
- General integrations batch remains prohibited; use the new dedicated action.

## Upgrade and validation

Save and close Unity, update via VCC, reopen Unity and reconnect your MCP client. Inspect bakery_status and check the exact scene and job ID before retrying an expired request. Do not restart a bake with unknown outcome. Spotlight conversion and actual background Bakery execution remain unqualified. CI does not run Unity or Bakery.
