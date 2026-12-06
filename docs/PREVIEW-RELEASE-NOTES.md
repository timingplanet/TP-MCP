# TP-MCP 0.22.4 Preview

A compatibility patch for the Unity EditMode test assembly discovered during the first VCC installation. The test fixtures no longer depend on NUnit's newer asynchronous assertion API; oversized, malformed and stalled request-body coverage remains intact. A test stream member hiding warning is also corrected.

No runtime MCP, transport, permissions, UI or optional integration behavior changes from 0.22.3.

## Install

Upgrade from the TP-MCP preview repository in Creator Companion once its listing includes 0.22.4, or extract the package ZIP and select its package.json in Unity Package Manager. Close Unity and back up your project before changing package versions. Do not install a second copy alongside a VCC-managed package.

## Preview limitations

The fix still needs live Unity compilation and EditMode qualification. The 0.22.3 read-only wire smoke passed; the new version needs its own focused smoke. VCC installation, upgrade and rollback remain under qualification. Bakery probe-only completion may require local review; direct Light Volumes atlas/shadow actions are disabled; runtime AudioLink and merged avatar FX are not fully qualified. Sketchfab discovery does not download models.

[Installation guide](https://github.com/timingplanet/TP-MCP/blob/main/docs/INSTALL.md) · [Release evidence](https://github.com/timingplanet/TP-MCP/blob/main/RELEASE-GATES.md)
