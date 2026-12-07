# TP-MCP

**AI-assisted Unity and VRChat development.**

Connect Claude Desktop (Windows), Claude Code, Codex, Cursor, VS Code, Copilot and compatible MCP clients to the Unity Editor to create, edit and test worlds and avatars.

## 1.0.4 — AI-first authoring

For AI scene builds use `author.build` with shared `defaults`, `items`, optional `pattern` and `ref`; `author.validate` performs a nonmutating preflight. Mutations and scene/prefab/mesh pages now favor compact results; opt into `response_detail: full` or supported `fields` as needed. Use exact hierarchy paths or verified saved-scene global IDs, and guard transient IDs with `expected_domain`. Reconnect after updating tool schemas. Sketchfab GLB downloads default to your existing personal API token; optional OAuth is available. Unity import requires a compatible locally installed glTF importer. Live download qualification is pending; never send credentials to an MCP client. Live Unity and Claude validation is pending; save and back up your project before updating.

## Get started

1. Open your Unity 2022.3 project.
2. Go to **Tools → TP-MCP → Control Center**.
3. Open **Connections**, choose your client, close it and configure its local settings. Existing config is backed up. Claude Desktop on Windows uses the bundled PowerShell stdio adapter; no external package is downloaded. For alternate profiles, select the actual configuration file. Restart the client and verify project.status.
4. Reconnect the client after upgrading or changing extension access.

Optional integrations require their own installed packages. TP-MCP does not install them automatically.

## Safety

Back up your project before enabling automated edits. Keep the private connection URL secret. Trusted C# and installed extensions run with full Unity Editor privileges and are not sandboxed. Client confirmation flags are not independent human approval.

## Documentation

- [Installation and troubleshooting](https://github.com/timingplanet/TP-MCP/blob/main/docs/INSTALL.md)
- [Lighting integrations](https://github.com/timingplanet/TP-MCP/blob/main/docs/LIGHTING.md)
- [Technical and security documentation](https://github.com/timingplanet/TP-MCP/blob/main/docs/TECHNICAL.md)
- [Releases](https://github.com/timingplanet/TP-MCP/releases)
- [Report an issue](https://github.com/timingplanet/TP-MCP/issues)

Created and maintained by TimingPlanet with development assistance from ChatGPT, Claude and Codex. MIT licensed.
