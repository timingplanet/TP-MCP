# TP-MCP

**AI-assisted Unity and VRChat development.**

TP-MCP connects Claude Desktop, Claude Code, Codex, Cursor, VS Code, Copilot and other compatible MCP clients to the Unity Editor, allowing them to create, edit and test worlds and avatars directly in your project.

Built in native C#, free and open source. No separate bridge server required.

[Download TP-MCP](https://github.com/timingplanet/TP-MCP/releases) · [Changelog](CHANGELOG.md) · [Report an issue](https://github.com/timingplanet/TP-MCP/issues)

## Features

- Create and edit Unity scenes, objects, materials, prefabs and animations.
- Build VRChat worlds with interactive UdonSharp scripts, UI and networking components.
- Configure avatars, expression menus, FX layers, PhysBones and Contacts.
- Build editable geometry with ProBuilder.
- Import assets from Poly Haven and search Sketchfab.
- Work with optional integrations including Modular Avatar, VRCFury and AudioLink.
- Inspect, test and troubleshoot your project directly through MCP.

## Installation

Requires Unity 2022.3 LTS. Install the VRChat SDK for VRChat-specific features.

1. Download the package ZIP from [Releases](https://github.com/timingplanet/TP-MCP/releases) and extract it.
2. In Unity, open **Window → Package Manager → + → Add package from disk**.
3. Select the extracted `package.json`.
4. Open **Tools → TP-MCP → Control Center**.
5. Use **Connections** to configure your chosen MCP client. See the installation guide for platform and transport details.

[Full installation guide](docs/INSTALL.md)

## Project status

[TP-MCP 1.1.0](https://github.com/timingplanet/TP-MCP/releases/tag/v1.1.0) is the current published stable version. The [stable VCC repository](https://timingplanet.github.io/TP-MCP/index.json) and [preview repository](https://timingplanet.github.io/TP-MCP/preview/index.json) remain separate; see the installation guide. The 1.1.0 stable release preserves the native-qualified beta.8 implementation. Cumulative native action coverage is 331/333 passing with no confirmed failures, one partial and one environment-blocked action. Final stable package smoke passed with zero Unity compilation errors or warnings, version 1.1.0 and all 43 built-in tool groups. The project is now in maintenance mode. Unity 2022 bake cancellation can remain indeterminate, and VRChat artifact-size qualification requires a genuine locally built artifact.

Some integrations have limitations; see the [lighting guide](docs/LIGHTING.md) and [technical documentation](docs/TECHNICAL.md).

## Security

TP-MCP runs locally with configurable permissions. Keep your connection URL private. Trusted C# and custom extensions are not sandboxed and should only be enabled when needed. Back up your project before allowing automated edits.

## Credits

Created and maintained by [TimingPlanet](https://github.com/timingplanet), with development assistance from ChatGPT, Claude and Codex. See [contributors](CONTRIBUTORS.md).

Licensed under the [MIT License](LICENSE).
