# Field models

The [catalog](bake.py) covers all 18 actors. Six named residents have 15 appearances between them. Each of the three worker roles has six looks. Four animals and five creatures of the dark complete the set. Each of the 42 rigs has three detail levels. The illustrated journal portraits are separate assets.

## Rebuild the game assets

The Python scripts define the control points, painted surfaces, joint weights and shading. We used Python 3.12, NumPy 2.3 and Pillow 13. The Unity project reads the baked files directly and has no Python dependency. From the repository root, run the command for the intended scope.

```sh
python -B scripts/art/living/bake.py all
python -B scripts/art/living/bake.py kate_rowan --mesh-only
python -B -m unittest discover -s scripts/art/living -v
```

Use the second command for a geometry-only change with the same atlas layout. Keep the [paint atlases and shader](../../../Assets/Blockiverse/Art/Models/Field/), [baked rigs](../../../Assets/Blockiverse/Art/Resources/FieldModels/) and their Unity metadata with the sources. Both PNG and `.bvskin` files use Git LFS.

- [Clara's dress form](clara.py) uses centimetres. At the chosen fit of 145/200 the ribcage stays shallow and the bust has its own rounded profile. Adjust the local volume independently of the torso, shoulders and waist. Keep the skin rings independent of the neckline and close the lining behind the raised gold edge. The brooches pin the embroidered bands that run from the front over the shoulders to the back. The gathered sleeve and the armhole must share seam positions and joint weights through each pose.
- [Hair](clara_head.py) uses style indices 0 through 3 for the half-up twist, low chignon, high ponytail and braided updo. At the shoulder, the long hair blends from the head to the back joint so the collar stays in contact when she looks around. [Face landmarks](visage.py) drive the mesh and the hand-authored procedural paint. Preserve the approved facial proportions.
- [People](people.py) combines the [portraits](portrait.py), [hair](coiffure.py), [clothing](tailoring.py) and [tools](fieldwork.py). Keep Bram's joined beard in [mender.py](mender.py). Kate's right ear and silver bar share a local coordinate system. Each edge of the shaft must pass through both raised folds with a clear span over the hollow. The leather tunic spans the bust in one shallow curve. Keep the two body contours distinct above the gold-edged V. Carry the skin beneath the opening and tuck the facing behind it at all three detail levels. Her [strap](outfit.py) turns away from the V on the way to the cloak pin. Its lining and both cords follow the back joint. The rigid buckle sits lower on the strap where the leather lies flat.
- Della and Nell use the same separate skin, blouse and turned facing, with different measurements. Shape the linen in a shallow arc across the front and taper the lapels into the bound shoulder corners. The necklace and scarf sit above these layers. Preserve the scarf coverage on Nell.
- Iri’s [cape](mantles.py) shares the back joint with the [survey pack](outfit.py) until it clears the base of the bag. Keep both leather tabs embedded in the cowl and the roll holders open around the maps. The free hem can then swing without passing through the bag.
- Kate’s [woven serpent](serpent.py) uses the limb coordinates in [sleeves.py](sleeves.py) and its own region of the [wardrobe atlas](wardrobe.py). After a paint or UV change, rebuild her atlas and meshes together. Check the direction of the head on the back of the hand and the short fork on her index finger.
- [Tuftback and Veilpaw](animals.py), [wildlife](wildlife.py) and [night creatures](night.py) share the importer. The artists’ controls for tint and texture are in [pelt.py](pelt.py) and [hide.py](hide.py). The [pose code](../../../Assets/Blockiverse/Scripts/Gameplay/NpcRig.Field.cs) moves the joints using the action and elapsed time from gameplay.

Each asset consists of three consecutive little-endian `BVS1` sections, ordered close to far. A section starts with the four-byte magic, then 32-bit vertex, triangle and joint counts. It stores joint pivots in metres as XYZ floats. Each 30-byte vertex contains three position floats, three signed normalized 16-bit normal components, two unsigned normalized 16-bit texture coordinates, four color bytes, two joint bytes and one unsigned normalized 16-bit weight for the second joint. The alpha byte selects the material response. Triangles follow as three 16-bit indices each. Keep the joint order and hierarchy in [studio.py](studio.py) and [NpcRigArt](../../../Assets/Blockiverse/Scripts/Gameplay/NpcRigArt.cs) aligned. The [importer](../../../Assets/Blockiverse/Scripts/Editor/FieldModelImporter.cs) creates shared meshes and a material for the three distances.

## Inspect a change

Follow the [Unity checks and capture steps](../../../docs/testing/living-settlements.md#art-and-in-world-review). Run `Blockiverse.Editor.FieldArtReview.Capture` with graphics enabled to write the current stills and `Poses/<id>_<style>.bvpose` files. If working in an isolated Unity project, copy those outputs to `TestResults/Unity/CharacterPilot/` in the source workspace. [poses.py](poses.py) reads the sampled joint transforms for each animation. With no pose file, that appearance opens in its rest pose. Generate a portable copy with the following command.

```sh
python -B scripts/art/living/review.py --archive
```

Open `TestResults/Unity/CharacterPilot/Lineup.html` in a WebGL 2 browser. It shows the six named residents at their in-game heights. Drag to orbit, scroll or pinch to zoom and right-drag to pan. Choose **Height guide** for a standing comparison. Select a resident to see them alone, or choose **Compare** for two synchronized views. Choose the same person twice to compare hairstyles. **On duty** plays Kate’s guard action and the other residents’ work actions. **Save image** includes the camera, lighting, action, names and selected looks.

Use **Inspector** or open `Inspect.html` for individual models, worker variants, animals and hostile mobs. The embedded mesh and texture data work offline. To move the viewer together with the rigged GLBs and any linked captures, extract `Blockiverse-3D.zip` into one directory. The inspector opens on Kate by default. Use **Pack** for Iri. Use **Jacket**, **Neckline** and **Above** for Della and Nell. For Kate, use **Above**, **Bar**, **Rings**, **Clasp**, **Arm** and **Hand** for detail views. Select an action, pause and scrub the timeline to inspect a moving seam. The viewer uses the close mesh with preview lighting. The GLBs include the sampled actions and use a standard material. Use Unity to judge game lighting and detail changes.

Select Clara to start at **Unity 145**, the fit baked into all four hairstyles. The slider adjusts the bust, bodice and nearby details, including the pendant and the draped half-up hair. The torso stays fixed. The GLBs include the fuller (0) and smaller (200) endpoints as blend shapes. These controls are only for review.

For a comparison, save the earlier viewer outside the output directory before rebuilding. Pass `--compare path/to/earlier/Inspect.html` to `review.py` with an earlier version that uses the same atlas. Select **Above**, then toggle **Before** and **Revised** to compare the same fit, camera and light. Check the profile, lining, armholes and back with all four hairstyles. Save a PNG or copy the settings to report the exact angle.

The optional **In game** and **Motion** links use local `<id>-game.png` and `<id>.mp4` files that exist when generating the viewer. Refresh them after an art change or omit stale files. Keep the review directory out of source control.
