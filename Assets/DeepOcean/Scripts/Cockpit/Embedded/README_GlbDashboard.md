# GLB Cockpit Dashboard – guide

The cockpit instruments now run **on the submarine model's own screens and buttons**, not on floating panels.
The GLB model is not moved, rebuilt or deleted.

---

## 1. What is in the GLB model (`Submarine_Model`)

```
Submarine_Model
└─ Cockpit_Interior
   ├─ Dashboard
   │  ├─ Systems_Screen              (far left)        → SYSTEMS
   │  ├─ Navigation_Screen           (left of centre)  → NAVIGATION
   │  ├─ Depth_Pressure_Screen       (centre)          → DEPTH / PRESSURE + master warning
   │  ├─ Sonar_Screen                (right of centre) → SONAR (your existing sonar picture)
   │  ├─ Creature_Detection_Screen   (far right)       → MARINE SCANNER
   │  └─ Emergency_Button                              → EMERGENCY LIGHTS-OUT
   ├─ Side_Console_Left
   │  ├─ Headlight_Button                              → HEADLIGHTS on/off
   │  ├─ Sonar_Button                                  → SONAR PING
   │  ├─ Engine_Button                                 → flips the Engine screen page
   │  └─ Throttle_Lever                                → follows your forward speed
   ├─ Side_Console_Right
   │  ├─ Engine_Screen                                 → ENGINE / LIGHTS & SONAR
   │  └─ Control_Joystick_Base / Control_Joystick      → follows turning and climbing
   └─ Interior_Lights (Dashboard_Glow, …)              → cabin light mood
```

Each GLB screen is a rounded graphite slab whose front is a glass face (material `Screen_…`) with a baked
picture on it. The five dashboard screens sit on an arc about 1 m (1.04 model units) from your eyes and
already face the seat, so nothing needed re-aiming.

## 2. How a screen is fitted onto the model

`GlbScreenSurface` (on each screen object):

1. **Measures the glass from the mesh** (in Edit mode, by the setup tool): its centre, the direction it faces,
   "up" squared to the glass edges, and its exact size (e.g. Navigation 0.332 × 0.202).
2. At Play it **swaps only the baked picture** for dark glossy glass (`Display_ScreenOff`). The graphite body stays.
3. The **live picture** (one small canvas) sits 1.5 mm in front of the glass, inset 5 % from the edge.
4. A **cover glass** (`Display_CoverGlass`, clear and very smooth) sits over it, so cabin light and reflections slide
   across the picture.
5. A thin **raised bezel** is added around the glass in the screen's own graphite material.

Everything is a child of the screen object, so it moves with the model.

## 3. Where the data comes from

