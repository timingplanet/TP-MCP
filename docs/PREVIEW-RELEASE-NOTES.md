# TP-MCP 1.0.0-rc.1

The feature-frozen release candidate for TP-MCP 1.0, a native C# MCP bridge for AI-assisted Unity and VRChat development.

## Highlights

- 35 grouped MCP tools for scene, object, asset, prefab, world, avatar, UdonSharp and editor workflows.
- Control Center with client configuration, permissions, asset library, lighting, integrations and updates.
- Optional ProBuilder, Poly Haven, Sketchfab discovery, Modular Avatar, VRCFury, Bakery, VRC Light Volumes and AudioLink integrations.
- Local loopback transport with a private endpoint, configurable permissions and bounded request handling.
- Unity-compatible EditMode fixtures, including the transport test compatibility fix discovered during VCC testing.

## Installation

Use Unity 2022.3 LTS. For VRChat-specific functionality, install the appropriate SDK. Download the package-root ZIP, extract it, and select package.json in Unity Package Manager. For VCC testing, enable prereleases and use the preview repository once the RC is listed. Close Unity and back up the project before upgrades. Keep only one installation of TP-MCP.

## Known limitations

Optional integrations depend on their own installed packages and supported APIs. Sketchfab is discovery-only. Direct Light Volumes atlas/shadow actions are disabled; Bakery probe-only completion can require local review. Runtime AudioLink response, processed merged avatar FX, and some optional bake and extension lifecycle paths are not fully qualified. Trusted C# and extensions are not sandboxed; keep these off unless you trust the client and the code. Back up project data before automated writes. This is a prerelease for final compilation, EditMode, smoke, installation and upgrade testing. Stable VCC distribution is not yet available. No claim of exhaustive optional-feature qualification.

[Installation guide](https://github.com/timingplanet/TP-MCP/blob/main/docs/INSTALL.md) · [Security and technical details](https://github.com/timingplanet/TP-MCP/blob/main/docs/TECHNICAL.md) · [Release evidence](https://github.com/timingplanet/TP-MCP/blob/main/RELEASE-GATES.md)
