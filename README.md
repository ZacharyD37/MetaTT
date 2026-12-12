# MetaTT

**Table tennis with real spin, and a mixed-reality workshop where you glue your own racket.**
A Meta Quest 3 app built in Unity 6 with the Meta XR SDK.

Final project for CSCI 379, Design and Development for XR (Bucknell University, Fall 2026, Prof. Brian King).


- **Demo video:** [watch on Google Drive](https://drive.google.com/file/d/1IzWtM9-9-oMdaIXsz0NyO2_pqRvEP3DW/view?usp=drive_link)
- **Design document:** submitted on Moodle; the first-version sketches are in [`docs/design`](docs/design)

## Screenshots

Recorded on the Quest 3.

| | |
|---|---|
| <img src="docs/screenshots/table-room-welcome.jpg" width="420" alt="The table tennis room with its welcome panel and the scoreboard"> | <img src="docs/screenshots/match-opponent-serve.jpg" width="420" alt="The computer opponent serving, with the scoreboard beside the net"> |
| The app starts in the table tennis room. The welcome panel lists the first steps and the controls. | A match: the opponent serves, the scoreboard names what happens. |
| <img src="docs/screenshots/workshop-real-table.jpg" width="420" alt="The mixed-reality workshop: a blade in the holder and the rubber on a work mat, placed on a real desk"> | <img src="docs/screenshots/ball-machine.jpg" width="420" alt="The ball machine at the far end of the table with its panel"> |
| The workshop in mixed reality, placed on a real desk. Labels on the mat say what to do next. | Practice against the ball machine. |

<img src="docs/screenshots/height-panel.jpg" width="420" alt="The player height panel over the table">

The height panel: measure your eye height, then fine-tune it.

## What it is

The app has two rooms. Hold **B + X** together to go from one to the other.

**Table tennis room (VR, the app starts here).** You stand at a regulation table and play a game to 11 against a
computer opponent, or practise against a ball machine. The racket's rubber follows a published, measured impact
model, so a loop, a push or a block does what it does on a real table: the angle of the face sets the direction,
the speed of the swing sets the pace, and brushing across the ball sets the spin.

**Racket workshop (mixed reality).** The assembly station appears on your own real table. You choose one of two
blades, glue the blade and the rubber, attach the rubber, cut around it, turn the blade over and do the other side.

| Blade 1, with both rubbers | Blade 2 |
|---|---|
| <img src="Tools/BladeModel/out/previews/three_quarter_rubbers.png" width="340" alt="Preview render of the first blade with both rubbers"> | <img src="Tools/BladeModel/out/previews_aigis/three_quarter_rubbers.png" width="340" alt="Preview render of the second blade"> |

Both blade models were built by a script from my own phone videos of two real blades (see [`Tools/BladeModel`](Tools/BladeModel)).

## Features

- **A match with rules.** Serve, let, one bounce, no volley, game to 11 with two clear, serve change every two points.
  A scoreboard shows the score, the reason for each point and the opponent's last stroke.
- **A computer opponent with three levels.** It plays drives, loops, chops, pushes, flicks and sidespin, aims with
  the ball's own flight model, and misreads heavy spin more on the lower levels. Its swing is drawn from the ball it
  sends, so its spin can be read from its racket, and it holds the racket shakehand.
- **Ball physics.** Rubber contact from a measured impact model, table friction, air drag and spin lift.
  Physics runs at 180 Hz so a fast racket still meets the ball.
- **A ball machine.** Speed, spin (up to 60 rev/s either way) and nine landing points.
- **Racket assembly on a real table.** MR Utility Kit finds a table in the room scan; the station is placed on its
  nearest edge and the parts rest on the real surface. Without a scan, a virtual bench comes to you.
- **Liquid glue.** Squeeze the bottle, spread the puddle with the roller; a guide panel and labels on the mat show
  what is left to do. Snap zones seat the blade and the rubber.
- **Feedback you can feel and hear.** Hits click and pulse with their speed, a brushed ball buzzes and hisses,
  points chime, buttons tick. All sounds are generated in code; the repo contains no audio files.
- **Comfort.** No artificial movement. A height setting for seated or standing play, a racket lock so no button is
  held during a rally, and a fade to black between rooms.

## Controls

| Where | Control | What it does |
|---|---|---|
| Table room | **B** (tap) | A racket comes into your right hand and stays there. Tap again to let go. |
| | **GRIP** | Pick up a racket by hand. With a locked racket: squeeze while hitting for up to 25% more swing. |
| | **A** | Close the welcome panel; start or stop a match (or the ball machine). |
| | Other hand's **TRIGGER** | Your serve: hold for a ball, let go to toss it. |
| | **Left stick** up / down | Opponent level: easy, medium, hard. With the machine: speed and spin. |
| | **Right stick** | With the machine: landing point. |
| | **X** (tap) | Opponent or ball machine. |
| | **Y** | Height panel: measure your eye height (A), fine-tune (left stick). |
| Workshop | **GRIP** | Pick up and hold a part or a tool. Let go over a glowing holder to seat it. |
| | **TRIGGER** | Squeeze the glue bottle; cut with the knife. |
| Both | **B + X** (hold) | Go to the other room. |

## Requirements

**Hardware**
- Meta Quest 3 with its two Touch Plus controllers (Quest 3S should work; not tested).
- For the workshop on a real table: a table at least 0.93 m wide and 0.56 m deep, added in the headset's Space Setup.
- A PC with a USB-C cable to build and install.

**Software**
- Unity **6000.3.24f1** (Unity 6.3) with Android Build Support (OpenJDK, Android SDK and NDK tools).
- Git with [Git LFS](https://git-lfs.com) (textures, models and lightmaps are stored in LFS).
- Packages, resolved by Unity from `Packages/manifest.json`: Meta XR Core SDK, Interaction SDK and MR Utility Kit
  209.0.0; Universal Render Pipeline 17.3.0; OpenXR Plugin 1.19.0 with Unity OpenXR: Meta 2.7.0; Input System 1.20.0.

## Build

1. Install Git LFS once: `git lfs install`
2. Clone: `git clone https://github.com/ZacharyD37/MetaTT.git`
3. In Unity Hub choose **Add > Add project from disk**, pick the cloned folder and open it with Unity 6000.3.24f1.
   The first import takes several minutes. If the Package Manager cannot resolve the `com.meta.xr` packages, add the
   free Meta XR Core SDK, Interaction SDK and MR Utility Kit to your Unity account from the Asset Store and reopen.
4. Open **File > Build Profiles**, select **Meta Quest** and press **Switch Profile** (the first switch re-imports
   the assets for Android). The scene list is `PlayRoom`, then `AssemblyRoom`.
5. Build with the menu **MetaTT > Quest > Build APK**, which writes `Builds/Quest/MetaTT.apk`
   (or use the **Build** button of the Build Profiles window).

## Install and run

1. Turn on developer mode for the headset in the Meta Horizon phone app, connect the headset by USB and allow USB debugging.
2. Either use the menu **MetaTT > Quest > Build and Run on Headset**, or install the APK yourself:
   `adb install -r Builds/Quest/MetaTT.apk`
3. In the headset, start **MetaTT** from the app library (under *Unknown Sources*).
4. For the workshop, run **Space Setup** in the headset's settings first and add your table, then allow the app to
   use spatial data when it asks.

**MetaTT > Quest > Save Headset Log** writes the app's log to `ProjectNotes/quest-logcat.txt`. Every racket hit
writes a line (racket speed, speed into and across the rubber, ball speed and spin before and after), which is how
the ball physics was tuned.

## Project layout

| Path | Contents |
|---|---|
| `Assets/TableTennis/Scenes` | `PlayRoom` (VR table tennis room) and `AssemblyRoom` (MR workshop) |
| `Assets/TableTennis/Runtime` | The game's C# scripts (ball, racket, rubber model, opponent, match, assembly, rooms) |
| `Assets/TableTennis/Editor` | Setup menus under **MetaTT** (rooms, match, hints) and the Quest build tools |
| `Assets/TableTennis/Models`, `Completion`, `Materials`, `Physics` | Meshes, materials and physics materials |
| `Tools/BladeModel` | Python scripts that build the two blade models from traced video frames |
| `ProjectNotes` | Development notes build by build (`meta-sdk-transfer.md`) and the setup tools' reports |
| `docs/design` | First-version storyboard and sketches from the design document |

Where to start reading the code: `RubberImpact.cs` (the rubber model, plain arithmetic), `ContinuousContactFriction.cs`
(where a hit is answered), `PhysicalHold.cs` (how a held racket moves through physics), `AiOpponent.cs` with
`OpponentStrokes.cs` and `OpponentSwing.cs`, `TableTennisMatch.cs` with `RallyReferee.cs`, `AssemblyStation.cs`,
and `RealTableStation.cs` (the station on a real table).

## Known issues and limitations

- Panels are worked with the controller buttons printed on them. Pointing (ray) and poking at the panels are not built.
- Tracked hands can grab the workshop's parts and tools, but this has not been playtested. Table play needs controllers.
- No occlusion in mixed reality: real hands and objects do not hide virtual parts, and nothing casts a shadow on the real table.
- The racket built in the workshop is not carried into the match: the table room always offers both finished rackets.
- No left-handed workshop layout, and no volume or vibration settings. (Left-handed play works: pick the racket up
  with the left GRIP, then tap B.)
- The frame rate is about 72 fps on the Quest 3.

## Future development

- Two headsets in one match (the original plan), with Netcode for GameObjects.
- Ray and poke interaction for the panels, and a settings panel for volume and vibration.
- Occlusion by real hands and objects in the workshop with the Depth API.
- Carry the racket you built into the match, with different rubbers that play differently.
- A two-colour ball and a "last hit" line on the scoreboard, so spin can be seen as well as felt.
- Stronger and more natural opponent strokes on the higher levels.
- Profiling on the headset and a performance pass.

## Credits

- **Meta XR Core SDK, Interaction SDK, MR Utility Kit** (Meta Platforms): Meta's SDK licence. `Unity-DepthAPI`
  (oculus-samples) is referenced in the package manifest but not used in the scenes.
- **Unity packages** (URP, OpenXR, Input System, TextMesh Pro): Unity Companion License.
  The **Liberation Sans** font shipped with TextMesh Pro: SIL Open Font License.
- **Rubber and table contact model:** fitted values from *Physics Models for Sim-to-Real Transfer in
  Professional-Level Robot Table Tennis*, [arXiv:2606.28805](https://arxiv.org/abs/2606.28805).
- **Reading the opponent's strokes** follows written coaching by Larry Hodges ("Reading Service Spin").
- **Blade models:** built for this project from my own videos of a STIGA Defensive Classic and a Xiom Aigis AL.
  No logos or badges are reproduced; the names belong to their owners.
- **Everything else** (studio, table, net, ball machine, tools, rubbers, panels, all sounds) was made for this
  project and my midterm, from Unity primitives, script-generated meshes and code-generated sounds.
- `.gitignore` from [github/gitignore](https://github.com/github/gitignore) (CC0); `.gitattributes` from
  [gitattributes/gitattributes](https://github.com/gitattributes/gitattributes) (MIT).

## AI usage

I used **Claude (Anthropic)** as a pair programmer throughout.

- **Planning:** each feature was planned in conversation before any code was written.
- **Code:** Claude wrote C# scripts and followed my
  decisions and corrections. The Python tools in `Tools/BladeModel` were written the same way.
- **Testing outside Unity:** game logic that needs no engine (rubber model, ball flight, referee, opponent) was run
  outside Unity before each build.
- **Reading the headset:** after each of my playtests Claude read the headset log (one line per hit) and we decided
  the next change from those numbers together with what I had felt.
- **Documents:** the development notes in `ProjectNotes`, the final update of the design document and this README
  were drafted with Claude and reviewed by me.

What stayed mine: the idea and the design, every playtest on the headset, and the decision after each one about
what was right, what felt wrong and what to build next.
