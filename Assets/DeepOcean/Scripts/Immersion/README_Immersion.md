# Submarine Immersion – guide

This folder makes the dive *feel* like a heavy research submarine: movement feedback, NOVA ball cues,
water you can see moving past the windows, a depth-based look, a full soundscape and a coordinated
megalodon encounter.

**No existing script was changed.** Everything is new components on the submarine (`Orientation Cube`).
Each one has its own tick box, so you can switch any effect off and get the old behaviour back.

---

## 1. What was found in the project (before building)

| Area | What is there | What it means for immersion |
|---|---|---|
| Driving | `Orientation Cube` is driven by **SubmarineLocomotion + Rotator** (moves the transform). `SubmarineController` has *Control Movement* off: it only does lights, depth and the surface limit. | The new system **measures** the real movement instead of replacing the driver, so the NOVA joystick controls are untouched. |
| NOVA SDK | `Assets/E360/Scripts/NovaController.cs`, mode **MotionCueing**. It reads one Rigidbody every physics step and sends orientation (+ acceleration in the cueing modes) over UDP. | **No vibration, rumble or position channel exists.** Only orientation and acceleration can be sent. |
| The NOVA problem | The submarine's Rigidbody is **kinematic** and moved by its transform, so it reports **zero velocity**. | NOVA's acceleration cueing was always zero – the ball only got the orientation. Fixed by `NovaMotionFeed` (below). |
| Camera | `Orientation Cube / XR Origin (VR) / Camera Offset / Main Camera` with `VRCockpitCamera` (locks the head to the seat). | Camera effects move **Camera Offset**, never the camera, so the seat lock and head tracking keep working. |
| Water look | The Abyssal world already draws fog, water colour, light shafts and caustics by depth. A global URP Volume exists (priority 0). | Not changed. `DepthAtmosphere` adds a gentle layer on top (priority 20). |
| Audio | `OceanAudioManager` (waves, splash, whale song, sonar ping, collision). | Kept. The new soundscape adds the submarine's own sounds alongside it. |
| Megalodon | `MegalodonChase` on `OceanViz_Fish/Megalodon 1` and `2`: hunts your headlights and rams the hull. | `MegalodonEncounter` watches it and drives sound, lights, screen, NOVA and hull together. |
| Cockpit dashboard | `Scripts/Cockpit` (dashboard panels, `CockpitAlerts`). | Warnings are posted to `CockpitAlerts`. If the dashboard's *Hull Integrity* panel is in the scene, it shows the hull value from `HullIntegrity`. |

**Things worth knowing in the existing locomotion** (not changed, your choice):
- `SubmarineLocomotion` → *Turn Bank Factor* (0.35) is added as a **roll speed**, not an angle, so holding a turn
  keeps rolling the submarine further (about 16°/s). `NovaMotionFeed` now gives a gentle bank in turns on the ball,
  so you may want to set *Turn Bank Factor* to **0**.
- *Idle Current Intensity* / *Speed Jitter Intensity* shake the real orientation. `NovaMotionFeed` smooths this out
  before it reaches the ball (*Orientation Smoothing*).

---

## 2. Setting it up (step by step)

1. Open `Assets/DeepOcean/Scenes/DeepOcean_Main_Abyssal.unity`. Make sure you are **not** in Play mode.
2. Menu **Tools > Deep Ocean > Submarine Immersion** and run **one step at a time**. Test each step (section 5)
   before adding the next.

| Menu step | Adds to Orientation Cube | Gives you |
|---|---|---|
| **Step 1 – Movement Feel + NOVA Feedback** | SubmarineMotionState, SubmarineInertia, NovaMotionFeed, CockpitCameraFeel, ControllerHaptics | Heavy momentum, NOVA cues, impact shake, controller rumble |
| **Step 2 – Underwater Environment** | UnderwaterParticles (+ materials in `Assets/DeepOcean/Immersion`), DepthAtmosphere | Particles, bubbles, silt, depth colour |
| **Step 3 – Submarine Soundscape** | SubmarineSoundscape | All submarine sounds |
| **Step 4 – Danger** | HullIntegrity, HullIntegrityDisplay, CockpitWarningLights, MegalodonEncounter | Hull damage, warning lights, the encounter |

3. Press **Ctrl+S** to save the scene after each step.
4. Optional: **Add Example Underwater Current In Front Of Submarine** places a current 60 m ahead.
   Move, turn (the blue arrow is the flow) and scale it in the Scene view.

Undo any step with **Ctrl+Z**, or use **Remove Immersion From Submarine**.

---

## 3. How the pieces talk to each other

```
SubmarineLocomotion + Rotator  ──moves──►  Orientation Cube  (unchanged)
                                               │
                        SubmarineMotionState (the hub) measures every physics step:
                        velocity, acceleration, turn rates, depth zone, rock nearby,
                        seabed below, currents, turbulence, impacts (one event)
                                               │
   ┌──────────────┬──────────────┬─────────────┼──────────────┬─────────────────┬──────────────┐
NovaMotionFeed  CameraFeel   Particles   DepthAtmosphere   Soundscape   HullIntegrity / Lights
   │                                                                          ▲
   ▼                                                        MegalodonEncounter sets the danger stage
NOVA Motion Cue Body ──► NovaController (unchanged) ──UDP──► NOVA Control System
```

### How the NOVA ball gets its motion
`NovaMotionFeed` creates an invisible object, **NOVA Motion Cue Body** (a Rigidbody with no colliders – it touches
nothing), and points `NovaController` at it. Every physics step it copies onto it:

1. the submarine's **real orientation** (lightly smoothed, rate-limited);
2. the submarine's **real velocity** – so NOVA's own *MotionCueing* now feels acceleration and braking;
3. small **comfort cues**, all limited by *Max Cue Angle* (8°) and *Max Cue Rate* (12°/s):
   nose up when ascending / down when descending, a bank into turns, a short damped jolt on impacts,
   and a tiny ~1 Hz wobble in rough water.

`NovaController.cs` itself is not changed, and it only ever sends its normal message formats.
Untick **Feed Nova** and it reads the submarine's own Rigidbody again, exactly as before.

Because the NOVA has **no vibration**, these are done another way instead:
- high-speed vibration → fine camera vibration + water and propeller sound + gamepad rumble;
- impacts → NOVA jolt + sound + camera shake + VR controller / gamepad buzz.

---

## 4. Settings you will most likely change

Select **Orientation Cube** and look in the Inspector. Every value has a tooltip (hover over it).

| Component | Setting | What it does |
|---|---|---|
| NovaMotionFeed | **Cue Intensity** (0.6) | Master strength of all ball cues. **Start at 0.3 for new riders.** |
| | Max Cue Angle / Max Cue Rate | Safety limits for the cues. |
| | Heave Pitch, Turn Bank, Impact Jolt | Size of each cue (degrees). |
| SubmarineInertia | **Inertia** (0.45), Momentum Time | How heavy it feels. 0 = old movement. |
| CockpitCameraFeel | Intensity, **VR Scale** | Camera shake. In a headset the view is never rotated (comfort). |
| UnderwaterParticles | Specks Per Second, **Clear Radius** | Amount of particles; particles closer than Clear Radius (1.7 m) to your eyes are invisible, so the cabin stays clear. |
| DepthAtmosphere | Zones (one look per zone), Transition Time | Colour / darkness per zone, blended gradually. |
| SubmarineSoundscape | Master Volume and one volume per sound | Drop your own clip into any *Your own clips* slot to replace a synthesised sound. |
| MegalodonEncounter | Sonar Range, Approach Range, Imminent Range | When each stage starts (scaled with World Scale). |
| HullIntegrity | Rock Damage, Megalodon Damage | How much each hit costs. |

---

## 5. Testing each feature

Press **Play**. The intro (helicopter, crane, drop) runs first; tick **GameFlow > Skip Helicopter** to go straight to
the drop. Watch the **Read-only** fields of `SubmarineMotionState` and `NovaMotionFeed` in the Inspector while you test.

**Testing the NOVA safely:** first test with the NOVA Control System in its simulator / with nobody inside.
Set *Cue Intensity* to 0.3, check the ball's motion, then raise it step by step. *Status* in NovaMotionFeed shows
whether it is feeding the NOVA.

| # | Scenario | How | What you should see, hear and feel |
|---|---|---|---|
| 1 | **Stationary underwater** | Let go of all controls. | Particles drift slowly and sink. Engine idles low, machinery and electronics hum, an occasional hull creak. *Speed* ≈ 0, NOVA *Cue Degrees* ≈ 0. Nothing shakes. |
| 2 | **Accelerating forward** | Hold W (or the hat forward). | Engine pitch and load rise, propeller wash and water rush grow. Particles stream past and stretch into short streaks. NOVA: you are pressed back (MotionCueing). Let go: a smooth glide to a stop, sounds settle. |
| 3 | **Turning left / right** | A / D (hat sideways, twist). | Hydraulic servo whine. The ball banks gently into the turn (*Cue Degrees* z). While moving, the hull slides a little before following the new heading (inertia). |
| 4 | **Ascending / descending** | Space / Left Ctrl (locomotion keys). | Ball tilts nose-up when rising, nose-down when diving (*Cue Degrees* x, max 4°). Bubbles come more often when diving, hull creaks sooner. |
| 5 | **Different speeds** | Cruise, then hold Left Shift (boost). | Engine pitch climbs, streaks lengthen, fine vibration and turbulence rumble at top speed, gamepad rumbles faintly. |
| 6 | **Mariana Trench** | Dive down the Blue Hole into the Hadal zone (watch *Zone* and *Real Depth*). | The view darkens and loses colour gradually through each zone; more suspended particles; deep rumble grows louder and lower; creaks more frequent. With lights off it is almost black – lights and sonar matter. |
| 7 | **Megalodon attack** | Find a megalodon with the lights ON (F – in this scene L is "level out"). | *Stage* goes: SonarContact (sonar warning, "UNIDENTIFIED LARGE CONTACT") → Hunted (low drone) → Approaching (thumps, amber lights, "KILL THE LIGHTS") → Imminent (red lights, alarm, rough water) → Attacked (heavy boom, camera shake, NOVA jolt, the sub is shoved, hull integrity drops). Switch the lights off and move away → Escaping ("CONTACT LOST"), everything calms down. |

Extra checks:
- **Rock bumps:** fly gently into a rock wall: a ringing impact, small jolt, silt cloud, hull drops a little.
- **Currents:** fly into the example current: the sub drifts sideways, rough-water rumble, NOVA wobble.
- **Seabed:** skim low over the seabed: silt clouds behind you; proximity beeps near rock.

---

## 6. If something is wrong

| Problem | Fix |
|---|---|
| Particles look like squares or don't show | Run Step 2 again (it makes the materials). Check *Clear Radius* isn't too large. |
| Particles visible inside the cabin | Increase UnderwaterParticles > *Clear Radius*. |
| Too dark deep down | DepthAtmosphere > Zones: raise *Exposure* of the deep zones, or lower *Intensity*. |
| Ball cues too strong / uncomfortable | NovaMotionFeed > *Cue Intensity* down, or *Max Cue Angle* down. Untick *Feed Nova* to go back to the old behaviour. |
| A sound is annoying | Set its volume to 0 in SubmarineSoundscape. |
| Movement feels floaty | SubmarineInertia > *Inertia* down (0 = original). |
