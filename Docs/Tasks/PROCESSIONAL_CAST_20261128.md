# Processional Crypt cast study, 28 November 2026

The four Meshy text-to-3D geometry tasks cost 5 credits each. Original GLBs from the owner's account live in `SourceArt/AI/Meshy/ProcessionalCast/<task-id>/`. Materials and UVs were authored locally. The change is confined to the standalone ProcessionalCrypt scene. The character forms, poses and materials are original art choices for this visual study.

| Subject | Task ID | Source triangles | Study triangles |
| --- | --- | ---: | ---: |
| Warrior | 01a21f2a-2927-7660-ae7f-06a4ed292186 | 4152 | 4152 |
| Archer | 01a21f2a-0cd5-760e-a964-406fcbc9898b | 3406 | 3402 |
| Skeleton | 01a21f51-4d9e-710d-969e-265725dc9590 | 4783 | 4783 |
| Sword | 01a21f2f-5d5f-7082-b857-aba4ba9a93fb | 710 | 708 |

`Tools/Art/ProcessionalCrypt/BuildCast.py` derives the flat-shaded meshes, projected UVs and point-sampled 256-square pixel atlas. Six zero-area faces were dropped. The three character models have static poses. The sword is fitted to the study's existing right-hand pose. The new scene objects reference native mesh assets and a dedicated material reusing the study shader.

`Logs/acceptance/processional-cast/Processional-Cast.mp4` and `Processional-Cast.png` show the serialized models and the study camera in the D3D11 preview. Inspected the four views and decoded all 420 video frames at 1280×720, 30 fps, plus stereo AAC ambience. The broad harness route includes 71 gates for unrecognized standalone art paths. Only Hands and Visual were attempted for this isolated visual change. The mirror guard stopped on Windows CIM before Unity, and neither Unity MCP endpoint reported a connected editor. Play, movement collision and actual URP Game view remain to be reviewed before any production integration.
