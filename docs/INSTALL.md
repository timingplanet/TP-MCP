# Install TP-MCP

## Requirements

- Unity 2022.3 LTS (tested with 2022.3.22f1).
- A compatible MCP client, such as Codex or Claude Code.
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
- Open **Connections → Configure Codex**, or copy the appropriate Claude configuration.
- Reconnect the MCP client and start a new session.
- Ask the assistant to check `project.status` and confirm the project, version and 35 built-in tools.

Use the exact private connection URL shown in Unity. Keep its token secret. No external bridge server, Python runtime or separate TP-MCP CLI is required. Multiple Unity projects need distinct listener ports and distinct client configuration entries; stop the server before changing its port.

## Update or roll back

Save your work, stop the bridge and close Unity before replacing a package. Keep a backup of the project and the previous package. Install the new version using the existing package reference, not alongside it. Reopen Unity, wait for compilation and reconnect your client.

The **Updates** page checks GitHub releases; preview versions require the preview channel to be enabled. It does not automatically install packages. To roll back, restore the previous package reference or the full project backup if needed. Newer authored data is not guaranteed to be backwards compatible.

## Creator Companion

The [stable VCC repository](https://timingplanet.github.io/TP-MCP/index.json) contains the verified public 1.0.0 package. The [preview repository](https://timingplanet.github.io/TP-MCP/preview/index.json) remains separate for testing. Stable VCC installation has not yet been independently tested. Add the appropriate URL in **VCC → Settings → Packages → Add Repository**, then install TP-MCP from Manage Packages. Do not add both feeds until source selection has been qualified.

For disk-to-VCC migration, back up and close Unity first. Remove only the old package dependency and install the VCC package with the same ID (`com.timingplanet.projectbridge`). Never keep both copies installed or delete existing scene assets, generated Udon assets or `Assets/ProjectBridge`.

## Troubleshooting

| Symptom | What to do |
| --- | --- |
| VCC reports the new version but dashboard shows an older version | Save and close Unity completely. Check Packages/manifest.json for a stale disk reference to the same package ID; back up before removing only the stale dependency. Confirm the embedded package's source version. If Unity still uses old compiled code, close all project-related editor processes and rename Library to a timestamped backup, then reopen through VCC and let Unity reimport. Never delete Assets, Packages or ProjectSettings. |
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
