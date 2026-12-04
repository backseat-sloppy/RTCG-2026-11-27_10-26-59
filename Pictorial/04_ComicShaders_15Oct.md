# 15 OCT – Code shaders: the comic monkey

**Scene:** `Assets/RTCG/Scenes/04_ComicShaders_15Oct.unity` (rebuild with *Tools → RTCG → Build Comic Monkey Scene (15 Oct)*)
**Shader:** `Assets/RTCG/Shaders/RTCG_ComicMonkey.shader`, hand-written HLSL for URP. No Shader Graph.
**"Duck":** my scanned wooden monkey.

![Overview](04_ComicShaders_15Oct_1_overview.png)
*Left: Ronja's halftone only. Middle: the two shaders combined. Right: Adrian's outline + cel shading only.*

## The two shaders I picked

| | Source | What it does |
|---|---|---|
| **Halftone** | Ronja Tutorials, *Halftone Shading* | Shadows are drawn as a grid of printed ink dots instead of a smooth gradient, like an old comic book. |
| **Camera Based Outline** | Adrian Miasik, *unityshaders* | A thick, constant-width ink line around the model, plus stepped (toon) lighting and a hard-edged highlight. |

Together they look like a printed pop-art comic panel. The floor uses the same shader too: red Ben-Day dots printed on a yellow ground, and the monkeys cast shadows of big merged dots. The wood is saturated and posterized into a few flat tones, so the monkeys look printed as well.

## How the halftone works

![Ronja halftone](04_ComicShaders_15Oct_2_ronja_halftone.png)

1. **How lit is this pixel?** Half-Lambert `N·L × 0.5 + 0.5`, multiplied by the URP shadow map, gives a value from 0 (dark) to 1 (fully lit).
2. **The dot pattern.** Every pixel gets a dot coordinate from its screen position, rotated 45° like real print screens. `length(frac(uv) - 0.5)` is the distance to the centre of the nearest dot: 0 in the middle, ~1 in the corners.
3. **Compare.** The pattern is remapped into a threshold (`lerp(_RemapMin, _RemapMax, pattern)`). A pixel is lit when its light value is above the threshold. In half-shadow only the dot centres fail, so you get small dots. In deep shadow almost everything fails, so the dots grow until they merge.
4. **Ink.** Unlit pixels get the albedo multiplied by a dark purple ink colour. Lit pixels get albedo × light colour.

## How the outline + cel shading works

![Adrian outline + cel](04_ComicShaders_15Oct_4_adrian_outline_cel.png)

* **Outline = inverted hull.** A second pass draws the mesh again, pushed outwards along its normals, with `Cull Front`. Only the back faces of this fattened copy are visible, and they peek out around the edge of the real model as a black rim.
* **Camera-based width.** The push distance is multiplied by the distance to the camera (`_OutlineWidth × 0.01 × distanceToCamera`). Things far away are drawn smaller, so this cancels out and the line stays the same thickness on screen when you zoom.
* **Cel shading.** Lambert lighting goes through a hard step at `_LightStep`, so there are only two tones: lit and shadow.
* **Toon highlight.** Phong specular `pow(dot(reflect(-V, N), L), gloss)` is stepped at `_GlossStep`, which gives the white "lacquer" spot.

## Combining them

![Combined](04_ComicShaders_15Oct_3_combined.png)

It is one shader with a `_HALFTONE_ON` keyword:

* On: the halftone decides light vs. shadow.
* Off: Adrian's single cel step decides it.

The outline pass and the stepped highlight are added on top in both cases. All three monkeys use the same shader with different material settings. With outline width = 0 the hull pass discards itself (`clip`).

## Quirks, and how I made them work

1. **Both shaders were written for the Built-in pipeline.**
   * My project runs URP, so I rewrote them in HLSL with URP's `Core.hlsl` / `Lighting.hlsl` instead of `UnityCG.cginc`.
   * Lights and shadows now come from `GetMainLight(TransformWorldToShadowCoord(...))`.
   * All properties sit in `CBUFFER_START(UnityPerMaterial)` so the shader stays SRP Batcher compatible.
