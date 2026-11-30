# Deep Ocean – switching to URP with an HDRP-style ocean

This guide moves the **DeepOcean_Main** scene from HDRP to URP and replaces the HDRP Water System
with a custom URP ocean that looks and behaves as close to HDRP as URP allows.

| HDRP feature (before) | URP replacement (after) | File |
|---|---|---|
| Water System ocean surface | Gerstner-wave ocean shader on an infinite camera-following mesh | `URP/Shaders/URPOcean.shader`, `URP/Scripts/URPOcean.cs` |
| Underwater fog / colour / visibility | URP fog + "Underwater" Volume, switched on below the waves | `URP/Scripts/URPOceanAtmosphere.cs` |
| Gradient underwater sky | Camera background = water colour while underwater | `URPOceanAtmosphere.cs` |
| Ocean Zone Manager (five zones) | Same five zones and blending, driving URP fog, sun, ambient | `URPOceanAtmosphere.cs` |
| Exposure / physically based sky | Procedural skybox + tonemapping + bloom | made by the setup tool |
| HDRP terrain material | URP Terrain Lit material (same textures) | made by the setup tool |

Everything else stays: terrain shape, Mariana Trench, depth scale, zones, audio, submarine controller,
XR Origin / Quest, NOVA controller, sonar.

> Honest note: URP fakes underwater light scattering. It can look convincing, but not identical to HDRP.
> In return it is much faster – good for VR.

---

## Part A – Make a backup (5 minutes, do not skip)

1. Close Unity.
2. In File Explorer, right-click the **The Meg** project folder → **Copy**, then **Paste** next to it.
   Rename the copy to **The Meg – HDRP backup**.
   (Or right-click → *Send to* → *Compressed (zipped) folder*.)
3. Open the **original** project again in Unity.

---

## Part B – Switch the project to URP

The URP package and its settings (`Assets/Settings/PC_RPAsset`) are still in the project from the start.
**Do not remove the HDRP package** – some scripts still use it for the HDRP version.

1. **Edit → Project Settings → Graphics**
   → **Default Render Pipeline** = **PC_RPAsset** (drag it from `Assets/Settings`).
2. **Project Settings → Quality**
   - click the **PC** row → **Render Pipeline Asset** = **PC_RPAsset**
   - click the **Mobile** row → **Render Pipeline Asset** = **Mobile_RPAsset**
3. Wait for Unity to finish (shaders recompile – this can take a few minutes).
4. Right-click **Assets/Models/Submarine.glb** → **Reimport** (glTFast rebuilds its materials for URP).
5. Open the **Console**. There should be **no red errors**.

**What you will see now:** pink objects and an empty sea. That is expected – Part C fixes it.

---

## Part C – One click: build the URP ocean

1. Open **DeepOcean_Main**.
2. **Tools → Deep Ocean → URP → Set Up URP Ocean In This Scene**
3. The Console says: `[URP Ocean] Set up complete…`
4. **Ctrl+S**.

The tool:
- turns on **Depth Texture** and **Opaque Texture** on PC_RPAsset (the ocean shader needs both),
- creates **Ocean_URP** (the ocean) with the material `URP/Materials/URPOcean.mat`,
- creates **URP_Global_Volume** (ACES tonemapping + bloom) and **URP_Underwater_Volume**
  (blue colour filter + vignette, switched on only underwater),
- creates **Ocean_Atmosphere_URP** (underwater fog + five zones) and connects the Sun, ocean,
  underwater volume and **Submarine_Rig**,
- gives all **Seabed_Tile** terrains the URP terrain material, and the scene a procedural sky,
- sets URP-friendly brightness: Sun **1.5**, headlights **30**, flood lights **6**, cockpit lights **1**,
- switches **off** (does not delete): **Ocean_Surface**, **Underwater Volume**, the HDRP **Volume Profile**,
  and the HDRP **Ocean Zone Manager** component.

---

## Part D – Fix any remaining pink materials

Pink = a material still uses an HDRP shader. Select it and change **Shader** to the URP one:

| Material | New shader | Settings |
|---|---|---|
| `Materials/Submarine/Cockpit_Glass` (if you made it) | **Universal Render Pipeline/Lit** | Surface Type **Transparent**, Base Map white, alpha ~15/255, Smoothness 0.9 |
| `Assets/Materials/Red`, `Blue`, `Green` (NOVA cube arrows) | **Universal Render Pipeline/Lit** | keep the colour |
| Anything else pink | **Universal Render Pipeline/Lit** | – |

