# TP-MCP 1.0.3

Native terrain authoring update for Unity and VRChat.

## Highlights

- Create tiled native TerrainLayer assets with diffuse, normal and optional mask textures.
- Assign layers and paint automatically using elevation, slope, blending and noise.
- Generate seeded ridged mountain ranges and circular summit plateaus locally in Unity.
- Sculpt, smooth, flatten, raise and lower terrain.
- Resize heightmaps and import 16-bit RAW or readable linear textures.
- Configure terrain renderer, LOD and detail controls.
- Whole-terrain generation supports up to 1025 x 1025 height samples. Existing bounded height-patch operations and all 35 tool groups remain available.

The previous 1.0.2 reliability improvements are retained. Existing TerrainData mutations require confirmation and matching GUID. Back up shared terrain assets first. Thermal erosion is limited, not a full hydraulic simulation.

## Upgrade and validation

**Validation:** Windows and Linux source/portable CI passed; exact release archive and checksum verified. Live Unity compilation, terrain visual quality, painting and Undo remain to be tested. Save the project and close Unity before upgrading through VCC. Restart the MCP client to refresh its tool schema.