| Screen | Shows | Data |
|---|---|---|
| **Systems** | O₂, battery, hull, engine thrust, water °C, cabin °C | Hull, engine and water are **LIVE**. O₂, battery and cabin are **SIM** (purple mark): the dashboard's models, with the battery drained by the *real* lights, speed and pings. |
| **Navigation** | Compass tape, heading, speed, pitch/roll, route waypoint (bearing, distance, ETA, turn advice), position | **LIVE**. The route is the NavigationPanel route; it is marked **SIM ROUTE** until you give it your own waypoints. |
| **Depth / Pressure** | Depth, zone, pressure (bar/psi), climb/dive rate, depth ladder with the **max operating depth**, master warning band | **LIVE**. The max depth comes from `CockpitTelemetry > Max Operating Depth`. |
| **Sonar** | Your existing `SonarDisplay` picture, with contact rings drawn on top, plus counts, nearest contact, ping mode and the **threat box** | **LIVE**. The sonar itself is unchanged; it is only moved onto this glass. |
| **Marine Scanner** | Target species (field guide), distance/bearing, size, other contacts; turns red in **predator mode** | **LIVE** (CockpitContacts and the sonar's identification). |
| **Engine** | Page 1: thrust ring, speed, motor rpm (estimated), power draw, battery. Page 2: lights and sonar status. | **LIVE**, plus **SIM** for power and battery. |

The floating "Research Cockpit Dashboard" panels are **hidden, not deleted**. Their simulations keep running
invisibly and feed these screens. To see them again, use the menu item *Show Floating Dashboard Panels Again*.

## 4. Setting it up

1. Open `DeepOcean_Main_Abyssal`. Make sure you are **not** in Play mode.
2. Run **Tools > Deep Ocean > GLB Cockpit Dashboard > 1. Set Up GLB Dashboard (screens, buttons, lights)**.
   A window lists every screen it fitted, with the glass size. Each line should start with ✓.
3. Press **Ctrl+S** to save the scene.
4. Optional: **2. Look From Pilot Seat (Scene view)** puts the Scene view where your eyes are.

To undo, press Ctrl+Z, or use **Remove GLB Dashboard**. Materials are saved in `Assets/DeepOcean/Cockpit/Materials`.

## 5. Testing (from the pilot seat)

Press **Play**. Tick *GameFlow > Skip Helicopter* to get to the water faster.

| # | Test | What to do | What you should see |
|---|---|---|---|
| 1 | **Viewpoint** | Sit still and look down at the dashboard. | Five screens in their graphite frames, each with its picture inside the frame (no floating panels in front). Nothing flickers. |
| 2 | **Readability** | Read each screen without leaning in. | Big numbers (depth, heading, speed, %) read easily. Labels are small but readable. If anything is too small, see section 6. |
| 3 | **Depth and speed** | Dive, then climb. | The depth climbs, the ladder fills, *RATE* shows ▼/▲. Pressure rises about 1 bar per 10 m. Speed (kn) changes on Navigation and Engine, and the throttle lever moves. |
| 4 | **Compass** | Turn slowly in a circle. | The tape slides smoothly. N is amber, E/S/W are cyan. The heading counts 000–359, and the joystick tilts while turning. |
| 5 | **Sonar** | Press Tab (or the console **Sonar** button). | *ACTIVE PING*, then the echo picture as before. Amber rings (unknown) turn cyan as animals are identified. |
| 6 | **Scanner** | Approach a fish school, then ping. | Target goes from *UNIDENTIFIED SIGNAL* to the species, its scientific name and a note. *OTHER CONTACTS* lists the next ones. |
| 7 | **Buttons** | Click the left-console buttons with the mouse, or touch them with a VR controller. | *Headlight*: the lights toggle and the cap glows green when on. *Sonar*: a ping, with a cyan flash. *Engine*: the Engine screen flips page. *Emergency*: all lights off. Your keys (F, K, Tab) still work, and the caps always show the real state. |
| 8 | **Megalodon** | Find a megalodon with the lights on. | Sonar threat box: *UNIDENTIFIED LARGE CONTACT* (amber), then *CLOSING x m/s · KILL THE LIGHTS* (red), then flashing *IMPACT ALERT*. The red pulsing MEG ring moves in on the sonar. The scanner switches to *PREDATOR*. Screen edges pulse red, the cabin turns red and the Emergency cap flashes. On a hit, the screens flicker and the hull % drops. |

## 6. Settings you may want to change

| Where | Setting | Effect |
|---|---|---|
| Any screen object > GlbScreenSurface | **Inset**, **Position Nudge**, **Size Scale** | Fit of the picture on the glass. |
| | **Surface Offset** | Raise it slightly (e.g. 0.0025) if the picture flickers against the glass. |
| | Raised Bezel, Cover Glass, Replace Baked Picture | Switch each part of the look on or off. |
| Any screen (NavigationScreen, …) | **Refresh Interval** | How often numbers update. Animations stay smooth anyway. |
| | Alert Edge, Flicker On Impact, Deep Brightness | Reactions to warnings, hits and depth. |
| DepthScreen | Ladder Marks | Depths marked on the ladder. |
| CockpitTelemetry | **Max Operating Depth** | Where the red line and the depth warnings are. |
| CockpitPhysicalButton | Action, Poke Radius, Mouse Click / VR Poke | What a button does and how it is pressed. |
| CockpitControlAnimator | Lever Angle, Stick Angle, Response | How much the lever and stick move. |
| CabinLightMood | Deep Intensity, Danger Amount | Cabin light mood. |

## 7. Notes

- **Performance:** one canvas per screen, plus two tiny canvases for the compass tape and the sonar rings.
  Numbers update 4–10 times a second, and only changed text is redrawn. No extra cameras or render textures.
- **No physics changes:** buttons are pressed by checking their bounds, so no colliders are added to the submarine.
- **Existing scripts:** three small, backwards-compatible additions were made:
  - `CockpitPanel` gained *Show Floating Panel*;
  - `NavigationPanel` gained read-only route values;
  - `ScannerPanel` doesn't move the sonar picture while hidden.
- If a screen stays dark, run **Re-measure Screen Glass** and check the Console for `[GlbScreenSurface]` messages.