Tip: **Edit → Rendering → Materials → Convert Selected Built-in Materials to URP** only converts
*Built-in* materials, not HDRP ones, so change HDRP materials by hand as above.

---

## Part E – Test

Fly the **Scene view** camera (Ocean_URP and Ocean_Atmosphere_URP preview while not playing), then press **Play**.

| Where | What you should see |
|---|---|
| Above the sea | Rolling waves to the horizon, sky reflections, sun glint, foam on crests |
| Near the start, looking down | The sandy seabed through clear turquoise water |
| Just under the surface, looking up | A bright wavy "window" overhead, dark water at an angle |
| 0–200 m | Bright blue water, ~50 m visibility |
| 200–1,000 m | Darker, twilight, sunlight fading |
| Below 1,000 m | Navy → black; only the submarine headlights light the seabed |
| Hadal (6,000 m+) | Almost black, ~10 m visibility |

Check **Ocean_Atmosphere_URP → Read-only**: *Camera Underwater*, *Current Depth Metres*, *Current Zone Name*.

---

## Part F – Tuning (all in the Inspector)

**Ocean_URP (URPOcean component)**
- **Wave A–D**: (direction X, direction Z, steepness 0–1, wavelength m). Calmer sea: lower steepness (0.05–0.1).
- **Wave Speed**: 1 = natural.

**URPOcean.mat**
- **Shallow / Deep Colour**, **Depth For Full Deep Colour**, **Sky Reflection Strength**, **Sun Glint**,
  **Refraction Strength**, **Ripple Strength**, **Foam Amount**.

**Ocean_Atmosphere_URP**
- **Depth Looks**: per depth – Sunlight, Water Colour, **Fog Density** (visibility ≈ 1.7 ÷ density),
  Ambient. Changes show immediately.
- **Surface Sun Intensity**.

**URP_Underwater_Volume** – colour filter, contrast, vignette of the underwater view.

---

## Part G – VR (Meta Quest)

Nothing changes in the XR Origin set-up. For smooth VR on PC (Quest Link / NOVA PC):
- **PC_RPAsset → Quality → Render Scale** 1.0 (lower to 0.8 if slow), **Anti Aliasing (MSAA)** 4x.
- Keep **Opaque Texture** and **Depth Texture** on (needed by the ocean).

For **Quest standalone** (Android, no PC) you would also need: Android build target, OpenXR Android +
Meta Quest feature, `Mobile_RPAsset`, lower ocean **Resolution** (~150), and a much smaller terrain.

---

## Part H – Optional extras (later)

- **Caustics** (moving light patterns on the shallow seabed): URP **Decal Renderer Feature** + a decal
  with an animated caustics texture that follows the camera and fades out below ~50 m.
- **Light shafts** near the surface: a few soft additive cone meshes under the surface that fade with depth.

Ask for these when Parts A–F work.

---

## Part I – Going back to HDRP

1. Graphics + Quality → **HDRP_DeepOcean** again (reverse Part B).
2. Switch **on** Ocean_Surface, Underwater Volume, Volume Profile, and the Ocean Zone Manager component.
3. Switch **off** Ocean_URP, Ocean_Atmosphere_URP, URP_Global_Volume, URP_Underwater_Volume.
4. Re-run **Tools → Deep Ocean → Build Submarine Rig** only if the light brightness looks wrong
   (or set headlights back with *Headlight Brightness*).
Or simply open your **HDRP backup** from Part A.

---

## Troubleshooting

| Problem | Fix |
|---|---|
| Ocean is black or shows no seabed | PC_RPAsset → **Opaque Texture** and **Depth Texture** must be ticked |
| Ocean invisible | Ocean_URP active? Material assigned? Is the camera's far clip ≥ 20,000? |
| No fog underwater | Ocean_Atmosphere_URP enabled? Its **Ocean** and **Scale Settings** slots filled? |
| Everything too bright / too dark | Sun intensity (Ocean_Atmosphere_URP → Surface Sun Intensity), URP_Global_Volume bloom |
| Submarine lights blinding or invisible | Headlight intensity (Light component) or **Submarine Controller → Headlight Brightness** |
| Red errors mentioning HighDefinition | The HDRP package was removed – reinstall *High Definition RP* in the Package Manager |
