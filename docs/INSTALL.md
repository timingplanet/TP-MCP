# Install TP-MCP

## Requirements

- Unity 2022.3 LTS (tested with 2022.3.22f1).
- A compatible MCP client, such as Claude Desktop (bundled adapter on Windows), Claude Code, Codex, Cursor, VS Code or local Copilot.
- VRChat SDK for world and avatar features (tested with SDK 3.10.6).

Optional packages such as ProBuilder, Bakery and VRC Light Volumes must be installed separately.

## Install from GitHub

1. Back up your Unity project.
2. Download the package ZIP from [Releases](https://github.com/timingplanet/TP-MCP/releases), not GitHub's automatic source archive.
3. Extract it to a permanent folder.
4. In Unity, open **Window → Package Manager → + → Add package from disk**.
5. Select the extracted `package.json` and wait for compilation.
6. Open **Tools → TP-MCP → Control Center**.

If installing from a source checkout instead, select `com.timingplanet.projectbridge/package.json`.

## Connect your assistant

- Check that Control Center shows the correct project and a listening server.
- Open **Connections**, choose your client, fully close the client, and click its Configure button. The existing configuration is backed up; only `project-bridge` is changed. Use the file chooser for nonstandard profiles or Copy JSON/TOML for custom configurations.
- Reconnect the MCP client and start a new session.
- Ask the assistant to check `project.status` and confirm the project, version and live built-in tool count (43 in 1.1.0-beta.1).

Use the exact private connection URL shown in Unity. Keep its token secret. No external bridge server, Python runtime or separate TP-MCP CLI is required. Multiple Unity projects need distinct listener ports and distinct client configuration entries; stop the server before changing its port.

## Client setup and local transport

| Client | Default configuration | Transport |
| --- | --- | --- |
| Claude Desktop (Windows) | Migrated Claude-Data, legacy MSIX LocalCache, or %APPDATA%/Claude/claude_desktop_config.json | Bundled Windows PowerShell stdio adapter |
| Claude Code | ~/.claude.json (user scope) | HTTP |
| Codex | ~/.codex/config.toml or CODEX_HOME | HTTP |
| Cursor | ~/.cursor/mcp.json | HTTP |
| VS Code | default local Code/User/mcp.json profile | HTTP |
| Copilot | ~/.copilot/mcp-config.json or COPILOT_HOME | HTTP |

Claude Desktop local MCP servers are not cloud connectors. Do not enter a private loopback endpoint into the web connector UI or publish it through a tunnel. Start the Unity listener, choose Configure Claude Desktop, then fully quit and reopen Claude Desktop. The adapter is launched by Claude using the installed package script and Windows PowerShell; it uses a process-only execution policy, no admin rights, network downloads, global policy changes or extra runtimes. It forwards newline-delimited JSON-RPC only to the exact private loopback endpoint, with redirects/proxies disabled. It does not automatically retry an unknown write. TP-MCP checks the known Windows Claude-Data migration directory, then MSIX LocalCache, then roaming; inspect the selected path before confirming. If Claude uses a different configuration path, open its Developer/local MCP settings, locate the actual file and select it from Unity. The bundled desktop adapter is Windows-only in 1.0.1; other OSes require a compatible local adapter or a native HTTP client.

For all clients, configure only the intended profile and restart or reload the client. Existing unrelated settings are retained; ambiguous JSON, JSON with comments and custom project-bridge entries are refused rather than overwritten. Keep backups and copied endpoint-bearing configurations private. A successful configuration is not proof of connection: ask for project.status and inspect the live tool catalog. For simultaneous Unity projects, use distinct ports and unique client entries manually. Reconfigure after token rotation or if the installed package moves. Client permissions/trust prompts remain client-controlled; Unity permissions are unchanged. VS Code and Copilot user configuration are separate; choose the actual local host/profile, not a remote workspace. Live qualification is tracked separately in RELEASE-GATES.md.

## Update or roll back

Save your work, stop the bridge and close Unity before replacing a package. Keep a backup of the project and the previous package. Install the new version using the existing package reference, not alongside it. Reopen Unity, wait for compilation and reconnect your client.

The **Updates** page checks GitHub releases; preview versions require the preview channel to be enabled. It does not automatically install packages. To roll back, restore the previous package reference or the full project backup if needed. Newer authored data is not guaranteed to be backwards compatible.

## Creator Companion

The [stable VCC repository](https://timingplanet.github.io/TP-MCP/index.json) contains verified public stable packages, including 1.0.16. Unpublished beta test candidates are not in the feed; follow the exact candidate instructions in [1.1.0-beta.1 live QA](BETA-1.1.0-LIVE-QA.md). The [preview repository](https://timingplanet.github.io/TP-MCP/preview/index.json) remains separate for testing. Stable VCC installation has not yet been independently tested. Add the appropriate URL in **VCC → Settings → Packages → Add Repository**, then install TP-MCP from Manage Packages. Do not add both feeds until source selection has been qualified.

For disk-to-VCC migration, back up and close Unity first. Remove only the old package dependency and install the VCC package with the same ID (`com.timingplanet.projectbridge`). Never keep both copies installed or delete existing scene assets, generated Udon assets or `Assets/ProjectBridge`.

## Troubleshooting

| Symptom | What to do |
| --- | --- |
| VCC reports the new version but dashboard shows an older version | Save and close Unity completely. Check Packages/manifest.json for a stale disk reference to the same package ID; back up before removing only the stale dependency. Confirm the embedded package's source version. If installed source is correct but Unity still uses old compiled code, reimport only the TP-MCP package first (Project window → Packages → TP-MCP - Unity & VRChat → Reimport). If that fails, close all project-related editor processes and rename Library to a timestamped backup, then reopen through VCC and let Unity reimport. Never delete Assets, Packages or ProjectSettings. |
| No TP-MCP menu | Check Unity Console for compile errors; verify only one copy is installed. |
| Client cannot connect | Check the listener and project identity; use the exact private 127.0.0.1 URL. Resolve port conflicts. |
| Missing actions | Reconnect and start a new session; compare discovery with `project.schema`. |
| Edits refused | Review local Permissions and editor state. Client confirmation is not human authorization. |
| Bake refused | Save explicitly and check loaded scenes; do not discard changes or close NDMF previews automatically. |
| Bakery result uncertain | Inspect vendor UI, Console and generated assets. Use local Integrations review when idle. |
| Missing integration | Install the optional package separately from its trusted distributor. |
| Updates unavailable | Check network access, release assets and preview settings. Unavailable does not mean up to date. |

Report issues [on GitHub](https://github.com/timingplanet/TP-MCP/issues). Include TP-MCP, Unity and SDK versions, reproduction steps and redacted Console messages. Do not share tokens, private URLs or project assets.

See also [technical documentation](TECHNICAL.md) and [lighting integrations](LIGHTING.md).

### Upgrade cache investigation

Published 1.0.0 and 1.0.1 ZIPs both assigned 1980-01-01 to every file, including same-sized but changed BridgeServer.cs. Timestamp-preserving extraction can make modified scripts appear unchanged to incremental importers. Starting with 1.0.2, package ZIPs use an explicit unique release timestamp from tools/archive-stamps.json, while repeated builds of the same version remain deterministic. Add a new even-second UTC timestamp entry when bumping a release; never edit historical release entries. The Windows CI regression test checks real .NET extracted timestamps for an equal-size code change. This is a likely packaging-side cause, not yet a demonstrated VCC/Unity fix. The live 1.0.1 → 1.0.2 upgrade must confirm the loaded assembly without a manual reimport or Library reset.
