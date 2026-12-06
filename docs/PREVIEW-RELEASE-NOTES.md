# TP-MCP 0.22.3 Preview

This preview combines expanded VRChat lighting integrations with a cleaner, single Control Center.

## Highlights

- Compact grouped navigation, dedicated Lighting page, unified Poly Haven and Sketchfab library, and consistent blue-gray/teal styling.
- Optional Bakery lighting authoring, tracked lightmap and reflection-probe baking.
- Optional VRC Light Volumes authoring and Unity Progressive volume baking, plus AudioLink prefab and volume configuration.
- Improved trusted C# compilation references and local HTTP request limits.
- Easier installation, clearer permissions and update information, and Windows/Linux automated validation.

## Install

Download the package ZIP (not the automatic source archive), extract it, and select its package.json in Unity Package Manager using Add package from disk. Open Tools → TP-MCP → Control Center and reconnect your MCP client. Back up your project before upgrading; close the old Classic window before replacing an earlier version.

## Preview limitations

This is a preview, not a stable 1.0 release. Earlier builds received live lighting and trusted C# tests; the final package requires focused Unity qualification. Bakery probe-only completion may require local review, direct Light Volumes atlas/shadow operations are disabled, and runtime AudioLink response is not qualified. Sketchfab discovery does not download models. VCC distribution is not yet available. Optional packages are not bundled.

[Installation guide](https://github.com/timingplanet/TP-MCP/blob/main/docs/INSTALL.md) · [Lighting guide](https://github.com/timingplanet/TP-MCP/blob/main/docs/LIGHTING.md) · [Release evidence](https://github.com/timingplanet/TP-MCP/blob/main/RELEASE-GATES.md)
