# MetaTT: moving the midterm into the Meta SDK

Written 2026-11-29 with Claude. Source projects: `TableTennisMidterm` (XR Interaction Toolkit, VR only) and `HW11MetaSDK` (Meta XR SDK, MR).

## What the project is made of

| Part | Taken from |
|---|---|
| Unity 6000.3.24f1, `Packages/manifest.json` and lock file | HW11MetaSDK, unchanged (Meta XR Core, Interaction SDK and MR Utility Kit 209.0.0, URP 17.3.0) |
| `ProjectSettings/`, `Assets/XR`, `Assets/Oculus`, `Assets/Resources`, `Assets/Plugins`, `Assets/Settings` | HW11MetaSDK (the Meta setup that already ran on the Quest 3) |
| `TimeManager.asset` (180 Hz physics) and `DynamicsManager.asset` | TableTennisMidterm: the ball and rubber tuning depends on them |
| `Assets/Settings/Mobile_RPAsset.asset` | The midterm's "Table Tennis Quest URP" values (render scale 1, MSAA 4x, shadows) on HW11's renderer. HDR stays off, which passthrough needs. |
| `Assets/TableTennis/` meshes, materials, physics materials, textures, baked lighting | TableTennisMidterm, copied with their `.meta` files so every reference keeps its GUID |
| Product name `MetaTT`, Android id `com.zi.metatt` | new |

## The two rooms