2. **URP silently ignored Adrian's outline pass.** URP only draws passes whose `LightMode` tag it knows. A second untagged pass is skipped without any error. The fix was to tag the main pass `UniversalForward` and the outline pass `SRPDefaultUnlit`. URP runs both for the same object.
3. **Adrian's distance bug.** The original computes the camera distance from a clip-space position multiplied by the object-to-world matrix, which mixes two coordinate spaces. I do the push in world space, using the real world position and `GetCameraPositionWS()`.
4. **The outline cracked open on the scan.** My monkey is a photogrammetry mesh that is split along its UV seams. Vertices in the same spot have different normals, so the hull tears apart at every seam. The scene builder bakes an *averaged* normal per position into UV channel 3 (`Assets/RTCG/Generated/default_SmoothOutlineNormals.asset` (the scan's mesh is called "default")). The outline pass pushes along that normal instead.
5. **Dots "swim" over the model (the shower-door effect).** Ronja's dots live in screen space. When the monkey rotates or the camera orbits, the dots stay glued to the screen while the surface slides underneath. To fix this, I measure the dot coordinates from the monkey's pivot position on screen and scale them by its distance to the camera. The dot grid then travels and zooms with the monkey. Press **A** in Play mode to toggle between the two and watch it while orbiting. The floor has the same problem much worse: you orbit over it, so screen-space dots look like a dotted window floating in front of the scene. The floor therefore uses a third mode (`_WorldDots`): the dot grid comes from the world position `xz`, in dots per metre. The dots are printed on the ground, so they move with it and shrink with perspective.
6. **Stretched dots.** Screen UVs go 0–1 on both axes, but the screen is 16:9. Multiplying x by the aspect ratio keeps the dots round.
7. **Aliasing.** A hard `step` makes the dots, cel edge and highlight shimmer. Each edge is `smoothstep(t - fwidth/2, t + fwidth/2, x)` instead. `fwidth` tells how much the value changes from one pixel to the next, so the edge is always exactly one pixel soft at any zoom.
8. **No texture needed.** Ronja's tutorial uses a dot texture made in Shadron. I generate the pattern procedurally with `frac` and `length`, so it is infinitely sharp and has no texture to import.
9. **Shadows and depth.** A custom shader doesn't get URP's shadow or depth passes for free. I wrote a `ShadowCaster` pass (with `ApplyShadowBias` against shadow acne) and a `DepthOnly` pass, so the monkeys cast shadows onto the dotted floor.
10. **Stars instead of dots.** On the floor the threshold made ink land in the *corners* of each cell, where the pattern is highest. The shapes between four round holes look like little four-pointed stars. Swapping the remap (min 1, max 0.24) makes the threshold highest in the cell *centre*, so ink lands there as round Ben-Day dots. A new `_InkTint` slider prints the floor's ink as flat red instead of multiplying it with the floor colour.
11. **The horizon line wouldn't fade.** I tried fog to fade the dotted floor into the backdrop, but two things got in the way:
    * URP computes fog **per vertex**, and a Unity plane scaled up is just a few 20 m quads, so the fade was smeared across huge triangles. I moved `ComputeFogFactor` into the fragment shader.
    * Perspective squeezes 8–30 m of floor into a thin strip just under the horizon, so even correct fog left a hard edge.

    What finally fixed it was three things together:
    * The dots are printed on the ground (quirk 5), so they shrink with distance.
    * Once a dot cell is smaller than ~4 pixels, it fades out instead of aliasing into moire stripes (`ddx`/`ddy` of the dot coordinates measure the cell size on screen).
    * The floor's base colour is solved in the builder so that, lit by the sun, it exactly equals the backdrop colour.

    Together these make the floor dissolve into the backdrop with no visible horizon, even when you orbit low. The default camera also looks down 20° so the floor fills the frame.

12. **Dotted shadows instead of ink blots.** In a cast shadow the light value drops to 0, which is below every threshold, so the floor's shadows printed as solid red shapes. `_ShadowLift` leaves some light in the shadow (0.55 on the floor), so a shadow becomes large dots that almost touch, just like a printed tone.
13. **Posterizing broke the colours.** Rounding r, g and b to a few steps each turned the brown wood green and magenta in places, because each channel jumps at a different point. Posterizing only the *brightness* (and scaling the colour to match) keeps the hue. The steps are taken on `sqrt(luma)`, so they look evenly spaced instead of all bunching up in the darks.

## Controls (Play mode)

**1** overview · **2–4** close-up of each monkey · **A** anchored / screen-space dots · **T** turntables on/off · **H** labels · **P** save a clean image to `Pictorial/` · right-mouse orbit, scroll zoom.
