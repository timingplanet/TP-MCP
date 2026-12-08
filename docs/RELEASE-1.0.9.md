# TP-MCP 1.0.9 — Scene queries and VizVid authoring

Expands spatial scene queries, prefab inspection and VizVid playlist authoring. Live testing of 1.0.8 confirmed package prefab placement, Bakery dispatch and light copying through batch.

## Highlights

- integrations.vizvid_playlist_inspect: inspect a scene FrontendHandler component id; reports playlist counts and available one-based player indexes.
- integrations.vizvid_playlist_append: same id, unique name, entries (1–128; title, url, player_index required; optional quest_url and ios_url when supported), exact expected_scene and confirm=true. Append only. Preserves prior playlists, playback settings and protected-field guards; validates installed array layout and Udon backing, syncs proxy and records Undo. No URL fetch or playback verification. Uses the public VizVid package identity and serialized layout described by its documentation and playlist editor; unsupported installed layouts fail closed. See https://code.moka-rin.moe/VVMW/docs/index.html and https://github.com/JLChnToZ/VVMW.
- scene.find_in_bounds: center and positive size are world-space XYZ; bounds_kind=renderer/collider/either (default either). Active enabled components only, axis-aligned bounds intersection (not exact mesh or ray hit). Uses normal pagination and fields. No physics or scene mutation.
- prefab.inspect and scene list/find accept fields=["component_types"] for strings-only component summaries, retaining id/name/path. Existing components field unchanged.
- author shared known defaults unsupported by the selected tool are skipped and listed as kind:field. Explicit item mistakes and globally unknown defaults still fail validation.
- Both playlist actions can run through existing batch with one append maximum; bake and arbitrary integration actions remain blocked.

## Upgrade and validation

This update does not automatically refresh client schemas, install packages or modify scenes. Restart or reconnect your MCP client, or use batch for newly added fields where supported. Fresh Sketchfab download/reload/import test still needed. CI does not execute Unity or VRChat.
