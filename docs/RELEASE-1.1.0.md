# TP-MCP 1.1.0

A major workflow and reliability update for AI-assisted Unity and VRChat world and avatar development.

## Highlights

- **More autonomous lighting workflows:** direct atlas generation and shadow baking through supported VRC Light Volumes 3.0.1 public editor APIs, automatic persistent-output observation, and non-modal recovery for uncertain lighting, Bakery, package and test jobs. Identical valid atlas output is reported separately from changed output, without claiming vendor completion.
- **Responsive editor communication:** compact project context and tool catalog indexing, recoverable request receipts, bounded dispatch, coalesced editor wakeups and latency diagnostics.
- **Safer project editing:** stronger argument and batch preflight, stale-scene and asset revision checks, improved Udon import/compile recovery, reviewed prefab collision repair and persistent ProBuilder collision mesh exports.
- **Expanded avatar authoring:** SDK-aware expression parameter costs and defaults, PC/Quest comparison, menu and transition editing, animation binding audits, blendshape workflows and dynamics inventory.
- **World presentation and testing:** metre-based ambient zone template, six-face LDR cubemap workflow, improved world-space UI and typed event inspection, ClientSim runtime observations and recoverable test scenarios.

## Compatibility and limitations

Unity 2022.3; optional integrations require the corresponding installed packages and supported APIs. The package ID remains `com.timingplanet.projectbridge`. Existing published package assets and listing entries are preserved. Read the [installation guide](INSTALL.md) and [lighting guide](LIGHTING.md) for permission and integration requirements. Upgrade from one active package source and refresh client tool discovery.

Persistent lighting output observation is not a vendor completion callback or a guarantee that scene references have been saved. Uncertain jobs are never replayed automatically. Unity 2022 bake cancellation can remain indeterminate; inspect state before retrying. The local VRChat artifact-size action requires an actual locally built artifact. The reduced-permission unknown Test Runner acknowledgement path has been source-reviewed but was not exercised natively because no genuine interrupted receipt was available.

## Validation

The exact beta.8 implementation passed Windows/Linux source CI and the final targeted Unity native check, including zero compilation errors or warnings, unfocused-editor fresh atlas generation, unchanged atlas observation, persistent shadow output and automatic write-lock release. Cumulative qualification: 331/333 passing, zero failed, one partial (Unity 2022 bake cancellation) and one environment-blocked (local VRChat artifact absent). The stable package preserves the qualified beta.8 implementation with version metadata, documentation and packaging changes only. Its final native smoke check passed: zero Unity compilation errors or warnings, running server version 1.1.0, and all 43 built-in tool groups exposed. No real multiplayer or exhaustive hardware/SDK compatibility certification is implied.

Publication approved by the maintainer.
