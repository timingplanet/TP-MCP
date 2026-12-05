# TP-MCP 0.21.0 Preview

This preview expands Unity and VRChat lighting workflows while improving local server reliability and release packaging.

## Highlights

- Optional Bakery lighting authoring, lightmap and reflection-probe baking.
- Optional VRC Light Volumes authoring and Unity Progressive volume baking.
- AudioLink prefab and light-volume configuration.
- Improved trusted C# compilation references and local HTTP request limits.
- Windows and Linux automated behavioral and packaging checks.

## Install

Download the package ZIP below, extract it, and select its package.json in Unity Package Manager using Add package from disk. Open Tools → TP-MCP → Control Center and reconnect your MCP client. Back up your project before upgrading.

## Preview limitations

Earlier 0.21.0 builds received live Unity lighting and trusted C# qualification; the final package requires a focused Unity smoke test. Bakery probe-only completion tracking may require local review, direct Light Volumes atlas/shadow operations are disabled, and runtime AudioLink response is not qualified. Sketchfab downloads are not supported. VCC distribution is not yet available. No optional package is bundled.

See the [installation guide](https://github.com/timingplanet/TP-MCP/blob/main/docs/INSTALL.md), [lighting guide](https://github.com/timingplanet/TP-MCP/blob/main/docs/LIGHTING.md) and [release evidence](https://github.com/timingplanet/TP-MCP/blob/main/RELEASE-GATES.md).
