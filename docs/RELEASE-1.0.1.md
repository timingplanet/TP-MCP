# TP-MCP 1.0.1 — Client Compatibility Update

Simplifies setup for multiple MCP clients with built-in configuration tools.

## Highlights

- Claude Desktop (Windows): bundled local stdio adapter, using Windows PowerShell. No npm, Node.js, external bridge or public endpoint.
- Dedicated automatic configuration for Claude Code, Cursor, VS Code and local Copilot, alongside existing Codex setup.
- Backups and conservative configuration merging; alternate JSON profiles and manual configuration remain available.
- Existing 35 tools, Unity permissions, package identity and scene workflows unchanged.

## Upgrade and validation

Windows and Linux source CI passed, including portable C# configuration tests and Windows mock-loopback adapter tests. Live Claude Desktop and other newly supported client sessions still require qualification. The bundled desktop adapter is Windows-only.

Upgrade through the stable VCC repository, or install the package-root ZIP. In Unity open Tools → TP-MCP → Control Center → Connections, fully close your chosen assistant, configure it, then reopen it. Keep the endpoint and backups private.

[Installation guide](https://github.com/timingplanet/TP-MCP/blob/main/docs/INSTALL.md) · [Release evidence](https://github.com/timingplanet/TP-MCP/blob/main/RELEASE-GATES.md)
