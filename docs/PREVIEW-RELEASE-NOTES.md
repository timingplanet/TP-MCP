# TP-MCP 1.0.0

The first stable release of TP-MCP, a native C# MCP bridge for AI-assisted Unity and VRChat development.

## Highlights

- 35 grouped MCP tools for scene, object, asset, prefab, world, avatar, UdonSharp and editor workflows.
- Control Center with client configuration, permissions, asset library, lighting, integrations and updates.
- Optional ProBuilder, Poly Haven, Sketchfab discovery, Modular Avatar, VRCFury, Bakery, VRC Light Volumes and AudioLink integrations.
- Local loopback transport with a private endpoint, configurable permissions and bounded request handling.
- Unity-compatible EditMode tests, including corrected Bakery dispatch expiry coverage.

## Installation

Use Unity 2022.3 LTS and the appropriate VRChat SDK for VRChat-specific features. Install from the package-root ZIP using Unity Package Manager, or use the stable VCC repository once its verified listing is deployed: https://timingplanet.github.io/TP-MCP/index.json. Close Unity and back up the project before upgrades. Keep only one installation of TP-MCP. For disk-to-VCC migration or stale compiled versions, see the installation guide.

## Qualification and limitations

The RC passed live core editing, discovery, health, guarded error handling, assembly reload recovery and tagged wire smoke. The maintainer reported all TP-MCP EditMode tests green after correcting a stale Bakery timeout expectation. This release retains the RC runtime apart from its version constant. The final 1.0.0 package passed Windows/Linux CI; the maintainer approved publication without repeating the stable-version Unity smoke test. Stable VCC installation is not yet independently qualified. Optional integrations require their own installed packages. Sketchfab is discovery-only; direct Light Volumes atlas/shadow actions are disabled; Bakery probe-only completion can require local review. Runtime AudioLink response, processed merged avatar FX and some optional bake/extension paths remain incompletely qualified. Trusted C# and extensions are not sandboxed. Back up projects before automated writes. See release evidence for the scope of testing; no claim of exhaustive qualification.

[Installation guide](https://github.com/timingplanet/TP-MCP/blob/main/docs/INSTALL.md) · [Security and technical details](https://github.com/timingplanet/TP-MCP/blob/main/docs/TECHNICAL.md) · [Release evidence](https://github.com/timingplanet/TP-MCP/blob/main/RELEASE-GATES.md)
