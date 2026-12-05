# Install and troubleshoot TP-MCP

Tested Unity 2022.3.22f1 and VRChat SDK Worlds/Base 3.10.6. Optional packages are never installed automatically. Back up the project.

## Disk installation (available now)

Download an official preview from https://github.com/timingplanet/TP-MCP/releases. Extract the package-root ZIP to a permanent directory; package.json is at its root. For a GitHub source archive, select the nested com.timingplanet.projectbridge/package.json. Unity > Window > Package Manager > + > Add package from disk > package.json. Upgrade the same reference rather than adding a second copy. Wait for compilation. Tools > TP-MCP > Control Center: verify project identity and listener, then Connections > Configure Codex (or copy Claude configuration). Keep the token-bearing endpoint private. Reconnect the client and verify project.status version and 35 built-ins. Never change packages while a bake, play transition or script execution is in progress.

## VCC (planned; not hosted or qualified)

After publication, VCC Settings > Packages > Add Repository > advertised preview or stable URL. Review and add it; then Manage Packages for the project. Disk-to-VCC migration requires a backup: stop bridge, save and close Unity, remove only the old package dependency using the appropriate package manager, install the VCC package with the same ID, reopen. Do not remove scene assets, generated Udon assets or Assets/ProjectBridge. Confirm one package, compile, reconnect and verify version. Roll back to a previous version where available or restore backup; do not assume authored data is backwards compatible.

## Troubleshooting

| Symptom | Action |
| --- | --- |
| No menu | Inspect Unity Console compile errors; verify one package and supported Unity version. |
| Client cannot connect | Check listener/port; use exact private 127.0.0.1 URL. Stop conflicting servers or choose separate ports. Never paste endpoint in issues. |
| Missing tool actions | Fully reconnect and start a new client session; compare project.schema with live discovery. |
| Writes refused | Review local Permissions and editor state. Confirmation arguments are not independent authorization. |
| Bake refused | Save explicitly, verify scene identity and loaded scene count; do not discard edits or close NDMF previews automatically. |
| Bakery uncertain | Inspect vendor UI, console and generated assets. When both backends are idle use local Integrations review. Acknowledgement is not success. |
| Missing package | Install separately from trusted distributor and inspect supported capabilities. |
| Updates unavailable | Verify network and official release assets; preview builds default to showing previews unless an existing preference disables them. No auto-install. |

Report version, Unity/SDK/optional package versions, reproduction and redacted Console messages at https://github.com/timingplanet/TP-MCP/issues. Remove tokens, private endpoints, usernames, paths and project assets.
