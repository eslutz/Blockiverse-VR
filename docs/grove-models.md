# Grove vegetation and surface models

The W56 Grove profile replaces all 27 crossed plants and three ground decals in the default registry. Original art remains in each pack. Enhanced and imported packs continue to use crossed plants and single-face ground cover. This is a visual choice, with no changes to world generation, block identity, crop intervals, harvest rules or saves.

## Inventory and drawing cost

Each row lists the existing registry names, followed by triangle counts **per cell** at full and reduced detail. Stage zero is the unsuffixed ID. Counts separated by commas run from the first stage through the last. The reduced mesh is a prefix of the full index buffer, so the two levels share all vertices, one chunk renderer and one material.

| Registry IDs | Grove form | Full | Reduced |
|---|---|---:|---:|
| MeadowTuft, DrygrassTuft | Radial clusters of five tapered green or straw blades with different heights | 20 | 8 |
| WildflowerCluster | Two stalks with paired leaves, five petals per bloom and gold centres | 80 | 20 |
| FrostFern | Four stems with graded fronds in alternating cool greens | 80 | 8 |
| Thornbrush, DuneSage, WindrootShrub | Woody shrubs with thorn tips, flattened sage clusters or green shoots | 116 | 16 |
| HangingReed | Upright canes with pairs of hanging leaves | 64 | 24 |
| SaltReed | Four pale seed heads above dark blades | 80 | 28 |
| MossCarpet, SnowLichen | Five low mounds in light and dark shades | 40 | 8 |
| FallenLeaves | Four ridged leaves laid along different axes | 16 | 8 |
| GrainStalk, GrainStalk_S1 through GrainStalk_S4 | New stems and leaves, then immature and gold grain heads | 12, 16, 40, 64, 108 | 12, 12, 12, 20, 20 |
| Berrybush, Berrybush_S1 through Berrybush_S5 | Branched crown, flowers, green fruit and ripe red fruit | 24, 32, 40, 80, 96, 112 | 16 |
| Reedgrass, Reedgrass_S1 through Reedgrass_S3 | One through four canes and mature seed heads | 12, 24, 36, 80 | 12, 20, 20, 28 |
| Sapling, Sapling_S1, Sapling_S2 | Taller trunk and two, four or six side branches | 48, 80, 112 | 16 |

The five surface finds ResinKnot, SurfacePebbles, FlintyShingle, BrightsaltCrust and ShellgritBed already have dedicated solid shapes in `ChunkMeshBuilder.SurfaceFinds.cs`. The 24 additional garden plants and four garden deposits already use `GardenPresentation.cs` with authored stems, foliage, fruit or deposit geometry. These independent render paths continue unchanged.

## Rendering and validation

- `ChunkMeshBuilder.Grove.cs` builds immutable shape templates once. Meshing rotates and scales them by cell hash, keeping the root, angle and scale consistent through growth and chunk reloads. Solid components sample opaque texels of the Grove atlas. Vertex colors remain available to the voxel shader for skylight, emission, local illumination and occlusion.
- `VoxelWorldRenderer` switches to the smaller triangle set at a horizontal chunk distance of three. The existing horizon and visibility rules still apply. Smaller forms keep the same render stream as snow and fire, which stay visible at both levels. Harvest rays use the existing independent targets. No per-plant GameObjects, materials or collision meshes are created.
- Changing the pack retires outstanding worker snapshots, swaps the atlas, and queues only chunks containing affected vegetation. A failed atlas bind leaves the active style alone. The worker and foreground builder take the same profile.
- Run EditMode fixtures `GroveFoliageEditModeTests`, `ChunkRenderingEditModeTests.PlantTargets`, `ChunkMeshWorkEditModeTests` and `GroveGeometryTests`. The registry check records each model's actual counts and enforces a budget of 96 vertices and 128 triangles per full-detail cell. Tests include opaque paint, growth, sky exposure, worker parity, live switching, targeting and reduced mesh ranges.
- On Quest, compare walk and sprint timing through vegetation with casting off. Review the near and distant silhouettes in daylight, shade and local lantern light. Check that planted crops advance visibly, Enhanced still displays its own art and leaves remain passable. Automated geometry checks alone do not establish visual acceptance.
