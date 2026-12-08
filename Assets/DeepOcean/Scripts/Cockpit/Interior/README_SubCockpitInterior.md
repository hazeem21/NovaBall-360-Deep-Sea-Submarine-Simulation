# Submarine Cockpit Interior – guide

The submarine cockpit was redesigned on top of the existing GLB model, using the same approach as the research
helicopter: everything is built by one editor tool, sits on real surfaces measured from the model, and can be
removed again with one click. The GLB model is not replaced. Its proportions, the NOVA ball locomotion, the camera
and the gameplay scripts are unchanged.

## 1. Build it (one time)

1. Open `DeepOcean_Main_Abyssal` and make sure you are **not** in Play mode.
2. If you have never run it, run **Tools > Deep Ocean > GLB Cockpit Dashboard > 1. Set Up GLB Dashboard** first.
   That tool puts the live screen programs on the GLB screens.
3. Run **Tools > Deep Ocean > Submarine Cockpit > Build Interior**.
4. Press **Ctrl+S** to save the scene.

To undo it, press Ctrl+Z, or run **Tools > Deep Ocean > Submarine Cockpit > Remove Interior**. That puts the original
materials back and returns the screens to where they were. You can run Build Interior again at any time. It removes
its old parts first.

**Capture Preview Shots** saves twelve pictures from the pilot's eyes into the `SubPreview` folder, next to `Assets`.
**Look From Pilot Seat** moves the Scene view to the pilot's eyes.

## 2. What it changes

| Part | What you see | Where it is in the Hierarchy |
|---|---|---|
| **Paint scheme** | The yellow trim is now brushed titanium. Panels are dark navy, the structure is charcoal and the seat is navy leather. The green and amber diamond lamps are now a calm teal. The yellow on the outside hull is not changed. | Materials in `Assets/DeepOcean/Cockpit/Materials` (`Sub_*`) |
| **Screen aiming** | All six screens face the pilot's eyes. The **Systems** and **Marine Life Scanner** screens are raised into pods at the ends of the dashboard arc, so the side consoles no longer hide them. | The screens themselves (their old positions are remembered) |
| **Display housings** | Each screen has a back shell, a deep black bezel with a titanium inner lip, a titanium trim ring, a sun visor with a cyan light line, soft keys, two brightness knobs, a name plate and a green power LED. | Each screen > `SubCockpit_Housing` |
| **Annunciator row** | Ten lamps on the lip below the screens: MASTER CAUTION, MASTER WARNING, HULL, DEPTH LIMIT, O2 LOW, BATT LOW, LARGE CONTACT, IMPACT, SONAR PING and HEAD LIGHTS. | `SubCockpitUpgrade > Annunciators` |
| **Dashboard trim** | A cyan LED line along the front of the lip. | `SubCockpitUpgrade > DashboardTrim` |
| **Consoles** | Titanium edges and a cyan edge light. On the left: a THRUST scale beside the throttle and a working **FLOOD** button. On the right: a HELM plate under the joystick. | `SubCockpitUpgrade > Consoles` |
| **Overhead panel** | A ceiling console with a **Life Support** display, bus switches, circuit breakers and a dome light. Look up to see it. | `SubCockpitUpgrade > OverheadPanel` |
| **Lighting** | A soft white flood from the dome light onto the dashboard, and two cyan glows over the consoles. | `SubCockpitUpgrade > CockpitLights` |
| **Screen look** | All screens have a new header with spaced lettering, a cyan accent, a LIVE / SIM tag and corner marks. The outline only appears when there is a warning. Navigation and Sonar have new layouts that no longer overlap. | `CockpitScreen.cs` and the screen scripts |

The builder also fixed the **Sonar screen**. An earlier setup had replaced its glass material, so it was never fitted
and the old green radar square showed instead. It is now measured from the slab's glass, so the sonar picture is
inside a proper frame with the contact list beside it.

## 3. Where the data comes from (nothing is made up)

| Shows | Source | Live or simulated |
|---|---|---|
| Depth, pressure, heading, speed, water temperature, sonar pings, headlights, flood lights | `CockpitTelemetry` (the real submarine and the world's depth zones) | **LIVE** |
| Hull, IMPACT lamp | `HullIntegrity` / `HullIntegrityPanel`, the hub's impacts | **LIVE** |
| LARGE CONTACT lamp | the megalodon encounter stage | **LIVE** |
| MASTER CAUTION / WARNING | the most serious alert in `CockpitAlerts` | **LIVE** |
| O2 LOW, BATT LOW, cabin temperature | the dashboard's oxygen, battery and cabin models | **SIM** (shown in purple) |

The lamps stay dark while everything is fine, like a real caution panel. Status lamps (HEAD LIGHTS, SONAR PING) light
while that system is working.

The overhead **bus switches, circuit breakers, soft keys and brightness knobs** are set dressing. They don't do
anything, and nothing on them claims a reading. The **FLOOD** button is real: it toggles the flood lights, the same as
the K key.

These data objects used to live on the "Research Cockpit Dashboard" object, which is no longer in the scene. If
any are missing, Build Interior adds them again, hidden, on `Submarine_Model > Cockpit Systems (data for the GLB screens)`.

## 4. Things you may want to adjust

| Where | Setting | Effect |
|---|---|---|
| `CockpitLights > DashboardFlood` (Light) | Intensity (1.1) | Brighter or darker dashboard. |
| `CockpitLights > ConsoleGlow_*` | Intensity (0.55) | The cyan glow over the consoles. |
| Any lamp (`SubAnnunciator`) | Glow | How bright a lit lamp is. |
| `SubCockpitBuilder.cs` | `moveToAngle` / the `-0.152f` height | Where the two outer screen pods sit. |
| `SubCockpitBuilder.cs` | `Eye` | The point all screens are aimed at. |

If you change anything in the builder, run **Build Interior** again. Changes you make by hand under
`SubCockpitUpgrade` are replaced when you rebuild.
