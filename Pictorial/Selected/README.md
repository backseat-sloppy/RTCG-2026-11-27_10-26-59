# Pictorial shots – the scanned Kay Bojesen monkey

All shots are 1920×1080 Game-view captures (some cropped) from the scenes in
`Assets/RTCG/Scenes`. Re-take any of them: open the scene, press Play,
**P** = clean shot, **Shift+P** = shot with the HUD, **F1** = toggle HUD.
Editor screenshots: *Tools › RTCG › Capture › Editor Screenshot*.

| Files | Exercise | What it shows |
|---|---|---|
| 17Sep_1–4 | 17 SEP product photo (Unity half) | Same monkey, four light rigs: area key + area fill + spot rim · hard directional sun + bounce card · coloured point lights (1/r² falloff on the backdrop) · overhead softbox + warm rim |
| 24Sep_1–3 | 24 SEP camera | Manual-range depth of field pulling focus statue 1 → statue 2, and DoF off |
| 24Sep_4–5 | 24 SEP camera | Sun light switched off: right after (dark), then after automatic exposure has adapted |
| 08Oct_1–2 | 8 OCT Shader Graph | Hologram shader next to the original scan |
| 08Oct_3–4 | 8 OCT Shader Graph | The graph: groups 1–7 (rim, scanlines, texture, flicker, combine, output, vertex glitch) + sticky note |
| 15Oct_1–3 | 15 OCT code shaders | Left: Dissolve (Ronja) · middle: Fresnel rim (Ronja) · right: both combined (bottom-up dissolve, edge glow tinted by the rim) |
| 29Oct_1–4 | 29 OCT optimisation | HUD numbers for: GameObjects · + LODGroup · GPU instancing · instancing + CPU LOD (FPS, draw calls, SetPass, triangles) |
| 05Nov_1–7 | 5 NOV IBL | Own-rendered studio and sunset HDRIs lighting wood / chrome / glossy white monkeys and reference spheres; last one with the HDRI background hidden but still lighting |
| 12Nov_1–3 | 12 NOV analysis | A octree regions + leaf boxes · B PCA axes + oriented box · C voxelised monkey (assembled / exploding), octree colours without boxes |

Notes for the write-up
* 29 OCT: draw calls stay low (~9) even in mode 1 because HDRP 17's GPU Resident Drawer
  already batches the GameObjects via BatchRendererGroup — worth discussing next to manual
  `Graphics.RenderMeshInstanced`. LOD cut triangles ~33 M → ~8 M and roughly tripled FPS.
* 24 SEP: the course notes suggest URP for Unity 6.5+; this project uses HDRP (Unity 6.6) —
  mention it as a choice.
* 5 NOV: the HDRIs were rendered procedurally (`Assets/RTCG/HDRI`), which the brief allows.
