# TP-MCP 0.21.0 — VRChat-first Unity MCP (development)

TP-MCP is an independently developed MIT-licensed native C# Unity Editor MCP server, maintained by TimingPlanet. It connects local MCP clients to Unity for VRChat world and avatar authoring. [0.20.1 is available as a public preview](https://github.com/timingplanet/TP-MCP/releases/tag/v0.20.1), not a stable 1.0 release. 0.21.0 is the feature-frozen lighting preview candidate; live core lighting evidence and limitations are documented below. See [RELEASE-GATES.md](RELEASE-GATES.md) for evidence and outstanding gates, [TESTING.md](TESTING.md) for focused verification, and [CLAUDE-HANDOFF.md](CLAUDE-HANDOFF.md) for independent review context. Historical capability descriptions and design decisions are preserved in [docs/archive/0.19.1-README.md](docs/archive/0.19.1-README.md); their historical validation claims are not current status.

## Contributors

| Contributor | Role |
| --- | --- |
| [TimingPlanet](https://github.com/timingplanet) | Founder, owner and maintainer |
| [ChatGPT / GPT](https://chatgpt.com/) (OpenAI) | Architecture, implementation and release coordination |
| [Claude](https://claude.ai/) (Anthropic) | Independent review, implementation and automated tests |
| [Codex](https://github.com/openai/codex) (OpenAI) | Live Unity qualification and regression testing |

See [CONTRIBUTORS.md](CONTRIBUTORS.md) for detailed credits and commit attribution guidance. TP-MCP is independent and is not officially maintained or endorsed by OpenAI or Anthropic.

## Install and connect

1. Save/back up the Unity project and extract the source ZIP to a permanent folder. Unity 2022.3 is the minimum; live prior checkpoints used Unity 2022.3.22f1 with VRChat SDK 3.10.6.
2. In Unity, choose Window > Package Manager > + > Add package from disk and select `com.timingplanet.projectbridge/package.json`. Upgrade the existing package reference; do not install two copies. The legacy package ID, MCP identifier `project-bridge`, assembly name, source scope `Assets/ProjectBridge/`, project preferences and existing Unity GUIDs are preserved.
3. Open Tools > TP-MCP > Control Center. Check the project folder and listener port. Connections > Configure Codex writes the legacy entry with a backup. For Claude Code, use the command copied from Connections. Keep the private endpoint local; it contains a secret token. Use it exactly as copied, with host `127.0.0.1` (not `localhost`). No Python or CLI is required for normal Unity operation.
4. Fully reconnect/re-add the MCP client connection and start a new session after installing or changing extension access. Check `project.status` for the correct project and version, and `project.schema` for current definitions. One default Codex entry points at one project; use distinct ports and unique client entries manually for simultaneous Unity projects. Stop a server before changing its port. If port binding fails, inspect other Unity instances.

For VCC local/hosted installation and releases, see [PUBLISHING.md](PUBLISHING.md). The package-only ZIP under `dist/` is distinct from the outer development ZIP. The GitHub preview release is published; VCC distribution and the in-editor update workflow are not yet live-qualified.

## Lighting expansion (0.21.0 preview candidate)

Use the existing `integrations` tool: `lighting_status`, `lighting_components`, `lighting_inspect`, `lighting_add`, `lighting_configure`, `lighting_bind_audiolink`, `bakery_status` and `bakery_start`. The optional packages must already be installed. No package code is bundled. See [Lighting integration](docs/LIGHTING.md) for supported actions, safety limits and qualification plan. Live tests demonstrated Bakery 1.98 lightmaps/reflections, Light Volumes 3.0.1 Progressive volume baking and Udon backing synchronization, and AudioLink 3.1.2 authoring. Probe-only tracking may require local review. Direct atlas and shadow automation is disabled; AudioLink runtime remains unqualified. Final packaging and approval remain pending.

## Capabilities and limitations

- 35 grouped built-in tools: scene and object editing, materials, asset/importer workflows, animation, UdonSharp, VRChat descriptors, networking and UI, expressions, PhysBones/Contacts, runtime inspection, performance, and local heuristic preflight. SDK checks are not official build validation. Save explicitly; reacquire instance IDs after reload and scene switches.
- Optional ProBuilder native geometry, Poly Haven CC0 asset discovery/import, Sketchfab public or personal-token metadata discovery, and installed Modular Avatar, VRCFury, AudioLink and NDMF integrations. Sketchfab downloading and dedicated VRCFury feature authoring are not implemented. Multi-material automatic Poly Haven reconstruction is limited. No VRChat uploading.
- Modular Avatar append configuration and the generated descriptor FX controller were verified in 0.19.1; arbitrary SDK/emulator playable graphs and evaluated merged toggle behavior are not guaranteed accessible. `runtime_test.animator_info` and `playable_graph` only describe observable controllers. Never infer actual animation output from authored data.
- Lighting operations require confirmation, a saved clean normal scene and explicit acknowledgement of asset changes. Unity-classified previews are excluded from the bake gate; additional normal scenes are rejected, and since 0.20.1 an invalid scene handle is rejected with its own explanation instead of being miscounted as a normal scene. Existing lighting data is protected separately. Bake completion and detach are not fully live-qualified; detaching a newly created reference is not rollback and does not delete generated data.
- Asset cleanup is dependency-guarded and moves supported assets to OS trash. Unknown unsaved dependencies and dirty scenes can block cleanup. No broad automatic source/lighting asset deletion.

## Security model

The **only authorization boundary** is local: Tools > TP-MCP > Control Center > **Permissions**, operated by a person at the Unity editor. Scene writes, scoped/wide source writes and external providers have separate controls. Anyone or anything holding the private endpoint URL (it contains a secret token) can use every tool those permissions allow, so keep the endpoint local and rotate the token if it leaks.

**Confirmation flags are not approval.** Arguments such as `confirm:true`, `allow_lighting_changes`, `allow_existing_lighting`, `expected_sha256`, `expected_guid`, `expected_scene` and `expected_revision` are supplied by the MCP client — usually the AI model itself. They protect against *accidental, stale or mistargeted* mutations (wrong asset, outdated inspection, an unintended retry). They are not independent human approval, do not authenticate anyone, and do not stop a misled, prompt-injected or malicious client that already has the endpoint. MCP clients may offer their own per-call approval prompts; TP-MCP does not provide per-call human approval in 1.0 (planned as an optional post-1.0 feature).

**Trusted C# and installed extensions are full-privilege editor code.** `editor_code` and `ext_*` extension tools run inside the Unity Editor process with the same rights as Unity and your user account: they can read, change or delete files, access the network and read local credentials. They are **not sandboxed**, cannot be safely interrupted, and have no automatic rollback. Each requires scene and source write permission plus an explicit local opt-in that is revoked on every domain reload. Keep them disabled unless needed and never install untrusted extensions. `editor_code` compiles with Unity's `AssemblyBuilder`, which Unity has marked obsolete; it works on the supported 2022.3 line and must be re-qualified for any future Unity major version.

**Transport.** The listener binds 127.0.0.1 only. Requests from other machines, requests carrying a browser `Origin` header, and requests whose `Host` is not `127.0.0.1:<port>` or `localhost:<port>` are rejected with HTTP 403 and a JSON `reason` (`non_loopback_client`, `browser_origin`, `host_mismatch`) that never echoes request data. This blocks web pages and DNS-rebinding attacks. Use the endpoint exactly as copied (`http://127.0.0.1:<port>/mcp/<token>/`). A `localhost` URL is accepted by TP-MCP's own check, but Unity's HTTP stack may refuse it with HTTP 400 *Invalid host* before TP-MCP sees the request, and `localhost` may resolve to IPv6 `::1`, where TP-MCP does not listen; TP-MCP deliberately does not register a `localhost` listener (see CHANGELOG 0.20.1).

Sketchfab credentials are local (Windows Credential Manager, otherwise domain memory); do not share private endpoints or credentials. Full-privilege code is outside the credential isolation guarantees of ordinary tools.

## Responsiveness and recovery

Requests run on Unity's main thread. When a request is queued, TP-MCP posts one event-driven wake-up (a main-thread callback, plus a thread message on Windows) so it can run promptly while Unity is unfocused or throttled; `EditorApplication.update` remains the fallback. TP-MCP does not poll, force repaints, or change Unity preferences. A request that has not started within 5 seconds is **canceled before execution** and is safe to retry; one that started but did not finish within 30 seconds reports **result unknown** and must be inspected, not retried. `project.health` (served off the main thread from a cached snapshot) reports `queue_wait_ms` by source, `editor_wake`, `canceled_before_start` and `result_unknown_after_start`.

`project.health` cannot identify the cause of a stall or work during transport shutdown. Never retry unknown mutations blindly. `project.compile` returns a latest-job ID; `project.compile_status` reports global compilation callback observations, errors, or an unobserved/interrupted terminal state, not a guarantee of reload or causal attribution.

## Extension discovery

The local HTTP transport is stateless POST/JSON, not a persistent SSE connection; it does not advertise `tools.listChanged`. `project.schema` with no tool returns the current catalog including enabled extensions, a SHA-256 fingerprint, and counts; with `tool` it returns that exact definition. `project.status` also reports available extension names and issues. If a client's catalog is stale, reconnect/re-add the endpoint and start a new session. Test `tools/list` and `tools/call` directly using `tests/Test-Extensions.ps1` before attributing a problem to the server. Never paste an endpoint into a chat or report.

An installed editor assembly may annotate a public static `string Method(string jsonArguments)` with `TimingPlanet.ProjectBridge.BridgeToolAttribute(name, description, inputSchema)`. Use unique `ext_` names (lowercase letters, digits, underscores) and an object schema with `properties`, `required` as applicable, and `additionalProperties:false`. Return a JSON object string. Duplicate names are excluded entirely (no declaration wins by load order), and the issue lists every declaring type and method. Every registration problem names the declaring type, method and requested tool name. The server checks required and unknown properties and basic declared types/enums; the extension author must validate all remaining schema constraints and semantics. No full JSON Schema engine. Reference `TimingPlanet.ProjectBridge.Editor` if using a custom editor asmdef. The sample in `examples/BridgeExample.cs.txt` is deliberately not auto-installed: copy it as `Assets/Editor/BridgeExample.cs` only in a trusted test project, then enable extensions again after reload.

If direct tools are not visible in a client, `project` with `action:"extension_call"`, `tool:"ext_example_unity_version"`, `arguments:{}`, and `confirm:true` invokes the same registered extension through the same permissions, validation and main-thread rules. This is not a bypass for disabled, missing or built-in tools, and is excluded from batch. It is a compatibility fallback, not a claim that client discovery is fixed.

## Development

The package is editor-only. Optional dependencies are detected rather than required; the only declared UPM dependency is Newtonsoft JSON 3.0.2. Run `python tests/validate_source.py`, `python -m unittest discover -s tests -p 'test_*.py'`, and `python tools/build_vpm.py --output dist` from the source root. Static and packaging checks are not a Unity C# compile or live qualification. See current test instructions before release. The public source and preview releases are hosted on GitHub.

**EditMode tests.** `Tests/Editor` holds behavioral NUnit tests for argument validation, version comparison, release parsing, asset path guards, extension registration, the Codex TOML patcher and transport admission. The assembly is constrained to `UNITY_INCLUDE_TESTS`, references only the editor package and the Unity Test Framework, is never auto-referenced, and adds no runtime or build dependency. The tests never write files, read user configuration or touch project assets. To run them, make sure `com.unity.test-framework` is installed, add `"testables": ["com.timingplanet.projectbridge"]` to `Packages/manifest.json` if the tests do not appear (needed for packages that are not embedded), then use Window > General > Test Runner > EditMode.
