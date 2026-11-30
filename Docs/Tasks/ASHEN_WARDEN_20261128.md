# Ashen Warden, 28 November 2026

The original Blender skeleton replaces the shipped Warrior visual used by the elite Ashen Warden. The raid assembler and deeper-floor spawn path select the updated resource prefab through EnemyData.VisualVariantFor. The authoring and network resource prefabs share the same FBX, Humanoid avatar and Animator. The Cinder Warden, Servitor and other visual variants are outside this change.

## Realistic low-poly anatomy pass

The current production mesh has 10,046 triangles, 5,525 vertices, one UV layer, seven material slots and the existing 25-bone game rig. The revision adds 12 rib pairs with the correct attachments, a pelvic ring, recessed eye sockets, a distinct jaw, paired lower-leg and forearm bones, and separate fingers and toes. The helmet and shoulder armor have a lower profile. Blender and Unity share the cooler, less saturated bone color.

The forms were modeled in Blender from anatomical references. [OpenStax thoracic cage](https://openstax.org/books/anatomy-and-physiology-2e/pages/7-4-the-thoracic-cage), [skull](https://openstax.org/books/anatomy-and-physiology-2e/pages/7-2-the-skull), [pelvis](https://openstax.org/books/anatomy-and-physiology-2e/pages/8-3-the-pelvic-girdle-and-pelvis), [upper limb](https://openstax.org/books/anatomy-and-physiology-2e/pages/8-2-bones-of-the-upper-limb), and [BodyParts3D description](https://dbarchive.biosciencedbc.jp/en/bodyparts3d/desc.html). The asset uses original geometry.

The final model passed topology, UV and skin-weight validation. Blender Modeler caught a sandal sole extending 31 mm below the floor during the preview. The corrected sole sits 2–3 mm above the floor in sampled standing and attack poses, within 1 mm of the earlier model's contact height. The existing death take still dips one foot about 23 mm below the Blender reference floor at the sampled endpoint.

The main Unity Editor imported the revised avatar, kept all seven takes and sampled nine poses. The Warden test comparing both weapon motions to all 26 combat samples passed again after the sole correction. The enemy, weapon and both swing pattern files retained identical SHA-256 hashes. The broader visual fixture matched its previous 49/55 result, with six failures outside the Warden checks. The 71-gate harness plan was narrowed to the relevant visual and swing proof. The CI mirror lock still blocks recorded Play and network proof.

See Logs/ai-pipeline/ashen-warden-anatomy for the geometry and sole reports, Unity frames and rendered Blender animation sequence. The previous source and FBX are retained under its before directory.

## Original art and source

- [Blender source](../../SourceArt/Original/AshenWarden/AshenWarden.blend), [generator](../../Tools/Art/AshenWarden/build_ashen_warden.py), and [Unity FBX](../../Assets/Emberdelve/Art/Models/Original/AshenWarden/AshenWarden.fbx).
- Original bone, weathered iron, tarnished brass, hide and oxblood surfaces. The skeletal silhouette exposes the rib cage, paired forearm and shin bones, and separate mandible. Skull and joints use rigid skin weights. The shield and maul are bound to dedicated bones.
- Blender validation passed with 7,562 triangles, 4,107 vertices, 25 bones, 7 material slots, 1 UV layer and zero unweighted vertices or validator issues. Unity binds the imported avatar at the existing normal enemy height and the Warden uses the existing 1.25× elite scale.
- The local Dark and Darker reference inspected was C:/Users/yrapa/Downloads/DarkAndDarker-extracted/pakchunk301-Windows/DungeonCrawler/Content/DungeonCrawler/Characters/Monster/Skeleton/SkeletonGuardman/Animations/. It contains separate Guardman attack assets including SkeletonGuardman_Attack1, AM_SkeletonGuardman_Attack2, and SkeletonGuardman_Attack4 and a distinct shield attack asset. These names establish separate motions. The actual poses, timing, silhouette and geometry here are original to DakaDaka. No extracted model or animation was imported.

## Integration

- Seven authored takes import through the Warden controller. Idle, walking and running loop. Diagonal strike, overhead strike, hit and death are single takes. The death clip also supplies the existing dormant/wake presentation.
- The Unity Humanoid importer omits transform curves on the maul and shield sockets. The rebuild imports the same FBX into a temporary Generic asset to read those curves, combines them with each authored Humanoid take and removes the temporary file. Host and network prefabs preserve their asset IDs and use the rebuilt clips.
- MaulSweep and MaulOverhead each contain 13 measurements of the visible weapon. The diagonal active phase is 0.09 s and its yaw is −68.1° to +44.0°. The overhead active phase is 0.21 s and its pitch is −70.7° to +28.4°. The Warden's attack range and diagonal warning cone derive from the new geometry. The melee weapon's sampled reach is 1.855 m, with a 1.90 m AI attack range. Existing damage, cooldown and role continue to use the existing data assets.
- Regenerate the FBX with Blender using Tools/Art/AshenWarden/build_ashen_warden.py, passing the absolute source output folder and FBX destination after --. Run **Emberdelve → Art → Rebuild Blender Ashen Warden** in the primary editor in Edit Mode.

## Evidence

- Unity compiled successfully and sampled nine poses across all requested actions. Logs/ai-pipeline/ashen-warden/unity/poses.json records the active Animator state and weapon coordinates for each pose.
- The Warden-specific Edit Mode coverage passed, including the test comparing all 26 baked samples against the live model's maul orientation and grip. The full focused visual fixture passed 49 of 55. The other failures are the old derived mesh vertex count, Cinder Warden variant mapping, and existing run stride assets on Minion, Rogue, Mage and Archer.
- The focused harness planner selected all 71 gates because the slice includes shared editor tooling and imported art. The direct visual fixture was the bounded proof. The Unity mirror guard refused the run due to an existing Unity lock. Automated Play, recorded raid acceptance, and network combat remain open.
- Logs/ai-pipeline/ashen-warden contains the Blender stills, the 8.67-second H.264 preview at 672 × 600 and 24 fps, the geometry report and the Unity poses. The video is a Blender animation preview.