- **AssemblyRoom** (first scene, mixed reality). Passthrough, the Meta camera rig with the Interaction SDK rig, and the midterm workbench with everything on it. There are no virtual walls: the real room is the room. `RoomStartPose` brings the bench to the player when the scene starts (the midterm's station 2 pose, 0.85 m from the bench centre).
- **PlayRoom** (virtual reality). The midterm studio scene itself with its baked lighting. The XR Origin, the XR Interaction Manager, the teleport pads and the workbench are removed; the Meta rig is added; `RoomStartPose` puts the player at the midterm's "1 - Table center" station.
- **Switching.** Hold right **B** and left **X** together for 0.6 s (`RoomSwitcher`). Both controllers buzz while holding, the view fades to black, the other scene loads. In the Editor, hold **R**.
- Thumbstick locomotion of the Interaction SDK rig is switched off in both rooms.

## Scripts (`Assets/TableTennis/Runtime`, namespace `TableTennis`)

Ported scripts keep the midterm file's GUID, so scene components kept their values.

| Script | State |
|---|---|
| ContinuousContactFriction, LampDust, ServingMachine, StationSound | unchanged |
| GlueCoating | rewritten for build 6: liquid glue that is squeezed out in a blob and spread with the roller (builds 6 and 8) |
| GlueSurface, GlueStatusLabel | new in build 8: per surface (blade, rubber), when it is done and what to do next; shown on a panel row and a label on the mat |
| TableTennisBall | ported: held state from the Interaction SDK; ignores the rig's colliders |
| TableTennisRacket | ported: contact model unchanged, impact haptics through OVRInput. Build 11: for a held racket the contact model takes the racket's velocity from `PhysicalHold` |
| InteractionFeedback, WorkbenchReturn | ported |
| HandheldInspectionLight | removed in build 6 (the flashlight is not part of this project) |
| AssemblyStation | ported, parts arrive through `AssemblySocket`. Since build 6: four steps per face (place blade, glue, attach rubber, trim); glue is poured and spread on the blade and on the rubber sheet (build 6: blade only); no rolling step |
| AssemblySocket | rewritten as a stage-gated snap zone (trigger volume, seats a released part at the attach pose) |
| AssemblyPiece | rewritten: lock by disabling the part's grab interactables |
| AssemblyTool | ported. Since build 6: the bottle squeezes out a falling stream of glue with the trigger (bare hand: tip it nozzle-down), the roller spreads glue, the knife cuts with the trigger held |
| HeldState, ControllerHaptics, RoomSwitcher, RoomStartPose | new |
| ControllerAlignedGrip | new in build 6: a held tool takes a fixed place and angle in the controller (knife and roller along the pointing direction, bottle upright in the fist); hides the controller model meanwhile |
| PhysicsDefaults | new: re-applies the midterm's 1 mm contact offset and 12 solver iterations at start-up, because Meta's Project Setup Tool resets them to 10 mm and 8 in `DynamicsManager.asset` when a build starts |
| RacketControllerGrip | **not rebuilt**: keeps the measured grip trim only. (Until build 10 the racket was held with the default kinematic grab and a swing did not move the ball; build 11 does this with `ControllerAlignedGrip` + `PhysicalHold`.) |
| MountedLampJoint, LampBrightnessDial | **not rebuilt**: data kept, lamp lit at its saved setting, no hand interaction |
| RoomSessionTools | `ResetBalls()` kept; the push button's poke interaction is not rebuilt |
| PlayerHeight, PlayerHeightPanel | new in build 10: the player's height in PlayRoom (rig lift from the entered body height, a fine-tune and one standing measurement), set on a panel worked with Y, the thumbsticks and A |
| RacketRest | new in build 10: the two rackets on the player's end of the table; a racket that is let go returns, the spare is put away while one is held |
| WelcomePanelClose | new in build 10: A closes PlayRoom's welcome panel |
| PhysicalHold | new in build 11: moves a held racket through physics (kinematic `MovePosition` / `MoveRotation` every physics step), so a swing strikes the ball with the hand's speed; publishes that velocity for the contact model |
| RacketLock, ButtonTap | new in build 12: the midterm's B lock (tap B: the racket stays in the hand without the grip button; tap again to let go). `ButtonTap` tells a tap of B or X from the B + X hold |
| TableTennisMatch, AiOpponent, MatchBall | new in build 12: a match against an opponent (flow, score, buttons; the opponent's play and its figure; the match ball and what it touches) |
| BallFlight, OpponentStrokes, RallyReferee | new in build 12, no scene access: flight prediction and aiming; the opponent's choice of strokes, serves and mistakes; the rules of a rally |
| ServingMachineButtons, StickRepeat | new in build 11: the serving machine worked from the controllers (A, both thumbsticks); `StickRepeat` is the shared held-stick repeat, also used by `PlayerHeightPanel` |

Not carried over: `FixedStationTravel` (replaced by the two rooms), `RacketHoldControls` (the B lock, to be rebuilt with the racket hold), `ProbeComparison` and `EditorStandingPreview` (homework helpers), and the midterm's `Editor/` validation scripts (they drive XR Interaction Toolkit).

## Grabbing

Every object the midterm made grabbable has what the Interaction SDK grab wizard writes: a `Grabbable` on the object and an `ISDK_HandGrabInteraction` child with a `HandGrabInteractable` (hands) and a `GrabInteractable` (controllers). The field layout was copied from HW11's `Mug.prefab`.
PlayRoom: 3 practice balls, 10 machine balls, the practice racket. AssemblyRoom: blade, red and black rubber, glue bottle, roller, trimming knife.

## Not working yet

- World-space panels cannot be pointed at or poked. Since build 10 the welcome panel closes with A and the height panel is worked with buttons; since build 11 the serving machine is too.
- Racket: B lock rebuilt in build 12. Since build 10 the play-room rackets sit in the controller through `ControllerAlignedGrip`; since build 11 a swing drives the ball (`PhysicalHold`).
- Lamp joints and dial, the "return loose balls" button.
- The baked lightmap of PlayRoom still contains the removed workbench's shadow on the floor. Rebaking fixes it.
- AssemblyRoom shows the virtual oak bench. Aligning the station to a real table (MRUK) is the next MR step.

## How the scenes were made, and what was checked

The scenes were converted outside Unity by editing the scene files as text: whole objects were removed or copied between files, and references to removed objects were set to none. Checks run on the result:

- All 22 scripts compile against the Unity 6000.3.24f1 engine assemblies and the Meta XR SDK 209 assemblies taken from HW11's `Library/ScriptAssemblies` (C# 9, with and without `UNITY_EDITOR`).
- Both scenes: no reference to a missing object, every component listed on its GameObject, parent and child lists agree, scene roots agree. The same checks pass on the untouched Unity-written source scenes.
- Every asset GUID referenced from the two scenes and from `Assets/TableTennis` exists in this project or in a package. No `.meta` without an asset and no asset without a `.meta`.

## First build (2026-11-29)

- The project opened in Unity 6000.3.24f1 and the scripts compiled there.
- `Assets/TableTennis/Editor/QuestBuildTools.cs` builds from the "Meta Quest" build profile: menu **MetaTT > Quest**, or one word (`build`, `run`, `build-and-run`, `log`) in `ProjectNotes/quest-build-command.txt`. Status goes to `quest-build-status.txt`, the build summary to `quest-build-report.txt`, the headset's Unity log to `quest-logcat.txt`.
- Build 1: succeeded, 0 errors, 354 warnings, 14 min 55 s, `Builds/Quest/MetaTT.apk` (113 MB, release, IL2CPP, ARM64). App label `MetaTT`, id `com.zi.metatt`. Installed on the Quest 3 and started through adb.
- The headset log shows the player starting and OpenXR initialising, then the app pausing because the headset was not being worn. No scene had run yet, so **nothing about the two rooms is confirmed on the headset so far**.
- Build 1 does not contain `PhysicsDefaults` (added afterwards).
- Build 2 (04:11): adds `PhysicsDefaults` and `[MetaTT]` log lines from `RoomSwitcher` and `RoomStartPose`. 0 errors, 2 min 50 s. Installed; not looked at on the headset.
- Zack looked at build 1 on the headset (assembly room only). Result: the bench appears, but as a virtual model; the station should be on the real table.

## Station on the real table (2026-11-29, build 3)

What changed in `AssemblyRoom`:
- `[BuildingBlock] MR Utility Kit` added (same settings as HW11: load on start-up, world lock on, device data with the sample rooms as fallback). On the headset `RealTableStation` switches it to device data only, so a sample room can never be mistaken for the real one.
- The virtual worktop, legs, shelf and oak staves now sit under one object, `Bench furniture`.
- `Room control` has a new `RealTableStation` component, and `RoomStartPose.realTable` points at it.
- The inspection light got `WorkbenchReturn` like the other loose items.

How `RealTableStation` works:
1. Waits up to 4 s for MR Utility Kit to load the room scan (the screen stays black meanwhile). If nothing arrives, `RoomStartPose` brings the virtual bench to the player as before, and the table is still taken if the scan arrives later (for example after the spatial data prompt).
2. Looks at every anchor labelled TABLE, at all four edges of its top face, and keeps the edges where the layout fits: at least 0.925 m along the edge and 0.56 m deep, top between 0.3 and 1.4 m above the floor. The edge nearest the player's head wins. The log says why if none is used.
3. Moves the station root so bench space lines up with that edge: the work surface (bench y = 0.9) on the tabletop, bench +Z towards the player, bench z = 0.265 on the table edge. Along the edge it stands where the player stands, kept inside the table.
4. Switches off `Bench furniture`, the task lamp with its dust, and the inspection-light label.
5. Moves the loose items to the compact layout in the component's `spots` list (bench-space positions, editable in the Inspector). The 2.4 m bench layout does not fit a desk; the compact one needs 1.15 m and tolerates 0.925 m by sliding the side columns in.
6. Adds an invisible 6 cm slab collider under the real tabletop (`Real table surface`, child of the table anchor) so parts rest on it.

Compact layout, seen from the player: cutting mat and jig in the middle with the mat's near edge 9 cm from the table edge; blade on the mat right of the jig, handle towards the player; the two rubber squares and the glue in a column on the right; tool tray with knife and inspection light on the left, roller in front of it; tutorial panel over the far side.

Not there yet on a real table: the task lamp (no room for it on a desk, and its joints are not rebuilt), shadows on the real surface, hands or real objects hiding virtual ones, anything for the floor (dropped items come back to their place instead).

## Build tool, as of build 3

- Commands: `build`, `run`, `build-and-run`, `log`, `refresh` (import and compile only).
- Before importing, the tool saves and closes the open scenes and opens them again afterwards. Otherwise a scene file changed on disk while open stops the Editor with a "modified externally" question.
- On `run` / `build-and-run` the headset log buffer is enlarged to 16 MB and cleared, so `log` returns everything the app wrote since that start (Unity lines plus Android crash reports).

## Blade model from the reference video (2026-12-02, build 4)

- Zack tried build 3 at his table ("relatively nice") and sent a 20 s phone video of a STIGA Defensive Classic blade to model the blade from.
- `Tools/BladeModel/` (Python, outside `Assets`) builds the model: outline traced from one face-on frame, scaled to the published head size 165 x 156 mm (no ruler in the video), 100 mm straight handle 29 x 23 mm with the sloped cut at its top, no badges, inlays or logos (Zack's decision), generated limba and handle textures in the colours sampled from the video. Its README has the details and how to rebuild.
- `Assets/TableTennis/Editor/BladeModelImporter.cs` (menu **MetaTT > Models > Import Blade Model**) writes the meshes over the existing assets in `Assets/TableTennis/Completion` (blade, handle, fitted rubber, sheet centre, glue film, 24 trim wedges), sets up the materials (`Assets/TableTennis/Models/Blade`), and in AssemblyRoom moves the 24 trim marks, the 8 blade colliders and the glue area to the new outline. Result in `ProjectNotes/blade-import-report.txt`.
- Kept from the midterm blade on purpose: its local frame (handle top at x = 0.070, rubber centre at x = 0.150) and the 6 mm plate thickness (real: 5.2 mm), so the jig, the rubbers and the glue film still fit.
- The assets and the scene as they were before are in `ProjectNotes/backup-2026-12-02-before-new-blade/`.
- The import re-saved `AssemblyRoom.unity` from the Editor; any copy of the scene taken before 2026-12-02 is out of date.
- Build tool: new command `menu <menu path>` (imports, compiles, runs that menu item).
- PlayRoom's practice racket is still the old imported paddle; only the assembly blade changed. (Changed in build 10, see below.)
- PNG files delivered from the Claude session arrive with an extra `caBX` (content credentials) chunk; the pixel data is unchanged, so compare image data, not file checksums.

## Liquid glue, tools that follow the controller, no flashlight (2026-12-02, build 6)

Zack's requests after build 5: remove the flashlight; a held knife or roller should face the way the controller faces; the roller is no longer used after the rubber is placed, it spreads the glue instead; the glue is squeezed out of the bottle as a liquid (trigger) and brushed over the whole blade.

- **Flashlight removed**: the `Handheld inspection light` object, its label, `HandheldInspectionLight.cs` and its two materials. Copies are in `ProjectNotes/backup-2026-12-02-before-liquid-glue/`, together with the scene and the changed scripts as they were.
- **`ControllerAlignedGrip`** (new; on the glue bottle, the roller and the knife) registers itself as the Grabbable's one-hand transformer. With a controller in the hand it places the tool from the controller's pose (OVRInput pose in the rig's tracking space): the tool's grip-pose child sits at `offsetInController` and faces the way the controller points, turned by `turnInController`. The tool settles in over 0.12 s. Bare hands keep the SDK's free grab. Values written by the setup: knife offset (0, -0.005, 0.045), roller (0, 0, 0.05), bottle (0, -0.01, 0.05) with the nozzle turned 35 degrees down. These were first guesses; Zack found the bottle and the knife wrong in the headset, and build 7 replaced all three (see below).
- **`HeldState`**: with two hands on an object it now reports the hand that grabbed last and still holds (before: the last hand to grab, even after that hand let go).
- **Glue**: `GlueCoating` is now a liquid on a 128 x 128 grid, with the amount per cell measured in film thicknesses. Bottle (`AssemblyTool`): the trigger is the squeeze; a stream leaves the nozzle at 0.25 to 0.8 m/s, falls under gravity (drawn by the bottle's `Glue stream` LineRenderer), and where it lands on the blade it leaves a puddle that slowly runs out. Roller: its head (the CapsuleCollider) lifts glue that stands above film thickness and lays a film where there is none. The face is ready when at least 90 % of it is coated and at most 3 % still stands in puddles. In build 6 glue went on the blade only; build 7 put the rubber sheet back (see below).
- **Stages**: place blade, glue, attach rubber, trim. The rolling (pressing) step is gone; when the rubber seats, the cutting guide appears at once.
- `Assets/TableTennis/Editor/AssemblyToolSetup.cs` (menu **MetaTT > Setup > Set Up Assembly Tools**) made the scene changes; its report is `ProjectNotes/assembly-tool-setup-report.txt`. It can be run again, and it never overwrites a tool that already has a `ControllerAlignedGrip`.
- Checked: everything compiles; the setup report lists all three tools and the removals; build 6 finished with 0 errors. The real `GlueCoating` code was also run outside Unity through pour-and-roll sessions (glue is conserved; one face worth of glue plus rolling reaches "ready"; too little glue does not; far too much does not get stuck).
- Not checked by me: anything in the headset. Build 6 was not installed from the session (adb reported the Quest as `unauthorized`); Zack got it onto the headset himself and tried it, see build 7.
- Where to tune: glue amount per second, stream speed and roller load are the constants at the top of `AssemblyTool.cs`; puddle depth, how fast puddles run out and how close the roller must be are at the top of `GlueCoating.cs`; the "ready" thresholds are at the top of `AssemblyStation.cs`.

## Build 7 (2026-12-02): after Zack tried build 6 in the headset

Zack's feedback on build 6: the bottle sat in a "weird position" (it should be picked up and used like a bottle); the knife was too far forward (he was holding its bottom end and wants to hold the middle "like an actual knife"); and both the blade and the rubber have to be glued. He said nothing about the stream, the puddles, the amount of glue, the roller or the blade model.

- **Bottle**: stands upright in the fist, nozzle at the thumb end; tip the hand to pour. Grip numbers: offset (0, -0.013, -0.008), turn (-60, 0, 0). Reasoning: the controller's z axis is the way it points, and the fist closes around an axis about 60 degrees up from that. The 60 degrees is an estimate from how Touch controllers are shaped, not a measurement.
- **Knife**: offset (0, 0, -0.015). The middle of its handle is now at the controller, 6 cm further back than in build 6.
- **Roller**: moved back the same way, offset (0, 0, -0.01). Zack did not mention the roller; it had the same "held at its end" placement as the knife, so it got the same correction.
- **Controller model hidden** while a tool sits in it (`ControllerAlignedGrip.hideController`, on by default; it sets the rig's `ControllerVisual.ForceOffVisibility` for that hand and clears it on release). Without this a tool held at its middle would mostly be inside the controller model. Zack did not ask for it; untick it on a tool to get the controller back.
- **Glue on both surfaces**: the glue step needs the blade face and that face's rubber sheet, each at least 90 % coated with no puddles left. The sheet takes glue where it lies, glue side up; turned over or tilted past 60 degrees it takes none. The panel shows "Blade n % | Rubber n %". The sheet is 0.0324 m2, so it needs about 6 s of full squeeze at the current rate (the blade about 3.7 s). The roller now carries up to 0.035 m2 of film (was 0.02), so spreading one sheet loses nothing.
- `AssemblyToolSetup` has a second menu, **MetaTT > Setup > Reset Tool Grips To Defaults**: it writes the grip numbers in the script over the ones in the scene. The first menu still never overwrites.
- Checked: compiles; the setup report shows the three grips reset; the glue code was run outside Unity again, now also with a square sheet (ready after rolling) and a turned-over sheet (takes nothing). Build 7: 0 errors, installed and started on the headset from the session (adb is authorized now); the start-up log shows no errors from the app, but nobody was wearing the headset yet.
- **Not checked**: how the three tools now sit in the hand, whether the hidden controller looks right, and gluing the rubber sheet on the real table. Waiting for Zack.

## Build 8 (2026-12-06): glue that needs little, and a guide that says what to do

Zack showed build 7 to Prof. King. Feedback: the guide is not helpful or directive in the gluing section; the glue is wrong (a lot of it is needed, practically all over the blade, before the roller does anything useful); the "working board" should be extended so players see that both the rubber and the blade get glue; instructions should be direct and short. Asked which board, Zack chose both: the work mat on the table and the guide panel.

- **Glue amounts**: a blob the size of a coin now holds a whole blade face. `GlueCoating.PuddleLimit` 7 -> 30 (smaller, thicker blobs), `AssemblyTool.GlueRate` 0.0055 -> 0.04 m2 of film per second: about half a second of full squeeze for the blade, about a second for the rubber sheet. A surface is done at 85 % coated (`GlueSurface.CoatedEnough`); it is then levelled to one even coat and takes no more glue. The "no puddles left" rule is gone.
- **Roller**: counts as touching from 2.5 cm above the surface to 3 cm pushed through it (nothing stops the hand at a virtual surface). Its head turns white while it carries glue (`AssemblyTool.rollerSurface`).
- **`GlueSurface`** (new, plain class): one per surface per glue step. Decides the next step: SQUEEZE GLUE (nothing on it), ROLL IT OUT (a blob lies on it, or it is partly coated and the roller still carries glue), ADD GLUE (spread as far as it went, not enough), DONE.
- **`GlueStatusLabel`** (new): shows that step and a bar. Four of them: a BLADE and a RUBBER row on the guide panel ("Glue checklist", shown during the glue step instead of the ordinary progress bar, now grouped as "Step progress") and a BLADE and a RUBBER label lying on the mat in front of each surface.
- **Guide text**: one short sentence per situation, written in `AssemblyStation.Refresh` and `ShowGlueGuide`, for the surface worked on last: "Pick up the GLUE. Squeeze the trigger over the BLADE." / "Pick up the ROLLER. Roll the glue over the whole BLADE." / "Not enough glue. Squeeze a little more onto the BLADE." The other steps were shortened the same way. Step line: "STEP 2 OF 4 / RED SIDE".
- **Work mat**: 75 cm wide (was 65), extended to the player's right (bench x from -0.425 to 0.325). A teal square at bench (-0.27, 0.01) marks the rubber's place, next to the blade.
- **Layout**: the red rubber starts on that square. The black rubber is inactive until the red side is finished; `AssemblyStation.PutOnRubberPlace` then puts it on the square. The bare blade starts behind the square at bench (-0.405, -0.19), handle to the player's right (it used to lie where the square now is). In the real-table layout the red rubber and the blade no longer slide in on a narrow table; the table size the layout needs is unchanged (0.925 m x 0.56 m).
- `Assets/TableTennis/Editor/GlueGuideSetup.cs` (menu **MetaTT > Setup > Set Up Glue Guide**) built all of this in the scene; report in `ProjectNotes/glue-guide-setup-report.txt`. It can be run again. Scene and scripts as they were: `ProjectNotes/backup-2026-12-06-before-glue-guide/`.
- Checked: compiles; build 8 finished with 0 errors; the setup report and a read-back of the scene file show the rows, labels, square, mat and layout as intended; the real `GlueCoating` and `GlueSurface` code was run outside Unity (half a second of squeeze plus careless rolling finishes a blade face in about a second; a dab is not enough and asks for more; three seconds of squeeze does not get stuck; a roller pushed 4 cm through the surface still spreads).
- **Not checked**: anything in the headset. The Quest was not connected, so build 8 is built but not installed. Unseen: the size and look of the blob, whether the labels on the mat read well from where the player stands, the new places of the rubber and the blade on a real table, the white roller.
- Where to tune: glue per second and the roller's look at the top of `AssemblyTool.cs`; blob size and roller reach at the top of `GlueCoating.cs`; the 85 % at the top of `GlueSurface.cs`; wording and colours of the status lines at the top of `GlueStatusLabel.cs`; panel and mat measurements at the top of `GlueGuideSetup.cs`.

## Build 9 (2026-12-06): a second blade to choose from (Xiom Aigis AL)

Zack found build 8 good and sent a second video, of a Xiom Aigis AL, to add as another blade option.

- **From the video**: the head, measured in three face-on frames, follows the STIGA profile (0.4 mm apart on average, at most 1.2-1.7 mm in the two best frames, tip to 145 mm; the wooden floor and a hand hide the edge lower down). So the Aigis is built from the same head profile, and the rubbers, glue area, trim marks and head colliders are shared. Its own: the handle (104 x 28 x 23 mm, squarer section, off-white stripe / grey / purple along its length, lighter purple cut at the top), a paler, greyer veneer with stronger streaks, and grey fibre lines on the edge. No lettering, logos, badges or butt emblem. Details in `Tools/BladeModel/README.md`.
- **Tool**: `build_blade.py` now also writes `out/aigis_blade.json`, `Aigis veneer.png` and `Aigis handle.png`. The first blade's output is byte-for-byte what it was.
- **Unity**: `Assets/TableTennis/Editor/SecondBladeImporter.cs` (menu **MetaTT > Models > Import Second Blade**) saves the two meshes and four materials in `Assets/TableTennis/Models/Blade` and makes `Assembly blade - Aigis` as a copy of the first blade object with its own plate, handle and handle collider. Report in `ProjectNotes/second-blade-import-report.txt`.
- **Choosing**: both blades lie behind the jig, the first at bench (-0.405, -0.212), the Aigis at (-0.115, -0.212). `AssemblyStation.secondBlade`: whichever blade is put in the jig becomes `blade` (with its own finished faces), and the other one is switched off. The panel says "Choose a BLADE. Put it into the glowing holder."
- The blade socket's trigger box is 19 cm deep instead of 23, so a blade lying behind the jig is not pulled in.
- Checked: preview renders of the Aigis beside the video frames; the first blade's rubbers render flush on it; compiles; importer report; build 9 finished with 0 errors and was installed and started on the headset from the session. **Not checked**: anything seen in the headset, including whether both blades lie clear of the jig on a real table and whether the stripe is on the same side as on the real handle.
- Scene as it was: `ProjectNotes/backup-2026-12-06-before-second-blade/`.

## Build 10 (2026-12-06): both rackets in the play room, and a player height setting

Zack asked for two things before the AI player: use the two blades in the table room, and be able to enter his height with a small adjustment ("each person's eyes is not the same").

What PlayRoom was like before: the only racket was the old imported paddle on the practice stand 3.6 m from the stand point, with walking switched off, so it could not be reached; the welcome panel hung over the table and could not be closed.

- **Rackets**: `Assets/TableTennis/Editor/PlayRoomSetup.cs` (menu **MetaTT > Setup > Set Up Play Room**) copies both assembly blades from AssemblyRoom into PlayRoom as finished rackets (`Play racket - first blade`, `Play racket - Aigis`, under `Play rackets` in the table): both rubbers shown, `TableTennisRacket` on, `AssemblyPiece` and `WorkbenchReturn` removed. They lie on the player's end of the table, 28 cm left and right of the centre line, red face up, blade towards the net, the handle hanging over the edge towards the player. The old paddle is switched off, not deleted. Running the menu again copies the rackets afresh, so do that after changing a blade in AssemblyRoom.
- **In the hand**: each racket has a `ControllerAlignedGrip` with the glue bottle's offset and turn (handle upright in the fist, (-60, 0, 0)), grip point 2.5 cm along the handle, blade edge-on (shakehand). In the right hand the red face is on the palm's side; in the left hand it is on the back of the hand. These numbers are an estimate. Try a change on a racket in the Inspector, then put it into the constants at the top of `PlayRoomSetup.cs`: the menu copies the rackets afresh and would undo it.
- **`RacketRest`** (on `Play rackets`): a racket that is let go returns to its place when it reaches the floor, otherwise after 1.5 s; while one racket is held the other is switched off, and it is back when the hand is empty. Reason: the player cannot walk to a lost racket, and a spare on the table would be in the way of the ball.
- **Height**: `PlayerHeight` on `Room control` raises or lowers the camera rig. lift = (body height - 11.5 cm + fine-tune) - standing eye height, where the standing eye height is measured once (highest head position during 1.5 s). Before a measurement only the fine-tune applies, so the room starts at the real height. Body height 120 to 220 cm in 1 cm steps, fine-tune +-10 cm in 0.5 cm steps, lift limited to +-60 cm. Saved in PlayerPrefs (`MetaTT.PlayerHeight.*`). The 11.5 cm (top of head to eyes) is a typical adult value, not a measured one. The tracking origin is floor level (checked in the scene), which the measurement relies on. PlayRoom only: the MR room must stay on the real floor.
- **Height panel** (`Player height panel`, child of `Room control`, built by the same menu, closed at start): `PlayerHeightPanel` reads the controllers. Y opens and closes it (it appears 1 m in front of the player), right stick up/down = height, left stick up/down = fine-tune, A = measure, right stick pressed = back to the real height. Each step gives a short haptic tick. Nothing happens while the welcome panel is showing.
- **Welcome panel**: text replaced by the controls this room has now (GRIP, Y, B + X), the note about the serving machine panel hidden, button caption "PRESS  A", and `WelcomePanelClose` closes it with A (through `ServingMachine.DismissWelcome`).
- Additions that were not asked for, and why: closing the welcome panel with A and its new text (it blocked the view and named controls that no longer exist); the racket return and the hidden spare (see above); the controller grip (otherwise a racket keeps the angle it was picked up at).
- Checked: compiles against the Unity and Meta assemblies; setup report (`ProjectNotes/play-room-setup-report.txt`); the saved PlayRoom scene read back (rackets' parts and components, all references inside the scene, panel drawing order, old paddle off); AssemblyRoom unchanged (same checksum); build 10 finished with 0 errors and was installed and started on the headset from the session. **Not checked**: anything in the headset. PlayRoom has never been seen running from the session: the log only shows the first room until someone wears the headset and switches with B + X. Unseen: whether the rackets can be reached comfortably, how the racket sits in the hand, the panel's look and legibility, the feel of the stick repeat, whether the measured lift feels right.
- Still missing for actual play: the serving machine cannot be started (its panel cannot be pointed at), and a swing does not push the ball (kinematic grab).
- Where to tune: racket places and grip numbers at the top of `PlayRoomSetup.cs` (then run the menu; changes made on the rackets in the Inspector are lost at the next run); return time at the top of `RacketRest.cs`; height limits and the 11.5 cm at the top of `PlayerHeight.cs`; step sizes, stick repeat and panel distance at the top of `PlayerHeightPanel.cs`.
- Scene as it was: `ProjectNotes/backup-2026-12-06-before-play-room/`.

## Build 11 (2026-12-06): the serving machine works, and a swing drives the ball

Zack: "fix the serving machine first if possible, and also fix the interactions between the racket and the ball. Then I will test to see if the playing fits actual physics and I will ask you to adjust."

- **Serving machine from the controllers** (`ServingMachineButtons` on `Room control`): A starts and stops serving; right stick moves the landing point on the 3 x 3 grid (left/right, up = shorter, down = deeper); left stick up/down = speed in 0.1 m/s steps (6.0 to 7.2), left/right = spin in steps of 2 turns per second (right = topspin). Speed and spin are set through the panel's sliders, so the panel stays in step. The buttons do nothing while the welcome panel or the height panel is showing, and for one frame after, so the A that closes a panel does not also start the machine. The panel on the player's left now says which button does what; the welcome panel lists A and the sticks.
- **Why a swing did nothing before**: the Interaction SDK makes a held body kinematic and the grip set its transform each frame. To PhysX that is a body that jumps from place to place without a velocity, so the ball bounced as if off a still wall.
- **`PhysicalHold`** (on both play rackets; `ControllerAlignedGrip.physicalHold` points at it): the grip no longer sets the transform but hands over the wanted pose once a frame; every physics step (180 Hz) the racket is moved with `MovePosition` / `MoveRotation` to where the hand is expected at that step's time. Between frames the pose is carried on with the hand's speed and change of speed, both measured from the last three poses. PhysX gives a kinematic body moved this way the velocity of the move, and the ball is struck with it. A move of more than 0.3 m in one step is treated as a tracking jump: the racket is placed there without a velocity.
- **Contact model**: `TableTennisRacket` (restitution by impact speed, recorded slip) and `ContinuousContactFriction` (rubber's tangential recoil) take the racket's surface velocity from `PhysicalHold` while it is held, because a kinematic body's own reported velocity cannot be relied on. The model itself and its numbers are the midterm's, unchanged.
- **What is different from the midterm**: there the held racket was a dynamic body driven by XR Interaction Toolkit's velocity tracking; here it is kinematic. So a held racket passes through the table and the net, the ball does not push the racket back (2.7 g against a hand-held racket: a few percent), and the racket uses speculative continuous collision detection (the only continuous mode a kinematic body supports) instead of sweeps. The ball still uses Continuous Dynamic.
- Tools in the assembly room are unaffected (`physicalHold` empty: the grip sets the transform as before).
- Checked: compiles; the real `PhysicalHold` code run outside Unity (`/home/claude/holdtest` in the session: stand-in UnityEngine types, frames at 72 Hz with uneven timing, physics at 180 Hz, a swing with the blade moving at 5 m/s on average and 7 m/s at most): the blade is on average 0.7 mm from where the hand has it (worst 2.6 mm) and its speed is off by 0.16 m/s on average (worst 0.38); with tracking noise of +-0.3 mm and +-0.05 degrees: 1.0 mm (worst 4.1) and 0.21 m/s (worst 0.77). The published velocity equals the velocity the body really moved with. A straight-line carry-on (two poses) was tried first: 4.8 mm and 0.99 m/s on average, about six times worse. Setup report and the saved scene read back; build 11 finished with 0 errors and was installed and started on the headset from the session. **Not checked**: anything in the headset, and nothing that involves PhysX itself: that the ball takes the kinematic racket's velocity as expected, how speculative contacts feel at high speed (a bounce slightly before the surfaces touch, or a missed fast ball, are the things to look for), spin from brushing, and whether the machine's buttons feel right.
- Where to tune: the carry-on limit and the jump distance at the top of `PhysicalHold.cs`; restitution and friction at the top of `TableTennisRacket.cs` and in the `Physics` materials; step sizes at the top of `ServingMachineButtons.cs`; stick repeat times in `StickRepeat.cs`.
- Scene as it was: `ProjectNotes/backup-2026-12-06-before-swing-and-machine/`.

## Build 12 (2026-12-06): the B lock, and a match against an opponent

Zack: "make sure the lock key that I had for midterm tt project is still implemented here. And we can start working on the AI guide ... Find a solution that you think is most valid and implement it. Remember, I will be able to actually play with the ai opponent, and there is the different between spins and serves."

### B lock (`RacketLock` on both play rackets)
- Tap **B** (right controller) while holding a racket with a controller: it stays in that hand without the grip button, with a short buzz. Tap B again: it is let go (it drops and `RacketRest` returns it). Holding B with X still switches rooms; `ButtonTap` only counts a press shorter than 0.5 s during which X was never down.
- How: a `Grabbable` is held as long as some pointer has it selected. Locking sends Hover and Select for a pointer of its own to the racket's `Grabbable`, then switches the racket's `GrabInteractable` / `HandGrabInteractable` off, which ends the hand's own grab and keeps any hand from taking the racket. `HeldState`, `RacketRest`, `PhysicalHold` and the hidden controller model see a racket that is still held by the same hand. While locked, the lock sends Move for its pointer every frame and passes the seated pose (`ControllerAlignedGrip.TryGetSeatedPose`, new) to `PhysicalHold` itself, because `Grabbable` drops its transformer when another pointer is cancelled.
- Dropped on app pause and on loss of focus, as in the midterm.

### Match against the opponent
- **Controls**: A starts or stops a match. X (tap) switches between the opponent and the serving machine; the room starts with the opponent, and the machine, its table and its panel are hidden meanwhile. Left stick up/down: level (EASY / MEDIUM / HARD), not during a rally. On your serve: hold the trigger of the hand without the racket, a ball rides 9 cm above that hand; let go to toss it (it gets at least 1.5 m/s upwards), then strike it.
- **Rules** (`RallyReferee`, plain class): a serve must bounce on the server's half and then on the receiver's; a net serve that is otherwise good is a let; other strokes go straight over; one bounce, then it must be struck; striking before the bounce, a double hit (two touches more than 0.2 s apart) and a second bounce lose the point; nothing counts before the server strikes the ball. Game to 11, two clear, serve changes every 2 points and every point from 10 all; the opponent serves first.
- **`MatchBall`** (on `Match ball`, a copy of a serving-machine ball under the table object): reports each new contact as player's half / opponent's half / net / player's racket (only a held one) / other. A contact on the side of the table top counts as other.
- **The opponent does not swing a physical racket.** When it strikes, the ball is given the velocity and spin of the stroke it chose: `BallFlight.TryAim` finds, with the ball's own flight model (the formulas of `ServingMachine.Predict`: gravity, drag, spin lift, angular damping, 180 steps a second), the launch that lands on the target and clears the net by 4.5 cm; the stroke's speed is raised or lowered until that works. Then `OpponentStrokes.WithMistakes` turns the launch by a random error and by an error in proportion to the incoming spin it "misread" (topspin makes its return go long, backspin low). The player's side is ordinary physics (build 11).
- **Strokes**: drive, loop, chop, push, flick, sidespin left and right; chosen by where it meets the ball and the incoming spin (heavy backspin: push or loop). **Serves**: long topspin, short backspin, sidespin either way, long no-spin. Its serve really bounces on its own half first: the first leg goes from the racket to its half; at that bounce (in the next frame, not inside the collision message, because the ball's friction script answers the same collision) it is sent on to its target with the serve's speed and spin, since PhysX's bounce cannot be aimed through.
- **When it strikes**: a ball that has bounced on its half is struck at the top of the bounce or 0.3 m behind the end line, whichever comes first. Its racket moves towards the expected meeting point at the level's top speed; if the racket is more than 0.3 m from the ball at that moment, it misses.
- **Levels** (`OpponentLevel`): racket speed 2.2 / 3.5 / 6 m/s, aim noise 11 / 3 / 1.2 degrees, spin misread 0.6 / 0.35 / 0.15, pace 0.8 / 1 / 1.2, placement width 0.45 / 0.75 / 1.
- **Scene** (`MatchSetup`, menu **MetaTT > Setup > Set Up Match**, run after Set Up Play Room): `Match ball`, `AI opponent` (a torso and a head from primitives without colliders, and a racket made of the Aigis play racket's meshes), `Match scoreboard` (1.0 x 0.44 m, beside the net on the player's right, facing the stand point; shows level, score, what happened and the opponent's last stroke by name), and `TableTennisMatch` on `Room control`. Table measurements are read from the scene (2.74 x 1.525 m, top 0.76, net 152.5 mm).
- The welcome panel lists B, A, X, Y, B + X and the serve; its text is 27 pt to fit eight lines.

### Checked, outside Unity (the real scripts with stand-in engine types)
- `RallyReferee`: 23 rallies written out touch by touch (aces, lets, net balls, double bounces, wrong-half serves, volleys, backspin coming back over the net).
- `BallFlight` / `OpponentStrokes`: 450 random returns and 300 serves from random places, all planned, none impossible, every one landing on its target (worst 9.8 mm) and clearing the net; 0.46 ms per plan on the session's machine. With mistakes, returns of a plain ball land on the table 57 % (easy), 83 % (medium), 92 % (hard) of the time; against 150 rad/s topspin 49 / 64 / 83 %. Against backspin the share that lands does not drop (the opponent answers backspin with pushes, which have room over the net); only its net errors rise.
- `TableTennisMatch` + `AiOpponent`: 18 whole games (6 per level) played against a simple player that returns 85 % of the balls exactly, with a stand-in ball (the real flight, a plain bounce, a net, a floor). Every game ended properly (11 with two clear, including 12:10 and 13:11), serves changed correctly, both sides' serves worked. The simple player won about half the games on easy, fewer on medium, none on hard. This run found two real mistakes that were fixed: strokes too slow to cross the table against air drag (every plan failed), and the serve being re-aimed inside the collision message.
- Build 12: compiled, both setup reports, the saved scene read back (references, no dangling ones, racket orientation, scoreboard angle).

### Not checked
- Anything in the headset, and anything that is PhysX: how the real table bounce differs from the plain one used above (the opponent's sense of where to go uses a guessed bounce; after the real bounce it uses the real ball), how the opponent's balls feel to return, whether the lock's pointer is accepted by the Interaction SDK as described (read from its source, not run), the toss, the scoreboard's legibility, the figure's look.
- The numbers for levels are from simulation against a perfect-placement player, not from a person.

### Where to tune
- Levels: the three lines at the top of `OpponentStrokes.cs`. Stroke speeds and spins: `ChooseServe` and `ChooseReturn` there. How spin makes it miss: `DegreesPerSpin`.
- When and where it strikes, reach, serve position: the constants at the top of `AiOpponent.cs`.
- Match length, pauses, toss: the constants at the top of `TableTennisMatch.cs`.
- Scoreboard place and size, figure: the constants at the top of `MatchSetup.cs` (then run the menu).
- Scene as it was: `ProjectNotes/backup-2026-12-06-before-match/`.

## Build 13 (2026-12-07): no trembling racket, the midterm's hold, a simpler height panel

Zack tested build 12 (log kept: `ProjectNotes/logs/build12-zack-test-2026-12-07.txt`; no errors in it; he pressed A on the height panel three times with the default 170 cm and no fine-tune: standing eyes 1.609, 1.593, 1.623 m). His words: "the racket is weird vibrating in my hands and on the table"; "I want the holding of the racket to be identical with the midterm project. Now the racket is in a weird position in hand"; "for the eye height section, just keep the adjustment through looking function, that seems good"; then the physics of the ball. Asked which parts of the height panel to keep, he chose "look ahead + A, and the fine-tune".

### Trembling
- **In the hand.** Cause found by running `PhysicalHold` outside Unity with a still hand and tracking noise of +-0.3 mm / +-0.05 degrees: carrying the pose on between frames multiplied the noise, the blade strayed 0.68 mm on average and 2.4 mm at worst, 72 times a second. Two changes: (1) the carrying-on fades out below 0.6 m/s and 4 rad/s and is off below 0.15 m/s and 1 rad/s (still hand now: 0.29 mm on average, 0.54 at worst, which is the noise itself; a fast swing is unchanged: 1.0 mm, 0.21 m/s); (2) what is seen is separated from the physics body: the racket's renderers sit under a child `Racket look`, which `PhysicalHold.LateUpdate` puts exactly at the hand's pose every frame while held, as a held tool is; the colliders stay on the body that is moved through physics.
- **On the table.** The cause was not established (resting dynamic body with eight box colliders, speculative collision detection, handle over the table edge). Removed instead of diagnosed: a racket in its place is now kinematic (`RacketRest` sets it at start and whenever it puts a racket back), so it cannot settle, rock or be knocked off. `Grabbable._forceKinematicDisabled` is on for the play rackets, so a racket taken from its place still falls when let go (without it the SDK restores "kinematic" and the racket would hang in the air). It lies 0.5 mm above the table.

### The midterm's hold
- Read from the midterm scene (`TableTennisRoom.unity`) and its `RacketControllerGrip`: each controller object had a child `Racket visible-handle anchor` at (0, -0.041, -0.1), turned -35 degrees about x; the racket's `Handle grip` (middle of the handle, rotation (0.5, 0.5, 0.5, 0.5): forward along the handle towards the blade, up across the blade) was put on it, moved 2 cm forward along it (`positionTrim`) and, for the practice racket, rolled -10 degrees about it (`rotationTrim`; the assembled blade had 0). Both hands used the same numbers. The controller objects followed the XRI rig's "Position"/"Rotation" actions, whose first binding is `<XRController>/pointerPosition|pointerRotation`: the OpenXR aim pose.
- Here: `ControllerAlignedGrip` has two new settings, `seatFromAimPose` and `mirrorForLeftHand`. The play rackets use the aim pose, no mirroring, offset (0, -0.02953, -0.08362) and turn (-35, 0, -10): the anchor and the practice racket's trims combined (checked numerically against the midterm's formula: 0.02 degrees, 0.003 mm apart). Grip point: the middle of the handle, (0.02, 0, 0).
- Compared with builds 10 to 12 (my estimate): the blade is 35 degrees above the pointing direction instead of 60, the hand is about 7 cm further back and 2 cm lower on the controller, and the blade is rolled 10 degrees.
- `ControllerAim` (new) supplies the aim pose: from the Input System's XR controller (`pointerPosition`, `pointerRotation`, the midterm's own source; MetaTT uses the same OpenXR loader with the Oculus Touch profile and the Input System as its input handler) when that pose lies within 15 cm of OVRInput's controller pose; otherwise from OVRInput's pose with the pointer offset Meta's Interaction SDK uses for Touch Plus (3 cm forward, 8 mm inward, 5 degrees inward). The log says once per hand which is used: look for "Aim pose of the".
- Not the same as the midterm: the controller model is hidden while a racket is held (the midterm rig showed it); the racket is kinematic while held (midterm: dynamic with velocity tracking), see build 11.

### Height panel
- The body-height number is gone. `PlayerHeight`: lift = `StandardEyes` (1.585 m, the eye height the old default of 170 cm gave) + fine-tune - standing eye height measured with A. Fine-tune now +-25 cm in 0.5 cm steps (left stick). Right stick pressed: back to the real height. A body height saved by an earlier build is turned into fine-tune once, so the view stays where it was.

### Checked / not checked
- Checked: compiles; `PhysicalHold` run outside Unity (numbers above); the seating numbers against the midterm's formula; setup reports; the saved scene read back (racket parts under `Racket look`, colliders on the body, grip settings, kinematic at start, `_forceKinematicDisabled` on, the opponent's racket still complete, panel without the height row, no dangling references); build 13 finished with 0 errors and was installed.
- **Not checked**: anything in the headset. Which aim-pose source is used on the device (the log will say). Whether the Input System's XR controller exists beside OVRInput in this project at run time (if not, the fallback is used; it follows Meta's own definition of the pointer pose but was not compared with the OpenXR aim pose).
- Scene as it was: `ProjectNotes/backup-2026-12-07-before-midterm-grip/`.

## Build 14 (2026-12-07): the racket's rubber follows a measured model, the table has measured friction

Zack, after testing build 13: "look on line for materials, I wonder if it is possible that we enhance the physical engine or model, because right now the blade and ball is not showing that strong of interaction of spin, I think that is an important part of the actual project." He gave no detail on which strokes; the headset log of that 1 am test was gone by the time it was pulled (the headset keeps a limited log). A later session of his (07:05 to 07:12, build 13) is kept as `ProjectNotes/logs/build13-zack-test-2026-12-07-0705.txt`: no errors; "Aim pose of the Right controller comes from the Input System's pointer pose (as in the midterm)", so the midterm's own pose source is what runs; ten seconds before the app stopped it changed once to the fallback, while the B lock was holding the racket (most likely the headset coming off).

### What the published work says
- **Racket rubber** ("Physics Models for Sim-to-Real Transfer in Professional-Level Robot Table Tennis", arXiv 2606.28805, section III-D, table IV; fitted to a robot's inverted rubber): bounce along the normal $e_n = 0.878 - 0.020\,a$ ($a$ = approach speed in m/s); the rubber springs back sideways, $e_t = 0.819 - 0.010\,|\mathbf{s}|$ ($\mathbf{s}$ = velocity of the ball's touching point across the rubber, spin included); spin about the normal keeps 0.805. No friction limit in their racket model.
- **Same idea, earlier** (Nakashima, Ogawa, Kobayashi, Hayakawa 2010, "Modeling of Rebound Phenomenon of a Rigid Ball with Friction and Elastic Effects"): on the table friction decides between sliding and rolling; on rubber the sideways motion is stored elastically and given back.
- **Rubbers differ and are not constants** (Gossard et al., arXiv 2604.11349, 8,194 bounces on 10 rackets): normal restitution falls by about 0.02 per m/s; the sideways impulse per unit of slip falls as the slip speed rises; anti-spin rubber behaves like plain friction of about 0.2.
- **Table**: friction 0.25 in arXiv 2606.28805 (fitted to bounces), with $\alpha = \min\!\left(\tfrac{2}{5},\ \mu(1+e)\,|v_y|/|\mathbf{s}|\right)$ as the share of the slip that is removed. The 2010 paper's PDF could not be opened this session, so its own value is not confirmed here. A tilt test in arXiv 2109.03100 gave 0.05 for the table (a slow slide under the ball's own weight, not a bounce); the value fitted to bounces was used.
- **Air** (arXiv 2606.28805, tables I-III; Miyazaki et al. 2017, "Lift crisis of a spinning table tennis ball"): drag coefficient about 0.47 to 0.55 at low spin; lift is not proportional to spin and flattens at high spin.
- **How much spin is real**: skilled players' forehand topspin averaged 117 +- 29 turns per second (Kidokoro et al. 2022).

### What the game did, against that
- **Racket**: the sideways spring was already there with the same $e_t$ (ported from the midterm), but capped by a friction limit of 0.8 (the `Paddle rubber` material) and applied as a correction after PhysX's own friction, out of whatever friction budget PhysX reported as left. The normal bounce was livelier than measured (0.94 falling to 0.84 at 6 m/s; measured 0.86 falling to 0.76).
- **Table**: friction 0.15 (materials `Table rebound` and `Ball contact`, combined by minimum). Measured 0.25.
- **Air**: lift coefficient $C_L = \min(0.35,\ 0.6\,S)$ with $S = r\omega/v$. The measured tables give $C_L = \tfrac{8}{3} C_M S$: 0.21 against the game's 0.16 at 7.5 m/s and 16 turns/s, 0.25 against 0.23 at 10.5 m/s and 32 turns/s, 0.28 against 0.35 at 7.5 m/s and 48 turns/s. Within about 30 % either way, so **left unchanged**.

### What changed
- **`RubberImpact.cs` (new, plain arithmetic, no engine objects).** `TryRebound(velocity, spin, surfaceVelocity, normal, out after)`:
  $\mathbf{v}_{rel} = \mathbf{v} - \mathbf{u}$, $a = -\mathbf{v}_{rel}\cdot\mathbf{n}$, $\mathbf{v}_t = \mathbf{v}_{rel} + a\,\mathbf{n}$, $\mathbf{s} = \mathbf{v}_t + \boldsymbol{\omega}\times(-r\,\mathbf{n})$;
  sideways push $\mathbf{j} = -\min\!\left(\dfrac{1+e_t}{1+\kappa}\,|\mathbf{s}|,\ \mu_g\,(1+e_n)\,a\right)\hat{\mathbf{s}}$ with $\kappa = m r^2 / I = \tfrac{3}{2}$ (thin shell);
  $\mathbf{v}' = \mathbf{u} + \mathbf{v}_t + \mathbf{j} + e_n\,a\,\mathbf{n}$, $\boldsymbol{\omega}' = \boldsymbol{\omega} + \dfrac{\kappa}{r}\,\mathbf{j}\times\mathbf{n}$, then the part of $\boldsymbol{\omega}'$ about $\mathbf{n}$ times 0.805.
  While the rubber grips, the touching point's slip is reversed: $\mathbf{s}' = -e_t\,\mathbf{s}$.
- **Grip limit $\mu_g = 1.5$ (`GripLimit`) is my choice, not a measurement.** The paper's model has none; without one a ball that barely grazes the rubber would take the full spin. A heavy serve needs about 1.35 or more (its sideways push is that multiple of its push into the rubber); a robot paper that measured racket friction by tilting found 1.0 (arXiv 2109.03100). The old value was 0.8. `LowestNormalRestitution` 0.5 (keeps the straight-line fit from running on past its data) and `GentlestHit` 0.15 m/s (slower is a ball resting or rolling) are mine too.
- **`ContinuousContactFriction`**: a hit on a rubber face now gets `RubberImpact`'s result **set** on the ball (velocity and spin), worked out from the ball as it was before the hit, in place of the correction-after-PhysX. PhysX still finds the contact and keeps the ball out of the racket. Setting, not adding, gives the same ball however PhysX resolved the contact and when two of the seven boxes of one rubber report the same hit. A contact PhysX only foresees (speculative, the ball arrives a step later) is recognised by the ball not having turned back yet and is left for the next step. For 0.03 s after a rubber hit, ordinary sliding friction against that racket is skipped. Other contacts (table, floor, net, racket edge and handle, a ball resting on the rubber) are as before.
- **`TableTennisRacket`**: hands the ball its velocity and spin before the hit, the rubber's surface velocity and the rubber sheet's own normal (not the contact normal, which tilts at a seam between two collider boxes). Bounciness for PhysX from `RubberImpact.NormalRestitution`.
- **Table**: `Table rebound` and `Ball contact` materials, friction 0.15 -> 0.25 (the ball on the floor and net also gets 0.25 through the minimum rule). Old files in `ProjectNotes/backup-2026-12-07-before-rubber-model/` with both scripts.
- **Headset log**, one line per hit: `[MetaTT] Hit: racket 6.3 m/s, into rubber 2.1 m/s, across 7.8 m/s, gripped. Ball 3.0 m/s 4 rps -> 7.2 m/s 52 rps.` And when a first touch on a racket was not treated as a rubber hit: `[MetaTT] Racket touch without the rubber model: NoRubberContact | TooGentle | NotBouncedYet`. These are there to compare the model with real play.

### What it does to strokes (the real `RubberImpact` run outside Unity, old model beside it)
| Stroke | Before | Now |
|---|---|---|
| Flat drive (racket 6 m/s, ball 4 m/s) | 14.4 m/s, 4 rps | 12.8 m/s, 4 rps |
| Loop, face closed 30 degrees, racket 7.8 m/s | 6.8 m/s, 80 rps | 6.7 m/s, 83 rps |
| Thin loop, face closed 50 degrees, racket 10 m/s | 2.5 m/s, 38 rps | 3.9 m/s, 69 rps |
| Backspin serve, thin brush at 8 m/s | 3.6 m/s, 37 rps | 5.8 m/s, 66 rps |
| Side-spin serve, brush at 6.7 m/s | 5.9 m/s, 53 rps | 5.8 m/s, 53 rps |
| Block of a 24 rps topspin ball | rises 17 degrees | rises 20 degrees |
| Block of a 64 rps topspin ball | rises 35 degrees | rises 40 degrees |

"Before" is the old model **as designed** (same spring, grip 0.8, old bounce). On a solid hit it already gave nearly the same spin; the gain is in thin, brushing contacts (about 1.8 times) and hard flat hits come off about a tenth slower (measured bounce). Whether the old model ran on the headset as designed was never measured, so the size of the change in play is not known.
Table (ball arriving at 7 m/s forward, 3 m/s down): backspin 40 rps leaves at 5.6 m/s instead of 6.2; no spin 5.6 instead of 6.2; topspin 80 rps 8.2 instead of 7.9.

### Checked / not checked
- Checked outside Unity: `RubberImpact` equals the paper's matrix form on 2,000 random hits (differences 1e-6 m/s); on 5,000 random hits in any direction with a moving racket the gripped slip is reversed exactly, the ball always leaves the rubber, and energy in the racket's frame never grows; resting and departing balls are not hits. Compiles against the Unity and Meta libraries; build 14: 0 errors, installed and started (headset not worn, so no run-time lines yet).
- **Not checked**: anything in the headset. That PhysX reports the contacts the way the code expects on the device (a hit with no `Hit:` line in the log would show it does not). Whether a real hit ever arrives first as a foreseen contact. The table friction's effect on play (calculated only). The numbers describe one robot's rubber, not the rubbers of the two blades in the game.

### Where to tune
- `RubberImpact.cs`, top: the measured fit, `GripLimit`, `GentlestHit`.
- Table friction: the two physics materials in `Assets/TableTennis/Physics`.
- Flight: `DefaultSpinLift` and `MaximumLiftCoefficient` in `TableTennisBall.cs` (the opponent's aiming and the serving machine use the same function, so they follow).
- The opponent's spins are light by real standards (at most 120 rad/s, 19 turns/s; `OpponentStrokes.cs`).

## Build 15 (2026-12-07): one stroke is one contact, a brushed ball is felt and heard, the opponent swings

Zack after build 14: "its better now, kind of feeling like playing with real machine, but ... I am still not feeling like I am actually playing in real life. For instance, when I am playing with my forehand, relative angles will bring me similar effect in spin. I felt like that the current hitting feeling is really good, but I don't feel like I can produce a lot of spin with my moves, kind of feel like the ball is not staying on top of the racket for enough time. After this I want to also fix the AI player robot, because the robot now is not showing a change in moving the racket, it makes judging how the ball flies and how much spin or what spin is coming very confusing. I want you to kind of look on line to see if you can find materials to make it better."

### What the hit log of his test showed (`ProjectNotes/logs/build14-zack-test-2026-12-07-0730.txt`, 07:34 to 07:37, 46 hits)
- **The spin is there.** Brushed forehands left the racket at mostly 40 to 95 turns/s, the best one in the session at 105; racket speeds up to 13.8 m/s; the rubber gripped on all 46. Skilled players average about 117 turns/s (Kidokoro et al. 2022). So what he misses is not the amount.
- **"Similar effect" has a cause in the flight model**: the lift coefficient is capped at 0.35, reached at a spin ratio $S = r\omega/v$ of 0.58, which is about 46 turns/s at 10 m/s. Every loop above that curves the same for its speed. The measured tables (arXiv 2606.28805) are nearly as flat there (0.24 to 0.31 between 30 and 95 turns/s at 10.5 m/s), so this is the real "lift crisis", not an error. Left unchanged.
- **Defect: tracking jump.** At 07:35:58 the racket was moved at 46.3 m/s for a moment and sent a ball off at 34 m/s with 282 turns/s. The aim-pose source changed for one frame right after (and twice more in the session).
- **Defect: double hits.** On two slow serves the ball was struck twice within 15 ms (the racket, still speeding up, caught the ball it had just struck); the second touch halved the spin once.
- **Defect: ball slowed before the hit.** In about one hit in six PhysX had foreseen the contact a step early and already slowed the ball by 1 to 1.5 m/s before the rubber model saw it, so the model worked from a slower ball.
- 82 "touch without the rubber model" lines: most are the step before a hit (`NotBouncedYet`) or the handle or edge touched in the same step; some stand alone (edge hits, near misses).

### What was looked up
- **Contact time.** About a thousandth of a second, whatever the stroke (table tennis forum summaries of high-speed video and of a measurement of 1.4 to 1.6 ms). A hand cannot feel that length; what players call dwell is felt afterwards.
- **Sound carries spin.** Gossard et al., "Sound-Based Spin Estimation in Table Tennis" (arXiv 2409.11760): the short sound of the hit tells whether spin was applied.
- **Reading an opponent.** In racket sports the information is taken from the arm and racket in the moments just before the contact (Jalali et al. 2019, tennis ground strokes; earlier work with stick figures cited there). In a study with computer-animated tennis serves ("Quantitative Relation between Server Motion and Receiver Anticipation in Tennis", Perception), experienced players' judgements of speed, direction and spin followed the racket's motion just before impact.
- **How a topspin forehand moves** (MDPI Appl. Sci. 13(14):8119, eight national-level players): racket at the ball 13.7 m/s against topspin (10.4 forward, 7.6 up), 14.8 m/s against backspin (8.3 forward, 11.7 up); top racket speed at the contact; forward swing 1.4 to 1.5 m long. Lanzoni et al. 2021: lowest racket point in the backswing, highest at the end of the forward swing. Forehand loop phases about 0.4 s back and 0.5 s forward (PMC7429436, body phases).

### Racket and ball
- **One stroke, one contact (`ContinuousContactFriction`).** From the first step in which a rubber acts on the ball (also a step PhysX only foresaw), every touch of that rubber within 0.03 s (`OneStrokeSeconds`) is the same stroke: the ball is treated as still on the rubber, and the answer is worked out again from the ball **as the stroke found it** and the rubber as it moves **now**. This removes the slowed-ball error and turns a double hit into one contact that ends with the racket's later, faster motion. It is the nearest thing to the ball "staying on the racket" that a contact of one physics step allows. My choice of rule and of the 0.03 s. The log line now shows the ball before the stroke and adds "Same stroke, touch 2" for a repeat.
- **Feel (`TableTennisRacket.NotifyBrush`).** After the click of a hit, a buzz that lasts 0.05 to 0.16 s and starts at strength 0.1 to 0.4, by how fast the rubber slid across the ball (from 2 m/s, full at 10 m/s). None on a flat hit; the click itself is unchanged. **Sound (`TableTennisBall.PlayBrush`)**: a 0.14 s hiss with the same scaling. Both are my reading of "not staying on the racket for enough time"; not checked in the headset.
- **Tracking jump (`PhysicalHold`).** A step faster than 25 m/s at the centre of mass or 90 rad/s puts the racket in place without a velocity, forgets the measured motion and writes `[MetaTT] Tracking moved the held racket at .. m/s`. (0.3 m in one step was the only limit before: 54 m/s.)
- **Aim pose (`ControllerAim`).** While the Input System's pointer pose is in use and the controller moves slower than 0.5 m/s, its place inside OVRInput's controller pose is learnt (40 calm frames; the log then gives it in mm and degrees). When the Input System's pose drops out, that learnt place is used in place of Meta's pointer offset, so the racket does not shift in the hand.

### The opponent's racket
- **`RubberImpact.TryFindRacket`** (new): the rubber model backwards. From the ball before and after a stroke it finds the face's normal and the racket's velocity at the contact. With $\Delta\mathbf{v}$ the change of the ball's velocity and $\Delta\boldsymbol{\omega}$ the change of its spin: the sideways part of the racket's push satisfies $\mathbf{n}\times\Delta\mathbf{v} = -\tfrac{r}{\kappa}\,\Delta\boldsymbol{\omega}$, which gives $\mathbf{n}$; the approach speed follows from $\Delta\mathbf{v}\cdot\mathbf{n} = (1+e_n)\,a$ and the slip from $|\mathbf{j}| = \tfrac{1+e_t}{1+\kappa}|\mathbf{s}|$; the racket's velocity is what is left when the ball's own motion and spin are taken out of the slip. Exact when one touch can make the change; otherwise it gives the asked velocity and as much of the spin as one touch can (contacts no thinner than 0.8 of the push).
- **`OpponentSwing`** (new, plain arithmetic): backswing 0.30 s, forward swing 0.16 s speeding up steadily to the contact speed, follow-through 0.22 s, return 0.30 s; lengths = speed x time / 2, between 0.10 m and 0.60 m (back) or 0.50 m (follow).
- **`AiOpponent`**: the stroke is now chosen when the ball is seen to be coming to its half (it was chosen at the strike), a first plan gives the swing, and the time of the contact is corrected every frame from the same look-ahead that moves the racket. At the strike the swing is worked out again from the ball as really played, mistakes included. The racket's face is turned to the found normal (blade up and a little outwards). **Serve**: `PrepareServe(seconds)` (called by `TableTennisMatch.BeginPoint`): the ball lies on the palm, is tossed 22 cm, and is struck on the way down as the swing arrives; `Serve()` then launches as before. **Figure**: an arm (two stretched copies of the torso shape, made at run time, shoulder to racket handle with an elbow), the figure steps in behind the racket and leans up to 40 degrees over the table for short balls. No scene change.
- What the swings look like with the opponent's present strokes (run outside Unity): drive against no spin: face 1 degree closed, 3.2 m/s forward and up; drive against 300 rad/s topspin: 18 degrees closed, 2.0 m/s (a block); loop against 200 rad/s backspin: 10 degrees open, 5.3 m/s of which 4.9 upward; chop: racket moving down; push: 30 degrees open; backspin serve: 41 degrees open, down and forward; sidespin serve: 1 m/s sideways. The swings are small because the opponent's balls are slow and lightly spun (at most 19 turns/s); they are true to those balls.

### Checked / not checked
- Outside Unity: the backwards solver against the forward model on 1,669 random strokes (normal within 0.004, racket velocity within 0.03 m/s, spin again within 2 rad/s, ball velocity again exact in all 1,779); 18 whole games with the real `TableTennisMatch`, `AiOpponent`, `OpponentSwing` and `RubberImpact` all end properly, levels in order; over about 850 strokes and 160 serves the stroke was chosen 0.66 s before the contact on average (19 times less than the 0.46 s a whole swing takes), the contact came within 5 ms of when it was expected (worst 8 ms; the test's ball bounces the way the look-ahead assumes, the real one will be less exact), the racket was drawn 0.4 cm from the ball at the contact (worst 8 cm), its face exactly the found one, and the shown swing would make the ball's spin within 10 rad/s on average. `PhysicalHold`: unchanged numbers for a normal swing; a 20 cm tracking jump gives no speed; a 15 m/s swing is not taken for a jump. Compiles against the Unity and Meta libraries.
- **Not checked**: anything in the headset: how the swing, arm and lean look from the player's end; whether the buzz and the hiss read as intended or disturb the hit he likes; the one-stroke rule on the device; the serve toss timing against the real match loop; the aim-pose learning.
- Scripts as they were: `ProjectNotes/backup-2026-12-07-before-swing-and-feel/`.

## Build 16 (2026-12-09): the ball meets one flat racket face, thin brushes grip more

### What he reported (Dec 9, 02:04, after playing build 15)
- The hitting feeling against the serving machine "feels nice". Incoming topspin and backspin now act on the blade (balls go long or into the net as they should).
- **Making** topspin or backspin with his own stroke is hard: "we are not simulating actual friction".
- Playing back a short backspin ball has "weird reactions".
- He asked what method simulates the spin and whether more of the headset's computing power could give a better simulation.
- Nothing said about the buzz and hiss, the opponent's swing, the serve toss or the arm of build 15.

### No log of that test
The headset was not connected on Dec 9 (`log` and `run` both ended with "No headset is ready for adb"), and its log only reaches back a few hours. So the cause below comes from geometry worked out outside Unity and from the build 14 log, not from his build 15 session.

### What was found
The physics engine sees the racket's head as 7 boxes side by side and looks 180 times a second. It reports a contact with each box separately, a step ahead when the racket is moving fast. A ball that is going to land on the rubber is, one step earlier, often nearest to the **edge of a neighbouring box**, and the engine's contact with that edge points sideways. Build 15 left such edge contacts to the engine ("keep their ordinary material response"), so the engine pushed the ball off along the edge before the rubber model ever saw it, or the rubber model was never asked.
An imitation of the engine's box-by-box contacts (`/home/claude/headtest`, 100,000 strokes of each kind, all of them landing on the rubber; "into" and "across" are the ball's speeds against the racket in m/s):

| stroke | into | across | edge contact in the step of the hit | edge only: rubber model not asked | pushed off an edge the step before |
|---|---|---|---|---|---|
| flat hit | 8 | 2 | 36.3% | 0.0% | 0.0% |
| drive | 7 | 5 | 45.2% | 0.0% | 0.0% |
| loop | 6 | 9 | 65.7% | 0.6% | 4.5% |
| fast brush | 4 | 12 | 71.0% | 6.6% | 43.2% |
| push | 1.5 | 4 | 37.3% | 0.0% | 3.6% |
| thin serve or touch | 1.2 | 6 | 58.0% | 1.3% | 42.1% |

The more a stroke brushes, the more often the engine got in first. That fits his report (flat hits fine, spin strokes not) and the build 14 log (touches "without the rubber model" next to brushed hits, six touches never answered). The imitation is my model of how PhysX makes speculative contacts, not PhysX itself.
Separately: in the build 14 log the rubber gripped on all 46 hits, so the grip limit was not what held his spin back **in that session**; it does cut in on thinner brushes than he played then (see below).

### The push against a short backspin ball, in the rubber model itself
Found after the build was made, by running the real `RubberImpact` with both grip limits (ball just after its bounce at 2.5 m/s towards the player and rising 0.5 m/s; racket pushed forward and a quarter as fast downward; "open" = face tilted back from upright; what the ball does afterwards: forward speed, upward speed, backspin):

| ball's backspin | push | open | build 15 (grip limit 1.5) | build 16 (2.5) |
|---|---|---|---|---|
| 30 turns/s | 1.5 m/s | 50 deg | grips: 3.7 m/s, -0.1, 32 turns/s | same |
| 30 turns/s | 1.5 m/s | 60 deg | **slides: 1.6 m/s, +0.8, 11 turns/s** | grips: 3.3 m/s, -0.2, 34 turns/s |
| 30 turns/s | 1.5 m/s | 70 deg | **slides: -0.7 m/s (back at the player), +0.9, spin kept** | slides: 0.2 m/s, +0.6, no spin |
| 30 turns/s | 2.5 m/s | 60 deg | **slides: 2.6 m/s, +0.8, 20 turns/s** | grips: 4.1 m/s, -0.1, 42 turns/s |
| 50 turns/s | 1.5 m/s | 50 deg | **slides: 3.8 m/s, -0.2, 13 turns/s** | grips: 5.0 m/s, -1.2, 31 turns/s |
| 50 turns/s | 1.5 m/s | 60 deg | **slides: 1.6 m/s, +0.8, spin kept** | slides: 3.6 m/s, -0.4, 19 turns/s |

So with the old limit a push had a cliff between 50 and 60 degrees open (earlier against heavier backspin): a little more open and the ball no longer went back low with backspin but came off slow, popped up, kept its own spin, or even came back. That is a likely source of the "weird reactions", and the new limit moves the cliff out by about 10 degrees; a racket laid almost flat (70 degrees) still only grazes the ball. Against 50 turns/s a slow push that grips sends the ball downward (into the net), as heavy backspin does. Model only; not seen on the headset.

### What changed
- **`RacketHead.cs` (new, plain geometry, no engine calls).** The head as one flat face with its real outline (the 7 strips' rectangles). `Foresee(ball centre, ball velocity against the racket, seconds)` follows the ball's straight path to the plane of the face and says what it meets there: `Rubber` (inside the outline, 3 mm slack), `Rim` (within a ball's radius outside it) or `Nothing`, with the side, the gap and the closing speed. Looks ahead 1.25 physics steps.
- **`TableTennisRacket` contact callback rewritten around it** (runs for the discrete and the swept pass):
  - `Rubber`: all the engine's contacts for that box are replaced by **one** contact square to the face, at the point of the face under the ball, with the true gap to the plane; the ball's state and the rubber's velocity at that point go to the rubber model. Edge and seam normals no longer reach the ball.
  - `Rim`: the engine's contact stands (a ball that hits the rim should fly off it).
  - `Nothing`: the engine's contacts are dropped in the discrete pass (the box edge was near, the ball's path does not meet the head); never dropped in the swept pass, which stays as the safety net against tunnelling.
  - The direction of the replaced normal keeps the engine's own convention, read from which way the engine's normal leans against the face (does not depend on the engine's contact point).
- **`ContinuousContactFriction`**: a contact the racket handed over is answered by the rubber model whatever normal the engine reports (build 15 required the engine's normal within 37 degrees of the face's and skipped "mixed" manifolds).
- **`RubberImpact.GripLimit` 1.5 -> 2.5** (my choice, not a measurement). At 2 m/s into the rubber it now holds the ball until the speed across is about 6.8 times the speed into it (was 4.0). Run through the real `RubberImpact` with both limits, ball without spin, racket speeds in m/s: into 2, across 10: 66 -> 82 turns/s (slid, now grips); into 1.5, across 12: 50 -> 83 (still slides, but the rubber takes more of the ball with it); into 1, across 10: 33 -> 55 (still slides). Unchanged, since they gripped already: flat hit (8, 2) 17 turns/s, loop (6, 9) 74, fast brush (4, 12) 97, push (1.5, 4) 34.
- **`TableTennisBall.FastestPushOut` = 2 m/s** (`Rigidbody.maxDepenetrationVelocity`, project default 10). A ball caught between the held racket and the table, or overlapped by the racket, is pushed clear gently instead of shot out. This is a guess at one source of the "weird reactions" on short balls (the held racket passes through the table, so over the table a ball can be squeezed); not confirmed.
- **Log**: after each `[MetaTT] Hit:` line a `[MetaTT] Hit detail:` line with the face normal, the racket's velocity, and the ball's velocity and spin before and after as vectors (world axes), plus how many engine contacts were dropped and how many edge contacts were squared since the hit before. With these a strange stroke can be worked out again afterwards.

### Answers given to his two questions
- **Method.** Not a simulation of the rubber deforming. One rule per contact from measured rebound data (arXiv 2606.28805, table IV): with $a$ the speed into the rubber and $\mathbf{s}$ the speed of the ball's surface across it (spin included), $e_n = 0.878 - 0.020\,a$, $e_t = 0.819 - 0.010\,|\mathbf{s}|$, sideways push $\mathbf{j} = -\min\!\big(\tfrac{1+e_t}{1+\kappa}|\mathbf{s}|,\ \mu_g (1+e_n)\,a\big)\hat{\mathbf{s}}$ with $\kappa = 3/2$, and $\boldsymbol{\omega}' = \boldsymbol{\omega} + \tfrac{\kappa}{r}\,\mathbf{j}\times\mathbf{n}$. Friction is the second term of the minimum.
- **Computing power.** The rule costs a few dozen multiplications per hit; the headset is not the limit. A real contact lasts about 1 ms, a fifth of one physics step, so resolving it in time would need thousands of steps a second and a model of the sponge, with no better data behind it than the measured rebounds already used. What limited the result was (1) where and when the engine decided the ball touched (fixed in this build) and (2) the racket's velocity, which comes from 72 to 90 tracked poses a second (`PhysicalHold`); no amount of computing adds poses. Raising the physics rate from 180 to 360 Hz was considered and not done: `Foresee` already places the contact inside the step.

### Checked / not checked
- Outside Unity: `RacketHead` says rubber for 100% of the 600,000 strokes above and gives the expected answer in 12 single cases (lying on the face, rolling, pressed in, coming to the black side, too far off in time, moving away, outside the tip, beside the head, swept under); the rubber model's own checks pass with the new grip limit; 18 whole games still end properly with unchanged timing figures. Compiles against the Unity and Meta libraries; the player build finished with 0 errors.
- **Not checked**: everything in the headset. In particular how PhysX treats a contact whose normal, point and separation were replaced, and a dropped contact, for a kinematic racket with speculative contacts. If the ball ever passes through the racket or sticks to it, the callback is the first suspect; the backup below puts build 15 back.
- **Build**: `Builds/Quest/MetaTT.apk`, built Dec 9 02:21, 0 errors. **Not installed**: no headset connected.
- Scripts as they were: `ProjectNotes/backup-2026-12-09-before-head-geometry/` (4 files; `RacketHead.cs` is new and has no earlier version).

## Build 17 (2026-12-09): fast swings are no longer thrown away, the rubber lets go gradually

### What he reported (Dec 9, 03:57, after playing build 16, which he had installed himself)
- "The ball is too sticky": it reacts to the serving machine's spin but not to his movements.
- A push (搓) against backspin still goes into the net.
- A backhand loop (拉) against topspin needs as much force as against backspin or no spin, and still goes into the net.
- His forehand loops have no kick after the bounce (二跳加速).
- He asked what the cause is and whether it can be fixed in code or otherwise.

### The headset log of that test (`ProjectNotes/logs/build16-zack-test-2026-12-09-0352.txt`)
Only the last 34 s of play were still in the headset (03:52:56 to 03:53:30, then he took it off). In them:
- 8 hits answered by the rubber model, all gripped, with the racket at 0.8 to 3.0 m/s, once 6.2 m/s; "across" 0.3 to 3.3 m/s. The machine was sending topspin of 10 to 23 turns/s.
- **Three times** `Tracking moved the held racket at 36 / 33 / 34 m/s, 0 to 4 rad/s: placed without speed` (and a fourth, 16 m/s and 146 rad/s, as he took the headset off).
- **Four racket touches not answered by the rubber model** (`NoRubberContact`, closing speeds 7.3 m/s three times in one step and 5.8 m/s), all within 1.5 s of the first two of those lines. 6 engine contacts had been dropped in that interval.
- No change of the aim pose's source during play (only after the headset came off), so the build 15 worry about the two pose sources was not the cause here.
So his slow strokes were answered as designed, where the incoming spin outweighs a slow racket; his fast strokes are the ones that were lost.

### Cause 1: `PhysicalHold` (build 15's guard) threw away the fast part of a stroke
Reproduced outside Unity with the real script (`/home/claude/holdtest/Swings.cs`: loop strokes with the blade point at up to 13.6 m/s, frames at 72 Hz, physics at 180 Hz; 39 physics steps per forward swing, 5 swings; "dead" = published racket speed under half the true speed):

| disturbance | builds 15/16: dead steps, fastest published | build 17 |
|---|---|---|
| none | 0, 15.2 m/s | 0, 15.2 m/s (identical) |
| one frame of 45 ms early in the forward swing | **70 of 195**, 25.5 m/s | 0, 16.5 m/s |
| one frame of 45 ms at full speed | **36**, 26.3 m/s | 3, 18.0 m/s |
| tracked position jumps 20 cm early in the swing | **35**, 26.9 m/s | 0, 15.2 m/s |
| jumps 20 cm for 3 frames at full speed | **55**, 26.9 m/s | 0, 16.6 m/s |
| position noise of +-5 mm | 1 dead, 15 spikes | 0 dead, 6 spikes |

Three faults in the old code, found by reading and confirmed by the runs:
1. After 30 ms without a new pose `ExpectedPose` returned the last pose itself, so the body, carried on for 30 ms, **snapped back** (at 6.5 m/s that is 20 cm in one step = 36 m/s: the size of the three log lines).
2. A step faster than 25 m/s zeroed the racket's speed **and forgot the measured motion**. With nothing to carry on, the body stood still for a frame and then had to cover a whole frame in one step: 2.5 to 3.5 times the hand's speed. Above about 7 m/s that is again over 25 m/s, so the guard fired again, frame after frame, until the hand slowed down: the racket moved in jumps with no speed for the fastest part of the swing. Below 7 m/s it gave one step at up to 3.5 times the true speed.
3. A corrected tracked position (10 to 20 cm between two frames) went into the speed measurement as if the hand had moved.
What starts it on the headset (a long frame, or the controller's position being corrected after a fast swing) is not known; the new log lines say which.

### Cause 2: build 16's grip limit of 2.5 made pushes impossible to aim
With the real `RubberImpact` (ball just after its bounce at 2.5 m/s towards the player, racket 2 m/s forward and 0.5 down; what the ball does: forward speed, upward speed, backspin):

| against | racket open | build 16 (2.5, hard corner) | build 17 (1.5, gradual) |
|---|---|---|---|
| 30 turns/s backspin | 35 deg | 5.0 m/s, -0.4, 30 | 5.0 m/s, -0.3, 29 |
| | 45 deg | 4.5 m/s, **-0.1**, 34 | 4.1 m/s, **+0.3**, 28 |
| | 55 deg | 3.9 m/s, **0.0**, 37 | 2.8 m/s, **+0.7**, 20 |
| | 65 deg | 2.5 m/s, +0.2, 25 | 0.7 m/s, +1.0, 2 (too open: pops up) |
| 45 turns/s backspin | 45 deg | 5.4 m/s, **-1.0**, 34 | 4.6 m/s, -0.2, 20 |
| | 55 deg | 4.9 m/s, **-0.8**, 36 | 3.0 m/s, **+0.6**, 8 |

In build 16 the ball left flat or downward at every angle from 25 to 55 degrees: into the net, as he said. Now opening the racket lifts the ball, and heavier backspin needs a more open racket.
Loops are little changed where the contact is solid (racket closed 25 degrees, 5 m/s up and 4 forward: 69 turns/s of topspin in both builds; the ball leaves 1.3 m/s downward against 30 turns/s backspin, 1.1 upward against no spin, 3.1 upward against 30 turns/s topspin, so against topspin it must not need the same lift). A very thin fast loop (3.3 m/s into, 12.7 across) gives 86 turns/s where build 16 gave 103.

### What changed
- **`PhysicalHold`**
  - The carrying-on stops at 30 ms and the body waits there (no snap back). A late pose (up to 0.1 s, `LongestGap`) still gives the hand's average speed; only a longer gap forgets the motion.
  - A frame in which the pose moved as no hand does (over 25 m/s or 90 rad/s, or a change of speed over 450 m/s2 or 3000 rad/s2: `IsPoseCorrection`) says where the hand is but is not taken as speed; through the first such frame the speed goes on changing as it was.
  - A physics step that differs from the hand's measured motion by more than 3 m/s + 0.3 of its speed (or 12 rad/s + 0.3 of its turning) is **catching up** (`IsCatchingUp`). The published `Velocity` / `AngularVelocity`, which is what strikes the ball, is then the hand's measured motion. The body is still moved through the engine if the step is under 25 m/s, and put in place if it is faster.
  - New `BodyVelocity` / `BodyAngularVelocity`: how the body itself moves in the step. The racket's contact callback uses these to decide whether and when the ball is met, and `Velocity` for how hard it is struck.
  - Ordinary steps are untouched: the earlier general test gives the same numbers to the last digit (0.7 mm, 0.16 m/s; with noise 1.0 mm, 0.21 m/s), 0 catching-up steps.
  - Log: `[MetaTT] Racket body put in place: it was .. cm and .. degrees from the hand, .. ms after the last pose. Stroke goes on at .. m/s.` and `[MetaTT] Tracked pose corrected by .. cm and .. degrees in a frame of .. ms: not taken as speed. Hand at .. m/s.` (at most two a second). The milliseconds tell a long frame from a tracking correction.
- **`RubberImpact`**: `GripLimit` back to 1.5. New `FullGripUpTo` = 0.5 (my choice): up to half the friction limit the rubber grips fully, as measured; beyond it the sideways push rises ever more slowly to the limit, $j = j_{max}\,\big(1 - (1-f)\,e^{-(\rho - f)/(1-f)}\big)$ with $\rho = j_{grip}/j_{max}$ and $f = 0.5$, which meets the straight part with the same value and slope. `Rebound.gripKept` says how much of the full grip was given. `TryFindRacket` undoes the same curve (`FullGripFor`), so the opponent's shown swing stays exact.
- **`TableTennisRacket`**: when the swept pass finds the ball striking a face box although the head's geometry said "nothing", the contact is answered as rubber (it was left to the engine: a way for a fast hit to go unanswered). Counts rim contacts and such swept face hits for the log.
- **`ContinuousContactFriction`**: the hit line says `gripped`, `part slid, NN% of the grip` or `slid, NN% of the grip`; the unanswered-touch line now gives the racket's own speed at the touch, the collider touched, and the contact counts (dropped, squared, at the rim, found by the sweep).

### Not changed, and why
- The rubber's sideways spring (e_t about 0.75, the measured fit): a block of a 30 turns/s topspin ball with a still upright racket leaves at 38 degrees upward, of backspin at 42 degrees downward. That is a strong answer to spin; it is what the paper measured, and with the strokes counted again it may be right. If he still finds the rubber too reactive after this build, this is the number to lower next.
- The table (friction 0.25): a ball kicks when its surface speed $r\omega$ exceeds its speed along the table. His one fast answered stroke in the log was a drive with an upright face: 10.1 m/s with 19 turns/s, $r\omega$ = 2.3 m/s, so no kick is the right answer for that ball. A loop that brushes (86 to 100 turns/s at 5 m/s, $r\omega$ over 10 m/s) will kick.

### Checked / not checked
- Outside Unity: the tables above; the rubber model's checks (matrix form on 1,972 hits, slip reversal on 1,140 fully gripped hits, energy never grows, backwards solver exact on 1,779 strokes with none out of reach); 18 whole games end properly; the racket head test unchanged. Compiles against the Unity and Meta libraries.
- **Not checked**: anything in the headset. What starts the catching-up there. How PhysX treats the replaced contacts (as for build 16). Whether the remaining "stickiness" (the measured spring) matches what he knows from real rubber.
- Scripts as they were: `ProjectNotes/backup-2026-12-09-before-catch-up/` (4 files).

## Build 18 (2026-12-09): B takes a racket with empty hands, re-centring puts the player back at the table

### What he reported (Dec 9, 04:30, a few minutes into build 17)
"I can't even pick up my racket now."

### What the headset log shows (`ProjectNotes/logs/build17-zack-test-2026-12-09-0430.txt`, three runs of the app, 04:28 to 04:30)
- No error and no exception in any of the three runs.
- **No grab ever reached the racket's code**: the line `Aim pose of the Right controller comes from ...`, written the first time a racket is seated in a hand (3 to 14 s after entering PlayRoom in the Dec 7 logs), never appears. So the hand never came within the Interaction SDK's grab range; nothing of build 17 runs before that.
- **His head was low**: 1.14 m and 1.13 m on entering PlayRoom (1.59 to 1.60 m in every earlier log).
- **The height setting then lifted him**: at 04:28:40 he pressed A, the standing eye height was measured as 1.201 m (earlier: 1.58 to 1.64), lift +0.384 m. At 04:29:17, with the trim at +0.115 m, a second measurement of 1.050 m gave the largest lift there is, +0.600 m. The lift raises the whole rig, hands included, so the rackets on the table were 0.38 m and then 0.60 m lower against his real hands. Both numbers are saved (`PlayerPrefs`), so the third run started with the 0.60 m lift.
- **Five re-centrings** (Meta button) between 04:28:44 and 04:28:55. The app did not place the player again after one, so each left him wherever the headset's new origin put him.
- The room scan was missing in two of the three runs, and in the one that had it the real table's top read 0.96 m (0.71 to 0.72 m in earlier logs).
Reading (mine, not confirmed by him): with the headset on the USB cable he was sitting or crouching near the PC, took the usual height measurement in that posture, and the lift then put the rackets out of reach.
Told him at once how to recover without a new build: stand where he usually plays, open the height panel (Y), measure again standing (A), bring the trim back to 0 (left stick down), and use B+X out and in again instead of the Meta button if the place is wrong.

### What changed
- **`RacketLock`**: a tap of B with empty hands takes the free racket nearest the right controller into the right hand and locks it there (`IsTheOneToTake`, `TakeIntoHand`); the tap that lets a racket go cannot take one within 0.3 s. It is the existing lock with the controller itself standing in for the hand's interactor (found through the controller's model, `ControllerVisual.Controller`, the same object the grip already uses to hide that model). Logs `[MetaTT] <racket> taken into the Right hand with B (locked: True)`. Right hand only (B is on the right controller): a left-handed player still grabs with the grip button and can lock with B as before.
- **`RoomStartPose`** (VR room only): listens to `OVRManager.display.RecenteredPose` and places the rig again two frames later, so re-centring means "put me back at the table, facing it". Logs `[MetaTT] Headset re-centred: PlayRoom placed again. Head at ...`. The same event comes when the headset is put on, so he is also placed at the table then. `PlayerHeight` puts the lift back in its own `LateUpdate`, as it does at the room's start.
- Nothing else. The height setting itself is unchanged: for a seated player the lift is right for the eyes, and B now brings the racket.

### Checked / not checked
- Compiles against the Unity and Meta libraries. Built with 0 errors (see below). **Not run anywhere**: both changes are Interaction SDK and OVR calls that cannot be run outside Unity. In particular not checked: that the controller object taken from `ControllerVisual` is a Component that `HeldState` reads the hand from (if not, the racket is still seated and locked by `RacketLock` itself, but the controller's model stays visible and the hit haptics are missing); how often the re-centre event fires by itself during play (in the Dec 7 logs it came only when the headset was put on or when he re-centred).
- **Not installed without asking**: he may be in the headset with build 17.
- Scripts as they were: `ProjectNotes/backup-2026-12-09-before-take-with-b/` (2 files).

## Build 19 (2026-12-09): the height setting notices when the headset's floor has moved

### What he reported (Dec 9, 04:55; he had installed build 18 himself)
"I cannot grab the racket, my hand has to be higher or lower. What is this problem, it is not reasonable."

### What the headset log shows (`ProjectNotes/logs/build17-zack-test-2026-12-09-0455.txt`, one run of build 18, 04:53:34 to 04:54:47)
- **The headset's floor level jumps when he re-centres.** 04:53:46: he pressed A standing, eyes measured at 1.748 m (lift -0.138 m): right. 04:53:52: re-centre; the room was placed again with the head at 1.12 m, and at 04:53:57 a new measurement gave 1.215 m. Six seconds, same standing player, 0.53 m lower: the headset had put its floor that much higher. With the saved 1.748 m in use, the table and the rackets stood about 0.55 m too high for his hands between the re-centre and the next measurement.
- The same in the 04:28 run of build 17: head at 1.55 m in the assembly room, re-centre at 04:28:32, head at 1.14 m in PlayRoom two seconds later. **My earlier reading ("he was sitting") was wrong**; it was this.
- After every re-centre today the head reads 1.12 to 1.20 m; after a fresh start of the app 1.55 to 1.75 m, with the real table's top at 0.87 and 0.96 m (0.71 to 0.72 m on Dec 7). On Dec 7 he re-centred during play as well and the eye height stayed at 1.58 to 1.64 m. So the headset's floor reference is unstable today in a way it was not then. Why is not known from here (guess: on the USB cable he stands outside his usual play area and the headset uses a stationary boundary with a floor it estimates itself).
- He did take the racket once in this run (04:54:11, by hand: the `Aim pose ...` line), right after the second measurement had put the height right. B was not used to take it.
- Build 18's re-centre handling ran five times (`Headset re-centred: PlayRoom placed again`).
- **`PhysicalHold`'s new pose-correction line fired at the log's limit of two a second while he moved the racket**: `Tracked pose corrected by 5 to 15 cm ... in a frame of 14 ms: not taken as speed`, with the hand at 0.1 to 6.6 m/s. So on the device the pose stream has changes of speed over 450 m/s2 in ordinary fast movement (the poses are predicted ahead by the headset and leap when a movement starts). Each such frame leaves the measured speed one frame old. Whether that weakens his strokes is not known: no ball was hit in this run. Left as it is for now; to be judged from the next hit log. If it does, the next step is to take the hand's speed from the headset itself (`OVRInput.GetLocalControllerVelocity`, or poses read in `FixedUpdate`) instead of from differences of predicted poses.

### What changed
- **`PlayerHeight`**: when the room starts, and after every re-centring of the headset, it looks at the eye height by itself (0.5 s to settle, then the highest value in 1.5 s, the same rule as the A measurement). If there is no measurement yet, or the one in use is more than 10 cm (`ReferenceMovedBy`) from what it sees, it takes the new value, saves it and logs `[MetaTT] Player height: measured by itself after re-centring: standing eyes .. m (was .. m), trim .., lift ..`. A re-centre during a check starts the check over. A measurement asked for with A goes first. The trim is not touched.
  This also sets the height for another person who puts the headset on (outside testers).
- Nothing else.

### Checked / not checked
- Compiles against the Unity and Meta libraries; built with 0 errors; installed and started on the headset. With today's numbers by hand: saved 1.215 m, fresh start at 1.748 m -> taken, lift 1.585 + trim - 1.748; re-centre to 1.2 m -> taken again about 2 s after the re-centre.
- **Not run anywhere.** Not checked: what the player sees in the two seconds between a re-centre and the new height (the room jumps by the difference when it is taken); a check that starts while he is bent down or the headset is half on takes a low value (then A, standing, puts it right, as before).
- His trim is at +0.125 m from the attempts to fix the height by hand; it is his setting and is left alone. Told him.
- Scripts as they were: `ProjectNotes/backup-2026-12-09-before-height-check/`.

## Build 20 (Dec 9, 05:30): the rig's locomotor fought the height lift

**What Zack saw (build 19):** the locked racket jiggled in the hand, a racket could only be grabbed with the hand above or below it, and the height was wrong.

**Cause, read in Meta's source and checked against the headset log.** `OVRComprehensiveInteractionRig` carries a `Locomotor` prefab with `FirstPersonLocomotor`. It keeps a capsule (a child of the rig) on the ground with gravity and, at the end of every frame (`LastUpdate` -> `CatchUpPlayerToCharacter`), sets the rig root's height to the capsule's feet. `PlayerHeight.LateUpdate` sets the same root to floor + lift. Because the capsule is a child of the rig, the lift raises it too, it is then in the air and falls, a little faster every frame; each frame `PlayerHeight` puts both back and the next frame it falls further. So in `Update` (where grabs and the racket's pose are worked out) the rig is lower than in the picture that is drawn, by an amount that grows at $g\,\Delta t \approx 0.14$ m/s until one frame's fall reaches the floor, then it snaps back and starts again.

- Predicted cycle $T \approx \dfrac{L}{2\,g\,\Delta t}$ for a lift $L$ at 72 Hz: 2.06 s for $L = 0.557$ m, 2.22 s for $L = 0.600$ m.
- Seen in `logs/build19-zack-test-2026-12-09-0508.txt` (the "Tracked pose corrected by 14-19 cm and 0 degrees ... Hand at 0.1 m/s" lines): 2.01 s and 2.17 s. The "hand at 0.1 m/s" is the sinking itself.
- Not explained: the model says the snap is 28-30 cm, the log shows 14-19 cm per line.
- On Dec 7 the lift was 0 to 5 cm, so the capsule hardly left the ground and nothing showed. On Dec 9 the headset's floor level was off, the lift was 40 to 60 cm, and the fight became visible. The fight has been there since `PlayerHeight` moved the rig root.
- Wrong reading in builds 17-19 (mine): the pure-translation jumps were taken for tracking corrections of the controller.

**Changes**
- `RoomStartPose.cs`: in the VR room (`Mode.MoveRigToStandPoint`) every `FirstPersonLocomotor` is disabled when the room starts and kept disabled. Logs `[MetaTT] PlayRoom: the rig's locomotor is switched off (N found).` The mixed-reality room is untouched (no `PlayerHeight` there, so nothing to fight).
- `PlayerHeight.cs`: once per installation the saved eye trim and standing-eyes measurement are dropped (`DropNumbersSavedBeforeLiftStoodAlone`, key `MetaTT.PlayerHeight.SavedWithLiftAlone`). Zack's trim had gone 0 -> +0.175 m during Dec 9 while the height was broken; on Dec 7 it was 0. The room measures again by itself when it starts. This is Claude's own choice, not something Zack asked for.
- Nothing else changed: `PhysicalHold`, `RubberImpact`, `RacketLock` are as in build 19.

**Checked:** compiles against the real Unity/Meta libraries; cycle times above. **Not checked:** on the headset (it was not worn when build 20 was installed).

**Headset side, still open:** on Dec 9 the same standing player reads 1.72-1.75 m after an app start and 1.05-1.20 m after a re-centre (1.58-1.63 m on Dec 7), and the real table reads 0.87-0.96 m instead of 0.72 m. The headset's floor level is wrong; setting the floor again in the headset's boundary settings should cure it. The VR room corrects itself about 2 s after a re-centre.

Backup of build 19's two files: `ProjectNotes/backup-2026-12-09-before-locomotor-off/`.

## Build 21 (Dec 9, 06:11): the opponent's serves, strokes that can be read, ball sounds

Zack after build 20 ("it now feels better"): the opponent serves very short with heavy backspin; it has no human-like motion, so spin and depth cannot be read from it; there is no bounce or hit sound. Both sides play inverted rubber.

**Serves (`OpponentStrokes.ChooseServe`, `AiOpponent.ChooseServe`)**
- Before: 1 serve in 5 was "short backspin" (lands 0.41 m from the net, 87 rad/s, would land again 0.58 m from the net), and about 40% of the two sidespin serves would also have bounced twice on the table.
- Now all five come off the end of the table: long topspin, long backspin ($-50$ rad/s times the level's pace, deep), two sidespin serves (100 rad/s, half-long: 0.8 to 1.0 m from the net), long no-spin. Offline, 400 serves per level: lands 0.90 to 1.07 m from the net on average, 0 would bounce twice. Serve faults unchanged (0 at medium and hard, a few at easy, as before).
- The serve's first bounce on its own half now tells the depth: 40% of its half from the net for a short serve to 72% for a long one (was always 50%).

**Sounds (`TableTennisBall`, `MatchBall.SoundOfStroke`, `ContinuousContactFriction.GiveFeel`)**
- The bounce and hit clicks existed and were played; the scene's audio settings are fine. They were too quiet: full strength only within 0.4 m of the ears, so a bounce 1.2 m away arrived at a third of the clip, times a volume of about 0.5. Now: full strength within 1.2 m, clips scaled to a peak of 0.95, volume from 30% to 100% by how hard the contact is.
- The opponent's strokes and serves made no sound at all (its racket is only shown). They now play the rubber click (by how hard the ball was turned round) and the brush hiss (by how much its spin changed).
- A racket hit answered by the rubber model asks for its click itself as well (one click per contact stays).
- The first 8 sounds of a run are logged: `[MetaTT] Ball sound n/8: on <what>, <m/s>, volume <v>, <m> from the ears.` If he still hears nothing and these lines are there, it is the headset's volume.
- NOT heard by Claude: the sounds are generated in code and cannot be listened to from here.

**The opponent's strokes (`OpponentSwing`, `AiOpponent`)**
- Found: the swing shown since build 15 was the exact racket motion the rubber model needs (`RubberImpact.TryFindRacket`). With the opponent's spins (40 to 120 rad/s, a quarter of a strong player's) that is 1.4 to 4.4 m/s with small angles, and a push came out as a slow lift upwards. Unreadable.
- Now the shown stroke is worked out from the ball it sends (`OpponentSwing.For`): the racket travels the way the rubber must brush the ball (rear-surface velocity $-r\,\boldsymbol\omega\times\hat{\mathbf f}$), the face leans away from the brush (up to 60 degrees closed, 85 open, half of that at 60 rad/s), the brush speed is drawn 3.5 times the ball's surface speed, and the push into the ball is what turns the incoming ball round. Sizes are enlarged on purpose; the direction of the brush is the true one (offline: 1.2 degrees from the axis of the ball's real spin on average, worst 16).
- The racket head moves on an arc about the shoulder (radius 0.6 to 0.9 m) and turns with the arm; the middle of the blade, not the handle, meets the ball (the blade's place is measured from the racket model at start: log line `Opponent racket: tip ... m`).
- Forehand for balls up to x = 0.12 m on its left, backhand beyond (black rubber, arc about a point in front of the body). The figure stands beside the ball for a forehand, behind it for a backhand, turns with the swing, and has a second arm that holds and tosses the ball for a serve.
- What each stroke shows at the contact (medium level, offline):

| stroke | racket speed | path | face |
|---|---|---|---|
| serve, long topspin | 5.9 m/s | 36 deg up | 34 deg closed |
| serve, long backspin | 3.5 m/s | 40 deg down | 38 deg open |
| serve, sidespin | 7.2 m/s | 40 deg across | turned 40 deg aside |
| serve, no spin | 1.7 m/s | straight | square |
| loop | 8.5 m/s | 40 deg up | 40 deg closed |
| drive | 4.5 m/s | 41 deg up | 30 deg closed |
| chop | 7.8 m/s | 24 deg down | 55 deg open |
| push | 5.2 m/s | 24 deg down | 46 deg open |
| sidespin stroke | 6.7 m/s | 13 deg up, 35 to 58 across | 11 closed, turned 22 to 44 aside |

**Checked:** compiles against the real Unity/Meta libraries; 54 offline games (before and after: same rally lengths, same share of games won per level; "second bounce" points against the player 13 -> 1); racket's blade middle 0.3 cm from the ball at the contact, face exact; pose sheets drawn from the real code (`/home/claude/opponenttest`, pictures sent to Zack). **Not checked:** anything on the headset; how the sounds sound; how the figure looks in 3D.

**Not changed:** the opponent's spins and speeds in rallies, its mistakes, the rubber model, the player's racket.

Backup of build 20's six files: `ProjectNotes/backup-2026-12-09-before-opponent-strokes/`. Sources read for the stroke rules: Larry Hodges, "Reading Service Spin" (tabletenniscoaching.com / butterflyonline.com): the kind of spin is read from the racket's direction at the contact, the amount from racket speed minus ball speed. Videos could not be watched.

## Build 22 (Dec 9, 12:25): hits on fast swings, shakehand grip for the opponent

Zack after build 21 ("this is OK"): (1) the opponent's racket "would not be 左右摆着, because we use a shakehand bat" (asked which of three things he meant; no answer before the build, so all three were covered); (2) the hit still feels odd, the margin for error is not like the real thing, balls sometimes fly off strangely, especially when looping; no-spin and backspin balls cannot be looped up.

Log: `logs/build21-zack-test-2026-12-09-1152.txt` (11:44-11:51, 93 hits). Listed hit by hit with `/home/claude/opponenttest/hits.py`.

**What the log shows**
- Fast loops: the racket turns 30 to 57 degrees within one frame (the "put in place: 29-57 degrees from the hand" lines, once per hard stroke). At 11:48:33 a 13.8 m/s loop was answered with the body's face 46 degrees OPEN and the ball left 66 degrees up; at 11:48:26 an 11 m/s swing went through the ball (18 contacts dropped, body put in place in that step).
- 9 touches in 6 minutes came down 0.3 to 2 cm outside the blade's outline ("N at the rim"): no rubber model, the ball flies off the rim box. About one loop in ten.
- 5 hits in 93 were decided by a second touch 12 to 56 ms after the first, with the racket much faster and its face turned by then.
- Against the serving machine (2.7 m/s, 103 rad/s topspin) his loops at 4 to 11 m/s with the face 9 to 33 degrees closed come out consistently. The trouble is the hard, snappy ones.

**Reproduced outside Unity** (`/home/claude/holdtest/Snap.cs`: loop with the forearm turning the racket 57 to 80 degrees in 40 to 50 ms, 72 Hz poses, 180 Hz physics): the body's face is 5 to 11 degrees from the hand's on average and 20 to 37 at worst around the strike. No way of carrying the pose on from 72 Hz poses does much better (tried: with and without the change of turning speed, with and without carrying the turn on). Reading the hand's motion off the poses on BOTH sides of the moment: 1.3 to 2.3 degrees on average, 2.7 to 6.2 at worst; rubber velocity off by 0.3 instead of 1.4 m/s.

**Changes**
- `PhysicalHold`: keeps the last two poses; `TryMotionAt(time)` gives the hand's pose, velocity and angular velocity at a moment between them. The turn is carried on at the last frame's turning speed only (was: plus its change, which overshoots in a snap). A fast change of turning speed is no longer taken for a tracking jump. While catching up the body is turned through the engine up to 300 rad/s (was: put in place above 90, so a ball arriving in that step met a racket standing still).
- `ContinuousContactFriction`: a hit on a held racket is answered at once as before, and worked out again in the same frame's LateUpdate from `TryMotionAt` at the moment of the touch (step start + the time RacketHead foresees until the ball lands). The ball gets the difference (velocity, spin, and the position it would have reached). Logs `[MetaTT] Hit seen again with the hand's next pose, N ms after the touch: ball a -> b (flight turned X deg)`. The first answered touch of a stroke is the hit: for 0.15 s the racket's contacts with a ball it struck away (leaving at 1 m/s or more) are switched off (`WasJustStruckBy`); gentle bounces keep the old 0.03 s rule.
- `TableTennisRacket` / `RacketHead`: the contact record carries the landing point and normal in racket space and the time to the touch. A landing up to 1.2 cm outside the outline counts as on the rubber (was 0.3 cm); the rim zone is 1.2 to 2 cm.
- `AiOpponent`: shakehand grip. The blade lies across the swing and in the face's plane (`BladeFor`), so top/backspin strokes have it out to the side, level, and sidespin has it hanging (pendulum serve; slanting in a rally hook). The elbow is placed behind the handle on the blade's line; the forehand stance leaves room for forearm and blade (0.7 m beside, 0.15 m behind the ball). Ready position: blade at the net, red face to its left. Measured offline at the contact: forearm to blade 4 to 19 degrees for forehand loop, push, chop and backhand strokes; 15 to 53 for serves; 40 for the rally sidespin stroke.
- Not changed: the rubber model itself, the opponent's serves and spins, sounds.

**Checked:** compiles against the real libraries; holdtest (Test, Swings, Snap), matchtest (36 games, swing checks), rubber model checks. **Not checked:** the second look at a hit on the headset (CCF cannot be run outside Unity); look for the `Hit seen again` lines: small changes on ordinary hits, large on snappy loops.

**If it is wrong on the headset:** `ProjectNotes/backup-2026-12-09-before-hit-seen-again/` has build 21's five files.

**Idea not used:** poses at physics rate from the runtime. `OVRInput` in FixedUpdate gives render poses under OpenXR (`Step.Physics` is deprecated there), and the project runs Unity's OpenXR loader, where the SDK's own `GetLocalControllerStatesWithoutPrediction` refuses to answer. `OVRPlugin.GetNodePoseStateAtTime` exists but is untested here.

## Build 23 (Dec 9, 13:58): squeezing the grip adds spin, the opponent's return carries the player's spin

Zack after build 22 ("it's good so far"): he wants the grip button to do something: pressing the right grip while pushing (搓) or looping (拉) should add a little spin, also when contending with the opponent's spin. "A big problem now: I cannot change the spin of the return with my loop, and the looped ball is not spinny."

Log: `logs/build22-zack-test-2026-12-09-1339.txt` (12:29-13:06, 350 hits). Listed with `/tmp/hits/spin.py`.

**What the log shows**
- Build 22's second look at a hit ran on 349 of 350 hits: flight changed by 4 degrees (median), 11 (90th percentile), 47 at most. No exceptions.
- 54 loops: racket 8.8 m/s (median; 14.5 at most), 10.1 m/s across the ball, 83% gripped. Ball out at 64 turns a second (median; 89 at the 90th percentile, 114 at most): about 6.6 turns a second per m/s across, which is what inverted rubber gives for that racket speed. So the rubber model was left as it is without the squeeze.
- 53 pushes: racket 3.8 m/s, 23 turns a second (43 at most).
- Why his spin did not show: (1) the opponent's strokes had fixed spins (push -70, chop -110, drive 60, loop 120 rad/s) whatever came in; (2) the ball's lift stops growing at a spin ratio of 0.58 (44 turns a second at 9.5 m/s), so above that more spin does not bend the flight more.

**Changes**
- `RubberImpact.TryRebound(..., brushGain = 1)`: the push along the face is split into what the ball's own slide does (the same hit on a rubber not moving sideways) and what the rubber's brush adds. With a gain above 1 the brush part turns the ball that many times as much and carries it along by half of the extra (`CarriedShareOfBrushGain = .5`). With gain 1 every number is the same as before (200 000 random hits against build 22's file: largest difference 0).
- `TableTennisRacket.BrushGain`: 1, or up to `BrushWithFullSqueeze = 1.4` with the grip button of the hand the racket is LOCKED in (B) squeezed; from 15% to 85% of the button's travel. Stays 1 while the racket is held with the grip button itself (the button is down all the time there).
- `ContinuousContactFriction`: reads the gain at the hit, uses it in both rebounds and in the second look (`strokeBrush`); the brush's buzz and hiss grow with it; the `Hit:` line ends with `Grip squeezed: the brush counts 1.xx times.`
- `OpponentStrokes.ChooseReturn` -> `WithSpinOfIncoming`: a return carries a share of the spin it is played against: 0.4 where the ball goes on turning the same way (topspin chopped or pushed back, backspin looped back), 0.25 where it is turned round (topspin blocked or driven, backspin pushed); at most 220 rad/s in all. The shares are a rule of thumb, not measurements.
- Not changed: the hit without a squeeze, the flight model, the opponent's misreading of spin (`WithMistakes`), serves, sounds, the welcome panel (it does not mention the squeeze yet).

**Offline numbers**
- `/tmp/gain/Gain.cs` (gain 1 -> 1.4): loop against topspin 67 -> 90 turns a second, 8 -> 12 degrees up; loop against heavy backspin 70 -> 98, 12 -> 17 degrees up; push -48 -> -59, 16 -> 12 degrees up; passive block 29 -> 30 (unchanged, no brush).
- `/tmp/carry/Carry.cs` (300 balls per case; medium opponent): against a 48 turns-a-second loop its chop comes back with -35 turns a second (was -17), its drive +21 (was +10), its loop +31 (was +19); against 35 turns a second of backspin its loop +33 (was +19), its push -20 (was -11). It puts 37% of those 48-turn loops on the table (was 30%) and 17% of 72-turn ones (was 10%).
- matchtest: 36 games run through, swing checks as before.

**Checked:** compiles against the real libraries; the checks above. **Not checked:** anything on the headset. In the next log look for the `Grip squeezed` endings and compare the spin of squeezed and plain loops.

**Known limits**
- The ISDK grab of that hand is still live while the racket is locked: a squeeze that begins with a ball within reach of the hand itself would pick the ball up. Balls are struck 15 cm and more from the handle, so this should be rare; not seen, not tested.
- Easy returns heavy topspin more often than Medium (60% against 17% at 72 turns a second): its slow, high returns leave more room. Older than this build; not looked into.

**If it is wrong on the headset:** `ProjectNotes/backup-2026-12-09-before-brush-gain/` has build 22's four files. To switch parts off: `BrushWithFullSqueeze = 1f` in `TableTennisRacket.cs`; `KeptWhenTurningOn = 0f, KeptWhenTurnedRound = 0f` in `OpponentStrokes.cs`.

## Build 24 (Dec 9, 14:56): the opponent's backspin arrives, the squeeze is a firmer hand, shots report where they land

Zack after build 23 (14:32): "the ball's spin and power are still odd. When I want to drop a ball short (摆短) it pops up for no reason; loops do not travel (不走) and hardly reach the opponent's end line. Not the best experience."

Log: `logs/build23-zack-test-2026-12-09-1432.txt` (14:20-14:31, 201 hits: serving machine until 14:25, then a match). Listed with `/tmp/hits/flights.py log list` (hit by hit, with a flight from an ASSUMED contact point) and `/tmp/hits/second.py`.

**What the log shows**
- He squeezed the grip on 143 of 201 hits (71%), mostly fully.
- Short pushes: the balls he pushed had almost no backspin. From the opponent: between 9 turns a second backspin and 8 topspin. From the machine set to backspin: 8 to 9 turns a second. He opens the racket 30 to 58 degrees, as for a real backspin ball; the ball left 25 to 45 degrees up. (His first tries, 14:21:36 to 14:23:15, were against the machine's TOPSPIN, 22 turns a second: 44 to 82 degrees up, which is right.)
- Why the backspin was gone: sliding on the table takes about 35 rad/s off for every m/s the ball falls at (friction .25, bounce .9; the same in reality), 70 to 100 rad/s at a push's bounce. The opponent's push left with 70 rad/s, its backspin serve with 50, the machine with 180 at most. Topspin gains at the bounce, so the opponent's topspin arrived fine (15 to 42 turns a second).
- Worked out with the rubber model (`/tmp/push/Push.cs`): his push (face 30 to 40 open, racket 1.5 to 2 m/s) leaves 16 to 38 degrees up against 0 to 8 turns a second of backspin, 2 to 19 degrees against 16 to 23, and below level against 34.
- Loops: racket 7.0 m/s (median; 8.8 in the session before), ball out 8 to 9 m/s with 57 to 72 turns a second. Squeezed (build 23: brush x1.4) against plain: 3 degrees higher, 26% more spin, no more pace. The lift does not grow above a spin ratio of .58, so that reads as a higher, slower ball.
- Where shots land cannot be read from this log (no positions). He stands about 0.7 m behind the end line (head at z = -2.15 in the world, the table's end at -1.47).
- The second look at a hit (build 22) changed loop speed by -0.1 m/s on average in this session (-0.8 in the build 22 session), 20% of loops by more than 1.5 m/s. Left as it is.
- Tracking: 6 re-centres in this session, 5 of them within 12 s at 14:25.

**The real-loop check** (by hand, with the model's numbers): racket 14 m/s at 45 degrees up, face 25 closed, against 30 turns a second of backspin gives 12 m/s, 6 degrees up, 120 turns a second, which is what measurements of trained players report. So the rubber model gives real loops for real racket speeds; his racket in the headset travels at half that.

**Changes**
- `OpponentStrokes`: `OpponentLevel.backspin` (easy .5, medium .8, hard 1) times `PushBackspin 230`, `ChopBackspin 300`, `ServeBackspin 250` rad/s (were 70, 110, 50). `MostSpinReturned` 220 -> 400. A stroke with backspin is planned on the flat path: `TryAsLowBall` lowers the speed until the ball leaves below 35 degrees (the aim's other path is a lob, and a lob with heavy backspin stops dead: that was 12 to 15% of the pushes over the table before, with light spin). A short push starts at 3.4 m/s.
- `OpponentSwing`: a brush downwards is drawn 1.3 times the ball's surface speed (`BackspinBrushShown`), upwards and sideways 3.5 as before: the shown swings stay about as they were, and the backspin they show is now on the ball.
- `ServingMachine`: spin up to 60 turns a second each way (`MaximumSpin 377`; the slider's range is set at start). The machine's own solver finds all nine landing points over the whole range at 6.0, 6.6 and 7.2 m/s (`/tmp/machine`).
- `TableTennisRacket.SwingGain` (was `BrushGain`), `ContinuousContactFriction`: squeezing the grip of the locked racket makes the racket's whole velocity count up to 1.25 times, in the hit and in the second look. `RubberImpact` is build 22's file again (the brush gain is gone). The `Hit:` line ends with `Grip squeezed: the racket's speed counts 1.xx times.`
- Logging: `[MetaTT] Shot came down on '<collider>' at <world point>, N s after it was struck at <world point>; it arrived at N m/s.` once for each hit; `[MetaTT] Table space in the world: origin ..., one metre towards the opponent ..., one metre up ...` at start (in the scene the table is at (-1.6, 0, -0.1), not turned).
- Not changed: the rubber model, the flight, the opponent's topspin and sidespin, its misreading, the second look.

**Offline numbers**
- `/tmp/arrive/Arrive.cs`, `/tmp/scan/Scan.cs` (flight + one bounce with the table's numbers): the opponent's push reaches the player with 16 to 17 turns a second of backspin at medium (22 in a pushing rally), 23 to 24 at hard, 4 to 6 at easy; build 23: +4 (topspin). Chop 23 (medium), 32 (hard). Backspin serve 18 to 20 (medium), 25 to 28 (hard); it still comes off the end of the table before a second bounce. Lobs among pushes over the table: 4 to 5% (were 12 to 15%).
- Machine: set to 40, 50, 60 turns a second of backspin, the ball arrives with 26, 36, 46; set to 29 (the old limit) with 15.
- `/tmp/firm/Firm.cs`: squeeze x1.25 on a loop against the machine's topspin (racket 7 m/s): 9.1 -> 10.7 m/s, 15 degrees up both, 64 -> 76 turns a second. Build 23's squeeze: 9.6 m/s, 19 degrees, 84. Short push: 4.6 -> 5.1 m/s.
- matchtest: games run through as before.

**Checked:** compiles against the real libraries; the checks above. **Not checked:** anything on the headset; the landing line (it runs in Unity's collision callback).

**Open:** whether loops still fall short. The next log answers it: `Shot came down` lines give depth for every hit. If they do, the lever is his racket speed in the headset (half of a real loop's), not the model.

**If it is wrong on the headset:** `ProjectNotes/backup-2026-12-09-before-real-backspin/` has build 23's eight files. Parts: `backspin = ...` in `OpponentLevel` (lower it for lighter backspin), `MaximumSpin` in `ServingMachine`, `SwingWithFullSqueeze = 1f` in `TableTennisRacket`.

## Build 25 (Dec 9, 22:45): the app starts in the table tennis room; hints in both rooms name the other room

Zack (22:34): make the hints easier to understand, let the table tennis room come first, add hints in the room where the rubbers are put on, and give both rooms a hint about the other room. Quickly: there is a next step waiting. (Nothing about build 24 was said; no log of it was pulled.)

**Changes**
- New menu **MetaTT > Setup > Set Up Room Hints** (`Editor/RoomHintsSetup.cs`): rewrites only texts and the scene order, so the two big room setups do not have to run again. Report: `ProjectNotes/room-hints-setup-report.txt` (APPLIED 22:42).
- Build scene list: PlayRoom, AssemblyRoom (was the other way round). The Meta Quest build profile uses the global list.
- PlayRoom, 'Welcome panel' (words in `PlayRoomSetup`): title TABLE TENNIS ROOM; three numbered first steps (tap B for a racket; A closes the panel, A again starts a match; serve with the other hand's trigger), four rows (GRIP squeeze = more power and spin, LEFT STICK level, X ball machine, Y height), and in teal the way to the RACKET WORKSHOP (hold B + X together, and again to come back). Button: PRESS A TO CLOSE. The texts keep their lines whole and shrink to fit (`ShrinkToFit`, 27 down to 20).
- AssemblyRoom, 'Assembly tutorial' (words in `GlueGuideSetup.ControlReminder`): the foot of the panel is two lines: GRIP pick up and hold / TRIGGER squeeze glue, cut with the knife; in teal: Hold B + X together: go to the TABLE TENNIS ROOM. `AssemblyStation`: the first instruction says what the room is for and that GRIP picks things up; the last says "Hold B + X together to go and play."
- `RoomStartPose`: waits up to 4 s (was 1.5) for a head pose before placing the rig, because the play room is now the first room of a cold start.

**Checked:** compiles; the menu ran (APPLIED); the scene files and the scene list read back as intended; line widths measured with Liberation Sans outside Unity (all inside their boxes at full size). **Not checked:** anything on the headset: how the panels look, and a cold start straight into the play room (so far the app always started in the workshop).

**If it is wrong:** `ProjectNotes/backup-2026-12-09-before-room-hints/` has the four scripts, both scenes and `EditorBuildSettings.asset` as they were.
