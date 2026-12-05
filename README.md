# TP-MCP

Native C# Model Context Protocol (MCP) server for Unity, focused on VRChat world and avatar development. Independently developed and maintained by TimingPlanet under the MIT license.

## Public preview

TP-MCP 0.20.1 is the first public preview candidate. Earlier versions have undergone extensive live Unity testing; the latest editor responsiveness changes and Unity EditMode tests still require live qualification. This is not a stable 1.0 release.

The initial source import and release assets are being prepared. Once published, packages will be available from [GitHub Releases](https://github.com/timingplanet/TP-MCP/releases).

## Capabilities

- 35 grouped MCP tools for Unity scene and asset authoring.
- VRChat Worlds, UdonSharp, Avatars, animation, expressions, PhysBones and Contacts.
- Optional ProBuilder, Poly Haven, Sketchfab metadata discovery, Modular Avatar, VRCFury, AudioLink and NDMF integrations.
- Editor dashboard, permission controls, recovery diagnostics and GitHub release discovery.
- Optional trusted C# execution and custom extensions.

Unity 2022.3 is the minimum supported version. Not all integration and lighting workflows are fully qualified. TP-MCP does not upload VRChat content.

## Security

TP-MCP runs locally. Keep its private endpoint and access token confidential. Confirmation arguments are accidental-mutation safeguards, not independent human authorization. Trusted C# and installed extensions execute with Unity Editor privileges and are not sandboxed; enable them only for trusted code.

## License

[MIT](LICENSE) — Copyright (c) 2026 TimingPlanet.
