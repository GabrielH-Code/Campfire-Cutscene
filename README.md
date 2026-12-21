# Last Light

Real-time cinematic made in Unity for Game Engines 1 (Game Prototype 2), FH BFI Vienna, WS 2026/27.

A ranger reaches an empty camp at dusk, lights a fire, warms herself and falls asleep.
Rain sets in and puts out the fire while she sleeps; the camera rises into the moonlit night.

## Team
- Tristan Hornyanszky: cinematic (Timeline, cameras, animation), lighting, sound, menu, build
- Christoph Hille: visual effects (fire, embers, sparks, rain, ground fog, fireflies)
- Gabriel Herrmann: environment (terrain, forest, camp props)

## Project
- Unity 6000.6.3f1, Universal Render Pipeline, Cinemachine, Timeline
- Main scene: `Assets/Scenes/LastLight.unity` (loads `Campfire.unity`, the environment, additively)
- To watch it in the editor: open `LastLight`, add `Campfire` to the Hierarchy, press Play, choose **Begin**

## Controls
- **Esc**: pause / resume
- **M**: sound on / off

## Folders
| Folder | Content |
|---|---|
| `Art` | Erika (model and animations), materials, menu graphics and fonts |
| `Audio` | ambience, sound effects and music (credits in `Audio/AUDIO_CREDITS.txt`) |
| `Lighting` | post-processing volumes and sky material of the cinematic |
| `Prefabs` | camp fire pit |
| `Scenes` | `LastLight` (cinematic, cameras, menu) and `Campfire` (environment) |
| `Scripts` | playback, menu, lighting and camera logic |
| `Terrain` | terrain data and terrain layers |
| `Timeline` | `MainCinematic`, the whole cinematic |
| `VFX` | particle prefabs, materials and textures |

Third-party asset packages are kept in their own folders; see `CREDITS.md`.
