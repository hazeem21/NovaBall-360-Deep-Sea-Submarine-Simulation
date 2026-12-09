# The Meg

**A deep-ocean submarine experience for VR and the Eight360 NOVA ball, built in Unity.**

Pilot a small submarine from the sunlit surface down through every zone of the ocean (sunlight, twilight,
midnight, abyss) to the floor of a hadal trench, where two megalodons hunt anything that shines a light.
The NOVA ball moves your whole body with the submarine, so every dive, turn and impact is felt, not just seen.

---

## Features

- **A full ocean, top to bottom.** The Abyssal Garden world: a sunlit kelp garden, canyons, arches and a wreck,
  and the Blue Hole, a vast shaft falling through every depth zone to an abyssal plain and a hadal trench.
  Depth is mapped to the real ocean (0 to 11,000 m) for the depth gauge, light, sound and wildlife.
- **Adjustable world size.** One *World Scale* setting makes the whole world up to 4x bigger: rock, plants,
  creatures and depth.
- **Living sea life.** 36 real species (OceanViz) placed at the depths where they really live, swimming in
  schools, avoiding rock and finding their way around it with a NavMesh.
- **Animals that react to you.** Small fish, squid and crabs flee from the submarine. Sharks, octopus and other
  big animals stay calm. A heavy submarine pushes small fish aside instead of getting stuck.
- **Two megalodons.** They notice your headlights from up to 150 m away, charge, follow your wake or a NavMesh
  route around rock, and give up when you go dark.
- **Submarine.** Free 360 and Gentle flight modes, boost, headlights and flood lights, a solid seabed you can
  scrape along, wave floating at the surface, an inside/outside view, and a sonar ping that lights up nearby
  creatures.
- **Ocean sound.** Waves above water, a splash on the way down, ambience that gets more muffled the deeper you
  go, hull creaks while descending, radar and sonar pings, whale song, deep-sea creature calls, and a collision
  sound when you hit rock or a fish hits you.
- **VR and NOVA ball.** OpenXR with the XR Interaction Toolkit, plus the Eight360 NOVA controller
  (Tools > Deep Ocean > Add NOVA + Sonar to Submarine).

---

## Requirements

| | |
|---|---|
| Unity | **6000.3.27f2** (Unity 6) |
| Render pipeline | Universal Render Pipeline (URP) 17.3 |
| VR | OpenXR + XR Interaction Toolkit 3.3 (controls set up for Meta Quest controllers) |
| Motion platform | Eight360 NOVA ball (optional) |
| Git | **Git LFS** (models, textures, sounds and terrain are stored with LFS) |

Other packages (installed automatically from `Packages/manifest.json`): AI Navigation, glTFast, Input System.

---

## Getting started

1. Install [Git LFS](https://git-lfs.com) (it comes with Git for Windows), then clone:
   ```
   git lfs install
   git clone https://github.com/erikahawapi/TheMeg.git
   ```
   If models appear pink or missing, run `git lfs pull` inside the project folder.
2. Open the folder in **Unity Hub** with Unity 6000.3.27f2. The first import takes a while.
3. Open the scene **`Assets/DeepOcean/Scenes/DeepOcean_Main_Abyssal.unity`** and press Play.
   The Abyssal world is built into this scene and generates itself at runtime.

---

## Controls

| Action | Keyboard | VR controllers |
|---|---|---|
| Forward / back | W / S | Left stick |
| Turn | A / D | Left stick |
| Up / down | E / Q | Right grip / left grip |
| Pitch / roll (Free 360) | Arrow keys | Right stick |
| Boost | Left Shift | Right trigger |
| Level out | Space | Left Y (secondary) |
| Headlights | L | Right A (primary) |
| Flood lights | K | Right stick click |
| Light brightness | - / = | |
| Flight mode (Free 360 / Gentle) | M | |
| Sonar ping | Tab or P | Left trigger |
| Inside / outside view | C | Right B (secondary) |

While the XR Device Simulator runs, the numpad flies the submarine (8/2 forward and back, 4/6 turn,
1/3 pitch, 7/9 roll, + and - up and down, Enter boost, 0 level out, F lights).

---

## Editor tools

| Menu | What it does |
|---|---|
| **Tools > OceanViz Fish > Add All Fish To Open Scene** | Builds the fish prefabs and places every species at its real depths. Keeps the sizes you set before. |
| **Tools > OceanViz Fish > Fish Amount...** | How many fish to place (more for a bigger world), with an estimate and a recommendation. |
| **Tools > OceanViz Fish > Refresh Animations** | Gives rigged animals (turtle, octopus, squid, cuttlefish) their best swim animation without moving any fish. |
| **Tools > OceanViz Fish > Remove Fish From Open Scene** | Removes the fish (your sizes are remembered). |
| **Tools > Deep Ocean > Add NOVA + Sonar to Submarine** | Adds the Eight360 NOVA controller and the sonar to the submarine. |

**World size:** `Assets/AbyssalGarden/Resources/AbyssalWorldSettings.asset` > *World Scale* (1 to 4).
After changing it, run *Add All Fish To Open Scene* again so the fish are placed in the new world.

---

## Project layout

```
Assets/
  AbyssalGarden/   procedural Abyssal Garden world (terrain, plants, glowing creatures, shaders)
  DeepOcean/       submarine, ocean audio, NavMesh, scenes, URP ocean
  OceanVizFish/    the 36 OceanViz species, schooling and fleeing, megalodon hunt, setup tools
  E360/            Eight360 NOVA ball SDK
  Sounds/          ocean, submarine and creature sounds
  Animals/         extra creature models
```

---

**Author:** Erika binti Hawapi
