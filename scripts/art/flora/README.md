# Plant models

126 original Grove models cover every wild plant, its growth stages, flat groundcover and four stages of each of the 24 garden plants.

| Folder | Models |
| --- | --- |
| [Wild](../../../Assets/Blockiverse/Art/Models/Flora/Wild/) | 30, named after the block (`berrybush_s3.obj`) |
| [Garden](../../../Assets/Blockiverse/Art/Models/Flora/Garden/) | 96, named `garden_<kind>_s0` to `_s3` |

The game does not read the OBJ files directly. It loads `flora_models.bytes` and `flora_palette.png` from [Resources](../../../Assets/Blockiverse/Art/Resources/Flora/), which the build writes from them.

## Change a plant

From the repository root, either edit the shape in [wild.py](wild.py) or [garden.py](garden.py) and rebuild everything:

```sh
python3 scripts/art/flora/build.py
```

Or edit an OBJ in Blender or another editor, then pack it. **A full build overwrites hand edits.**

```sh
python3 scripts/art/flora/build.py --pack
python3 scripts/art/flora/build.py --check
```

Keep these rules when editing an OBJ:

- Metres, Y up, with the foot of the plant at the origin. Keep wild plants inside one block.
- Colour comes from UVs. Each row of the palette is one material, from dark to light. The ramps are in [kit.py](kit.py).
- Faces in the group `detail` are left out in chunks three or more away. The rest belongs in `core`.
- Leaves are single sheets drawn from both sides. Keep their normals leaning up so they take light from the sky.
- Model kelp and lily for one full depth of water. `GardenPresentation` fits their stems to the actual depth.

## Look at the result

```sh
/Applications/Blender.app/Contents/MacOS/Blender -b --python-exit-code 1 -P scripts/art/flora/preview.py -- sheet.png @wild
```

Use `@garden`, model names or patterns in place of `@wild`. Write sheets outside the repository.

The sapling and thornbrush use their model as the inventory picture. After changing either, run Blockiverse > Art > Render block inventory icons in Unity.
