# Delivery Driver Simulator

A satirical 3-lane endless runner in Unity 6000.7.1f1 with URP. You play a dead-serious courier carrying one package through absurd delivery zones.

## Status

| Step | State |
|---|---|
| URP project and folder structure | done |
| `PlayerController`: 3 lanes (-1/0/1, 3 m apart), jump, slide/fast-fall, ramp wedges, speed curve with hard cap, per-map multipliers, crash with placeholder ragdoll, R restart | done, checked by the bot test |
| `TrackTheme` maps: Main Street (Punch), Frostbite (slippery lanes), Zero-G (high float) | done |
| `TrackSegment`, pooled `SegmentSpawner`, 9 colour-coded dev chunks, debug HUD | done; every chunk is passable on every map at 18 and 30 m/s (`-ddplay`) |
| Auto-Delivery: package pickups, House/Porch zones, auto-thrown pooled packages, tips + score (`DeliveryCarrier`) | done, checked by `-ddtest` |
| Greybox Choice Tunnel (one gate per map, spawned on demand) + Stage Tester editor window | done |
| Priority Mystery Parcels + 5 power-ups (`PowerUpManager`) | done, each effect checked by `-ddtest` |
| Game loop UI (title, run HUD, pause, Shift Terminated) + local high scores (`GameFlow`, `SaveManager`) | done, checked by `-ddtest` |
| 13 pattern chunks (weave, jump-slide rhythm, double-lane squeeze, oncoming van, delivery stretch): 22 chunks in the pool | done; all passable (`-ddplay`), reaction spacing checked (`-ddtest`) |
| Distance-based difficulty ramp (`DifficultyRamp`): speed, reaction-time tightening, obstacle density | done, checked by `-ddtest` |
| Tip Shop upgrades (`UpgradeManager`, `ShopPanel`), Settings panel (`GameSettings`, `SettingsPanel`) | done, checked by `-ddtest` |
| Camera juice (`CameraJuice`: speed FOV, Espresso punch, shake) + floating +$ tip popups (`TipPopups`) | done, checked by `-ddtest` |
| Random choice-tunnel placement, Delivery Stars, final art | later |

## Auto-Delivery

There are no coins, Tips markers or item boxes on the road. Deliveries are the only collectible.

`DeliveryDirector` (on the Track object) keeps the road busy:
1. **Packages:** every chunk gets 7-10 brown packages, the first about 40 m into a run: roughly one every 5 m, spread over all 3 lanes. Besides the hand-placed spots, the builder adds a package spot every 3 m in each lane wherever it's reachable (no obstacle in or over it, not in an oncoming van's path). Running through one gives +10 score.
2. **Houses:** houses line both sides of the whole road, one every 8 m. They are 48 imported Tokyo shop buildings, and most want nothing. Each package lights up one house 1-3 chunks ahead (its stoop and windows turn **gold**), which is its address, so many orders are open at once. The gold beacon marks the next one. Once a house gets its package, it flashes and goes back to normal.
3. **Delivering:** pass the house in **any lane** with the package and it's thrown to the porch automatically (its invisible porch zone covers the whole road; there's no marking on the ground). The house flashes gold, then white; you get +1 tip and +50 score. Every time your Tips go up, a big outlined green **+$N** punches into the feed on the right side of the screen and the TIPS counter pulses green (`TipFeed`; yellow with x2 during Double Tips), as well as the +$N that floats over the porch.
4. **Missed packages:** a package you don't pick up just disappears behind you: no banner, no penalty. Driving past a house while still holding its package quietly drops that package (counted in the dev stats only).
5. **Collectable route:** each chunk's packages lie along ONE route you can follow and grab them all (`DeliveryDirector > Collectable Route`). Lane changes are only planned where there's room at the current speed (more on ice), never through a wall, never sideways up onto a platform, and each chunk's route starts where the last one ended. A bot that steers to the nearest package collects 100% on every map at 18 and 28 m/s (38-75 packages per 450 m), vs 64-75% with the old random spots.
5. **Double packages:** about 1 in 4 spots (Double Chance) holds two boxes stacked together. Picking it up gives you both, and they go to one gold-lit house; you throw both as you pass it. Each package of a double is worth **2×** (DeliveryCarrier > Double Multiplier): +20 each on pickup, +100 and 2 tips each on delivery. A double is worth 240 in all, against 120 for two singles. The HUD calls it "Next DOUBLE package" and shows the house as "x2", and you carry two stacked boxes.

The HUD's top line shows the next package's lane and distance, and the next house. All of these values are on the DeliveryDirector inspector (Packages Per Chunk, House After Chunks and so on).

## Priority Mystery Parcels (? boxes) and power-ups

Yellow **?** boxes float over a lane, at most one per chunk, the first after about 120 m and then at least 160 m apart (`MysteryParcelDirector` on the Track object: Chance Per Chunk, First Parcel After, Min Gap). Run through one to get a random power-up. Some sit in tempting spots, like on top of the delivery truck. They're pooled with their chunk: picking one up only hides it.

`PowerUpManager` (on the Player) runs a timer per effect. Taking the same one again refreshes it, different ones stack, and a crash clears them all. When a timer ends, exactly what it changed is restored:

| Power-up | Effect | Default |
|---|---|---|
| Espresso Overdrive | 1.4× speed (eased in and out), invincible; obstacles ahead shatter into debris | 7 s |
| Bubble Wrap Shield | absorbs one hazard hit; the obstacle bursts and the bubble pops | until hit |
| Package Magnet | packages in all 3 lanes up to 16 m ahead fly to you | 8 s |
| Express Drone Lift | hover 5.4 m above the road, clearing blocks, DUCK signs and the punch wall; the tether grabs packages in your lane | 6 s |
| Double Tips | 2× Tips on every delivery that lands (score unchanged) | 12 s |

After Espresso or the Drone ends, or the shield pops, you get 1.2 s of grace (still invincible) so you can't die the moment it wears off. Shattered obstacles come back when their chunk is reused.

The PowerUpManager only touches the player through three hooks on `PlayerController`, which do nothing unless a power-up is active: `HitInterceptor`, `SpeedMultiplier` (1) and `LiftHeight` (0). It also sets `DeliveryCarrier.TipMultiplier` (1). Normal movement and delivery maths are unchanged.

The HUD lists active power-ups with time left, and shows a yellow banner on pickup and when the shield pops.

## Game loop and high scores

`GameFlow` (on DevRun) runs the shift: **Title -> Running <-> Paused -> Shift Terminated -> Retry / Menu**. It only sets `Time.timeScale` and listens for the crash, so movement, physics, power-ups and delivery maths are untouched.

- **Title overlay:** shown on Play. The road is frozen behind it until you click **Start Shift** (or press Enter). It shows Best Tips, Best Distance and Lifetime Tips. Untick GameFlow > Show Title to skip it while iterating.
- **Run HUD** (uGUI + TextMeshPro, `RunHUD`): Tips, Distance and Score at the top right, the next order at the top centre, both on dark 55% panels sized to the text (the order text drops below the F1 debug box whenever that's showing), active power-ups with time left, banners for pickups and the shield popping, a floating **+$X** (or **+$X x2!** during Double Tips) over each porch that gets a delivery, and a pause button.
- **Pause** (**Esc / P** or the HUD button, "Unpaid Break"): time eases to a stop over 0.12 s (GameFlow > Pause Ease Time) and the runner's controls lock at once (`GameInput.GameplayBlocked`), so a key pressed in a menu never jumps or switches lanes. Buttons: Resume, Settings, Retry Shift (sets timeScale back to 1 first), Quit to Menu.
- **Settings** (from the title or the pause menu, `SettingsPanel`): Master, SFX and Music volume sliders and a Camera Shake toggle, saved in PlayerPrefs (`GameSettings`). Master drives `AudioListener.volume`; if you assign an AudioMixer to the panel, its exposed `MasterVolume` / `SFXVolume` / `MusicVolume` parameters are set too (in dB). There's no audio in the game yet, so SFX and Music are stored for when there is. It also lists the controls. Esc or Back closes it without resuming the run.
- **Tip Shop** (title > Upgrades / Shop): see below.
- **Shift Terminated** (`GameOverUI`): appears about 1 s after a crash, once the wipeout has played. It shows Run vs Best Tips and Distance (NEW BEST! when beaten), shift length and lifetime tips. **Retry Shift** (or Enter / R) starts a fresh run with no title; **Quit to Menu** goes back to the title. Both reload the scene, so no state from the old run can leak.
- **Saving** (`SaveManager`, PlayerPrefs): BestDistance, BestTips and TotalLifetimeTips are recorded at the moment of the crash. Packages still in the air when you crash don't count. The bots save under a separate `ddbot_` prefix, so they never touch your records.
- The OnGUI debug box (speed, lane, chunk) shows only in the editor and dev builds; **F1** toggles it.

## Tip Shop (upgrades)

`UpgradeManager` stores upgrade levels in PlayerPrefs (bots use the `ddbot_` prefix). Lifetime Tips stays your honest lifetime total; purchases are recorded as Tips Spent, so **spendable Tips = Lifetime Tips − Tips Spent**. The title shows both.

| Upgrade | Levels | Effect per level | Costs |
|---|---|---|---|
| Double-Shot Espresso | 0-5 | +1 s Espresso Overdrive | 10, 20, 35, 55, 80 |
| Stronger Package Magnet | 0-5 | +3 m Magnet pull range | 10, 20, 35, 55, 80 |
| Pre-Wrapped | 0-1 | every shift starts with a Bubble Wrap Shield | 40 |
| Customer Charm | 0-5 | +0.2× Tips on every delivery (fractions carry over, so it pays even on 1-Tip deliveries) | 25, 50, 90, 140, 200 |

The shop shows each upgrade's level, what it gives and the next price; Buy is greyed out when you can't afford it or it's maxed. Upgrades are read once at run start (`PowerUpManager` / `DeliveryCarrier` Start), so a purchase applies from the next shift. With nothing bought every bonus is neutral and the maths is exactly as before. Costs live in `UpgradeManager.Costs`.

## Difficulty ramp (distance-based)

`DifficultyRamp` (on DevRun) replaces the old time-based speed curve:

- **Speed:** base speed = start speed (12) + **Speed Ramp Rate** (0.15 m/s per 100 m), capped at **Max Forward Speed** (24). So it's 15 m/s at 2 km, 18 at 4 km, and hits the cap at 8 km. Changes are smoothed (Max Speed Change Per Second), so switching maps or skipping in the Stage Tester never jolts.
- **Reaction time:** the spawner's Min Reaction Time tightens from 0.55 s toward **Min Reaction Time Floor** (0.45 s) as speed approaches the cap, and never goes below the floor. The post-action recovery time (0.75 s) isn't tightened. Frostbite overrides them (0.75 s / 0.95 s) because lane changes take 1.9x as long on ice.
- **Obstacle density:** each 100 m adds **Obstacle Density Ramp** (1.5%) to the chance that a breather chunk (no obstacles) is swapped for a chunk of the same difficulty with obstacles, up to **Obstacle Density Cap** (45%).
- **Per map:** TrackTheme > Difficulty Ramp overrides the rate, cap, floor and density ramp (0 = use DifficultyRamp's value).
- **Power-ups:** it only sets `PlayerController.BaseSpeedOverride`. Espresso still multiplies on top (1.4× the *current* ramped speed) and eases back to the current ramped speed, not the start speed.
- **Reset:** everything comes from run distance, so Retry Shift (which reloads the scene) starts at 12 m/s and 0.55 s again. Untick Ramp Enabled to fall back to the old time curve.

Chunk difficulty tiers still come from the SegmentSpawner (Medium from 400 m, Hard from 1200 m).

## Camera feel

`CameraJuice` (on the Main Camera, after the ChaseCamera) changes only the camera, never physics or hitboxes:

- **FOV:** widens smoothly from Min Fov (70) to Max Fov (80) with the ramped base speed, plus an Espresso Fov Punch (+9) while Espresso is on.
- **Shake:** a short, decaying shake on obstacle smashes (punch, Espresso), the Bubble Wrap popping, and the Game Over crash. Shake Intensity, Roll, Decay and the amount per event are all in the inspector. The Settings toggle turns it off.

The +$ tip popups (`TipPopups`, under the HUD) are pooled TextMeshPro labels: Popup Duration, Rise Distance, Pop Scale and colours are in the inspector.

## Stage Tester (Tools > Delivery Runner > Stage Tester)

Also opens from the PlayerController's component menu: right-click > Open Stage Tester.

- **Play Mode:**
  - Switch stage instantly: Dev Map (base moveset), Main Street, Frostbite or Zero-G.
  - Spawn Choice Tunnel Now: lays one about 1 s ahead. The left gate goes to Main Street, middle to Frostbite, right to Zero-G.
  - Lock speed, jump to top speed, or follow the ramp.
  - Difficulty Ramp: live ramp distance, speed (base and cap), difficulty multiplier and %, current reaction time against its floor, and obstacle density. Buttons: Reset ramp, +500 m, Skip to cap, and a Ramp enabled toggle.
  - Add or clear test packages.
  - Test Crash / Wipeout, and Restart.
  - Power-ups: Trigger Random Power-Up, one button per power-up (lit while active), Clear Power-Ups, and a live readout of what's running.
  - Game loop: current state, Start Shift, Pause / Resume, Quit to Menu.
- **Both modes:** the saved high scores, and Reset High Scores (editor saves are separate from the .exe's). The Tip Shop wallet and levels, +100 Lifetime Tips (for testing the shop) and Reset Upgrades (refunds everything).
- **Edit Mode:** the stage buttons pick which stage the next Play starts on (DevRunManager > Start Theme Index; -1 = Dev Map).
- A checklist reports any missing system (spawner, themes, tunnel prefab) instead of erroring.
- It's editor-only (Editor folder plus `#if UNITY_EDITOR`), so it never ships in the .exe.

## Layout

```
Assets/_Game/
  Scripts/Core     GameInput, ChaseCamera, CameraJuice, DevRunManager (maps / restart), DifficultyRamp, GameFlow (title/pause/game over),
                   SaveManager, UpgradeManager, GameSettings, MovementModifiers, IPunchable
  Scripts/Player   PlayerController, DeliveryCarrier, PowerUpManager, PowerUpType
  Scripts/Track    TrackSegment, SegmentSpawner, TrackTheme (SO), Obstacle, MovingHazard, BreakableBarrier,
                   PackagePickup, DeliveryTarget, DeliveryDirector, MysteryParcel, MysteryParcelDirector, ChoiceTunnel/Gate,
                   ObstacleRow (row analysis for reaction spacing)
  Scripts/UI       RunHUD, GameOverUI, TitleOverlay, ShopPanel, SettingsPanel, TipPopups (uGUI + TextMeshPro), GreyboxDebugHud (dev box, F1)
  Scripts/Dev      DevAutotest (-ddtest), DevPlaythrough (-ddplay)
  Scripts/Editor   DevMapBuilder (+ .UI.cs: the GameUI canvas, + .Patterns.cs: the pattern chunks), DevMapAutoOpen, DevBuild, StageTesterWindow
Assets/TextMesh Pro         TMP Essential Resources (font, shaders, settings)
  Prefabs/DevChunks        30 chunk prefabs (Easy_*, Medium_*, Hard_*), split into per-map pools
  ScriptableObjects/Themes the 3 TrackTheme assets
  Scenes/DevMap.unity
```

## Controls

- **A / D** or the arrow keys: change lane
- **Space / W**: jump
- **S / Ctrl**: slide on the ground, or fast-fall in the air
- **E / F / left click**: punch (Main Street only)
- **1 / 2 / 3**: switch map
- **R** or Retry Shift: restart
- **Esc / P**: pause; **Enter**: Start Shift on the title, Retry on Shift Terminated
- **F1**: show or hide the dev stats box

## Rules

- Touching any obstacle ends the run, whether head-on or from the side. Obstacle tops are walkable.
- Punch walls need the Punch ability (`Obstacle.RequiredAbility`). The spawner hides them on maps that don't have it.
- Sliding uses a tiny step offset so the CharacterController can't lift itself into DUCK signs.

## Houses

The houses are the 48 shop buildings from the Sketchfab "Tokyo scene (game ready)" pack (`C:\Users\apps\Downloads\tokyo-scene-gameready.zip`). `Tools/split_buildings.py` (Blender 5.3, headless) split them out of the scene into `Art/Buildings/TokyoBuildings.glb` (17 MB, imported by glTFast). Each building is one **Body** mesh (its own PBR materials, neon signs included) and one **Glass** mesh, turned so the shopfront (the side with the neon strip) faces the road. `Tools/tokyo_buildings.json` lists their sizes (1.2k-8k triangles each). Re-run the script to change which buildings are used:

```
blender -b --factory-startup --python Tools/split_buildings.py -- <scene.glb> Assets/_Game/Art/Buildings/TokyoBuildings.glb Tools/tokyo_buildings.json
```

- `DevMapBuilder.Houses.cs` (`TokyoHouse`) puts a random building in every house slot, with no two in a row on one side the same. A house is 2 renderers (body + glass) plus its stoop, mailbox and curb tree. No colliders on any of it.
- Each building is scaled down (never up) to fit its slot: 7.8 m of frontage on normal chunks, 3.9 m on dense ones (a house every 4 m). Buildings that would need shrinking below 75% are skipped for that slot.
- The glass uses the game's dark slate-blue `WindowGlass`. A house waiting for a package lights its stoop and windows **gold**.
- Only the `Visual` child changes. The root, trigger zone and landing point (where the gold beacon stands) are where they always were. `HouseVariant` re-rolls a setback of ±0.3 m and a height change of ±6% each time a pooled chunk comes back.
- If the glb is missing or not imported, the builder falls back to the 6 generated styles (suburban gable, colonial, modern flat-roof, bungalow, split-level, townhouse; Poly Haven stucco / wood textures, materials in `Art/Materials/Houses`).
- **Licence:** the zip has no licence file. Check the model's Sketchfab page for its licence (and credit the author if it is CC-BY) before shipping.

## Main Street PBR ground

- Textures (Poly Haven `asphalt_04`, `cracked_concrete_02`, 2k: diffuse, OpenGL normal, roughness) live in `Art/Textures/MainStreet`. The builder makes `Art/Materials/MainStreet/Mat_Asphalt_MainStreet` (URP/Lit, base slightly darkened so the white lane lines pop, average smoothness 0.35), `Mat_Sidewalk_MainStreet` (matte, 0.15) and `Mat_Curb_MainStreet` (the concrete, a touch lighter). URP/Lit has no roughness slot, so each roughness map is converted once into a `_metallicSmoothness.png` (alpha = 1 - roughness) and Smoothness is scaled so the average hits the target.
- They're set on the Main Street TrackTheme (**Ground Materials**: Road / Sidewalk / Curb Material, Road / Sidewalk Tile Metres). Other maps leave them empty and stay greybox. Any map can get its own.
- **Tiling never stretches:** each road / sidewalk / curb renderer gets its texture tiling from its world position and size (`TrackSegment.ApplySurfaces`), so a chunk stretched for row spacing keeps 4 m asphalt tiles (2.5 m concrete), and the texture runs straight across chunk seams (re-anchored after a floating-origin shift too).
- **Curb:** every chunk now has a visible 0.14 m curb strip and a sidewalk raised 0.14 m, both visual only. The original curb box is still there, invisible, with its collider unchanged.

## Frostbite and Zero-G roads

- **Frostbite:** Poly Haven `snow_02` (2k: diffuse, OpenGL normal EXR, roughness JPG) in `Art/Textures/Frostbite`, on `Art/Materials/Frostbite/Mat_Road_Frostbite`. Tinted cool and a little dimmer so the white lane lines still read.
- **Zero-G:** ambientCG `Metal063` (2k: colour, NormalGL, roughness, metalness) in `Art/Textures/ZeroG`, on `Mat_Road_ZeroG`. Darkened through the material's Base Color tint (0.4) rather than the texture, so you can tune it in the Inspector. The metalness map goes into the Metallic/Smoothness map's red channel (x0.85), so the road mirrors the night sky. Delete `Metal063_metallicSmoothness.png` to rebuild it after changing the scale.
- Their sidewalks and curbs stay greybox. The builder's `PbrMaterial` now takes `.exr`, `.jpg` or `.png` maps, plus an optional metal map.

## HDRI skies

- Each map has its own sky (TrackTheme > **Sky & Light > Skybox**): Main Street = `kloofendal_48d_partly_cloudy_puresky`, Frostbite = `kloofendal_overcast_puresky`, Zero-G = `NightSkyHDRI009`. `Tools/prepare_skies.py` (Blender 5.3, headless) turns the source EXRs into `Art/Skies/Sky_<Map>.exr` (half-float EXR: Blender's .hdr writer applied its display curve and flattened the sky) (62 MB for all three instead of 175 MB). It bakes in an exposure (night sky x4, it was about 25x darker than the day skies) and clamps pixels brighter than 40 (the clear sky's sun peaked at about 75,000, which would blow out bloom and glossy reflections; the Sun light is the real sun):

```
blender -b --factory-startup --python Tools/prepare_skies.py -- Assets/_Game/Art/Skies <partly_cloudy.exr> <overcast.exr> <night.exr>
```

- Unity imports each `.exr` as a 2048 HDR cubemap with glossy-reflection mips (BC6H), on a `Skybox/Cubemap` material in `Art/Materials/Skies` (tweak Exposure / Rotation / Tint there; the builder keeps your changes). Rotation is 0: the clear sky's sun already sits behind-right, within 2° of where the Sun light comes from.
- **Per map** (`DevRunManager` swaps them on every map switch): skybox, glossy reflections (the sky's cubemap, so the metal road mirrors the stars), fog colour (each sky's measured horizon colour), and for Frostbite / Zero-G their own ambient and Sun colour / strength (**Override Ambient**, **Override Sun**). Frostbite is overcast: cool, soft light (0.9) with faint shadows. Zero-G is night: dim blue moonlight (0.6). Main Street keeps the golden-hour Sun and ambient. The Sun's direction never changes.

## Fog and shadows

- **Distance fog:** ExponentialSquared, coloured like each map's sky so the far street melts into the horizon. Tweak it per map on the TrackTheme asset (**Distance Fog > Fog Density**, about 0.012-0.018; changes show live in Play Mode). Untick **Fog Matches Sky** to pick your own **Fog Color**. The plain Dev Map uses **Dev Fog Density** on DevRunManager. Switching maps (Choice Tunnel or 1/2/3) swaps the fog straight away.
- **Golden hour:** the **Lighting Rig** object in the scene holds the Sun and the Global Volume (click them from its Inspector). The Sun is low (18° up) and warm, coming from behind-right so eaves and obstacles throw long shadows across the lanes. The Volume profile `Settings/DM_GoldenHour.asset` has ACES tonemapping, Color Adjustments (contrast +12, saturation +5) and Bloom (threshold 1.1, intensity 0.25, so only HDR-bright things like the gold beacon glow). The builder creates the profile once and keeps your tweaks after that.
- **Sun shadows:** the Sun light uses its own bias (Depth 1.25, Normal 1.6) to stop the striped shadow acne under the eaves, and Soft Shadows are switched on in the URP asset. URP measures bias in shadow-map texels, so its numbers are bigger than the Built-in pipeline's 0.05 / 0.4.

## Dev Map colour guide

| Colour | Meaning |
|---|---|
| grey | road (each map gets its own neutral grey) |
| light cool grey | sidewalk, from the curb under the houses (visual only) |
| sage teal | ramps and hills |
| slate violet | raised platforms |
| snow white | snowboard kicker (Frostbite) |
| **orange-yellow** (slight glow) | low barrier: **JUMP** |
| **cyan** (slight glow) | DUCK sign: **SLIDE** |
| **red** | block, truck or tall wall: **SWITCH LANES** |
| **bright green** (glow) | punch wall: **PUNCH (E)** |
| **magenta** with headlights (glow) | car / van driving at you: **MOVING**, its lane is closed |
| **violet** (glow) | ice wall / force field / truck: only a white kicker gets you over or onto it |
| gold beam + ring | the next house to deliver to (the one the HUD names) |
| brown box | a package |
| two stacked brown boxes | double package (each worth 2×) |
| yellow ? box | Priority Mystery Parcel (random power-up) |
| teal parked car | walkable: run up onto it and hop roof to roof (never a crash) |
| taxi-yellow car driving at you | jump ONTO its roof and ride it (its bumper is deadly) |
| house, normal colours | doesn't need a package (scenery) |
| house with gold stoop and windows | waiting for one of your packages (pass it in any lane) |
| orange / cyan / indigo gates | Choice Tunnel to Main Street / Frostbite / Zero-G |

## How the Dev Map is wired

The scene is generated by `Delivery Driver > Build Dev Map`. It's rebuilt automatically when it's missing or when `DevMapBuilder.Version` goes up, and pressing Play always starts it.

Delivery spots on `TrackSegment`: Package Slots (one `PackagePickup` each) and House Slots (`DeliveryTarget`). They're all hidden when a chunk spawns; the DeliveryDirector switches on only the current order's package and house. Packages, houses and gates use trigger colliders on the **Pickup** layer.

| GameObject | Components | Wired to |
|---|---|---|
| `Player` | CharacterController (h 1.8, r 0.4, step 0.35, slope 50), PlayerController | Visual Root = `VisualRoot`; Starting Theme = MainStreet; Ground Mask = Ground + Obstacle; Punch Mask = Obstacle |
| `Player/VisualRoot` | Rigidbody (kinematic), BoxCollider (disabled), box meshes | becomes the flung body on a crash |
| `Main Camera` | Camera (solid colour), ChaseCamera | Player |
| `Track (SegmentSpawner)` | SegmentSpawner | Player, View Camera = Main Camera, Segment Prefabs = all 30 DevChunks (each map uses its own TrackTheme > Chunk Pool), Start Segment = Easy_OpenRoad |
| `DevRun` | DevRunManager, DifficultyRamp, GreyboxDebugHud, GameFlow | Player, Spawner, Camera, Themes = the 3 theme assets |

Layers: 8 Ground, 9 Obstacle, 10 Player, 11 Pickup.

## Reaction spacing between obstacle rows

The `SegmentSpawner` makes sure consecutive obstacle rows are never closer than the player can react to (SegmentSpawner > Reaction Spacing):

- **Rows:** each chunk's obstacles are grouped into rows. Obstacles within Row Merge Gap (3 m) along Z count as one row, so a staggered formation is one row. Each lane of a row is open, jump, slide, punch or dodge. Long lane walls like the parked truck block their lane alongside rows instead of being rows themselves. Gated punch walls always count, so spacing doesn't depend on the map.
- **Rule:** the gap from one row's far edge to the next row's near edge must be at least `forwardSpeed × Min Reaction Time` (0.55 s). After a row with **no open lane** (a forced jump, slide or punch), it must be at least `forwardSpeed × Post Action Recovery Time` (0.75 s). The exception: if the next row has an open lane in a lane where the previous row could be jumped or slid, the normal 0.55 s applies.
- **Clamp:** when a chunk is laid (at the current speed), any row that's too close, including the first row against the previous chunk's last row, is pushed to `lastRowZ + required spacing`. The extra road goes in the gap before it, or in the chunk's flat entrance for its first row. Obstacles, houses, packages and ? boxes move with it; road, curbs, ramps, platforms and the truck stretch so everything stays connected. Which lanes are blocked, and how, never changes.
- **Per map:** TrackTheme > Obstacle Row Spacing overrides both times (0 = use the spawner's).
- **Effect on the current chunks:** at 18 m/s about 1 row pair in 4 needed pushing; at 30 m/s, the Gauntlet grows from 40 to about 53 m and the Truck to about 51 m. The `-ddtest` bot measures every row pair at both speeds.

## Audio

`AudioManager` (its own GameObject in the Dev Map; survives Retry / Quit to Menu so music doesn't restart):

- **Music:** looping source. Plays the current map's `TrackTheme > Audio > Music`, else the AudioManager's Default Music. Ducks while paused.
- **SFX:** one slot per hook, each with a clip, volume and "randomize pitch" (±0.08; on by default for LaneSwitch, Jump, Slide, PackageDelivery). An empty slot is skipped silently.
- **Volumes:** Master = AudioListener.volume; the SFX and Music sliders scale the two sources live.

| Hook | Fired by |
|---|---|
| LaneSwitch / Jump / Slide | PlayerController.LaneChanged / Jumped / SlideStarted |
| PackageDelivery | DeliveryCarrier.PackageDelivered |
| ObstacleSmash | PowerUpManager.ObstacleShattered, BreakableBarrier.AnyBroken (punch) |
| PowerUpPickup / ShieldBreak | PowerUpManager.PowerUpStarted / ShieldPopped |
| CrashGameOver | PlayerController.Crashed |
| ButtonClick | every uGUI button, plus keyboard Start / Pause / Resume (once per frame) |
| UpgradeBuy | UpgradeManager.Purchased (shop Buy buttons don't also click) |

To add sounds: open **`Assets/_Game/Prefabs/AudioManager.prefab`** and drop `.wav` files into the slots (edit the prefab, not the scene copy: the Dev Map scene is regenerated, the prefab never is). Per-map music goes on each TrackTheme asset. **Stage Tester > Test Audio Hooks** (Play Mode) has a button per hook plus live fire counts, so you can check the wiring before you have any clips.

## Map gear (E)

Each map has its own gear (TrackTheme > Movement > Abilities), and the levels are built around it. The gear is on a timer (`MapAbilities` on the Player: Duration / Cooldown per gear). It only shows while it's on, it's ready at the start of every run and map switch, and the power-up corner of the HUD shows its time left, its cooldown, or **READY [E]**. If the time runs out mid-air after a launch, it stays on until you land. It uses its own PlayerController hooks (`AbilitySpeedMultiplier`, `LaunchToHeight`) so it never fights the power-ups.

| Map | Gear | Details |
|---|---|---|
| Main Street | **Punch** (E / F / click) | Breaks the green full-width barriers. The map also has **cars**: big magenta boxes that drive at you (`Car` = MovingHazard, 10 m/s) |
| Frostbite | **Snowboard** (E: **3 s**, then **3 s cooldown**) | x1.2 speed while it's on. Leaving the lip of a **snow-white kicker** (`SnowboardRamp`) launches you. **Violet ice walls** (`KickerObstacle`) can only be cleared off the kicker in front of them (lanes without one are closed), and **violet trucks** can only be landed on off their kicker (ride the roof for the packages, or dodge the truck). Press E shortly before the kicker |
| Zero-G | **Rocket** (E: a **2 s** burst, 1 s cooldown) | Like the punch: only for one thing. Press E just before a white **launch pad** and it fires you over the **violet force field**. No speed boost (the map tops out at 22 m/s) |

Every run opens with **2 intro chunks picked at random** from the map's list (TrackTheme > Intro Chunks; SegmentSpawner > Intro Length), also when you switch maps, so no two starts are the same. Main Street: roadblocks + punch wall, a jump / slide / dodge run, a car-hop opener, an easy warm-up. Frostbite: kicker over an ice wall, an obstacle run, a kicker onto a truck, snowed-in cars, an easy warm-up. Zero-G: pad over a force field, an obstacle run, hops and a pad, floaty car hops.

### Parked cars (hop between them)

Teal parked cars (`ParkedCar` / `CarLine` in DevMapBuilder.Maps.cs) are **walkable, never a crash**: a sloped bonnet and windscreen (27°, under the 50° slope limit) up to a flat 1.3 m roof. Run straight up onto one, jump roof to roof, and if you drop into a gap the next car's front carries you up again. Packages sit on the roofs and hang over the gaps, so hopping is the best line. Chunks: `Easy_CarHop` (a line down the middle), `Medium_CarHopWeave` (cars stepping across the lanes), `Hard_TrafficJam` (all three lanes staggered), `Medium_CarHopSplit` (two lines with duck signs between), `Easy_CarPark` (breather). Main Street has all five; Frostbite gets the straight ones (little steering on ice); Zero-G gets the weave, the jam and the car park.

How the kicker maths works (heights, distances, slowest and fastest speeds) is in the comment above `KickerWall` in `DevMapBuilder.Maps.cs`. Kicker walls tell the row spacing how long you're in the air (`ObstacleRow.airSeconds`), so the next row never sits under your landing.

Tuning: Player > MapAbilities (speeds, default launch height); each kicker's own Launch Height.

## Each map has its own chunks

Every TrackTheme has a **Chunk Pool** (TrackTheme > Chunks). The spawner only picks from the current map's pool, still by difficulty tier. The Dev Map profile (no theme) uses every chunk. No chunk is shared between maps; only the safe start road (Easy_OpenRoad, also part of Main Street) opens every run.

| Map | Style | Chunks |
|---|---|---|
| Main Street (12) | city traffic and punching | OpenRoad, Hurdles, DuckSigns, DeliveryStretch / Slalom, Overpass, OncomingAlley, **PunchAlley** / PunchWall, Truck, OncomingDouble, **RushHour** |
| Frostbite (10) | straight-line jump and slide rhythms, few lane changes (steering is slippery) | **IceRink**, JumpSlide, PorchParade, Squeeze / JumpSlideRhythm, **SnowDrifts**, Squeeze / RhythmMix, SqueezeGauntlet, **Icefall** |
| Zero-G (9) | air time: weaves, launch ramps, high bridges | Weave, **LaunchPads**, **Moonwalk** / SlalomWeave, **SkyBridge**, Hill / SlalomZigzag, **Asteroids**, Gauntlet |

(Easy / Medium / Hard separated by slashes; **bold** = made for that map, in `DevMapBuilder.Maps.cs`. The pools are assigned there too, in `MapPools`.)

Every chunk is still passable on every map: switching maps mid-run (Choice Tunnel, 1/2/3) keeps the ~260 m already laid, and only new chunks come from the new map's pool. The `-ddplay` bot drives all 30 chunks on all 3 maps, and `-ddtest` checks that each map only lays its own.

## Pattern chunks

Thirteen more chunks join the random pool (`DevMapBuilder.Patterns.cs`). Like the first nine, they rotate on all 3 maps, are tagged Easy / Medium / Hard for the distance tiers, and get reaction spacing applied, so they're authored tight and stretch at speed.

| Pattern | Chunks | What it asks |
|---|---|---|
| Slalom Weave | Easy_Weave, Medium_SlalomWeave, Hard_SlalomZigzag | 2 / 3 / 4 rows of staggered tall walls; the open lane steps right → middle → left (→ middle), one lane per row. Two-lane hops between rows failed the 30 m/s bot on Frostbite: reaction spacing gives time to react, not to cross two lanes |
| Jump-Slide Rhythm | Easy_JumpSlide, Medium_JumpSlideRhythm, Hard_RhythmMix | full-width low barrier, then full-width DUCK signs (the Hard one mixes jump and slide per lane). These rows have no open lane, so the 0.6 s recovery gap applies |
| Double-Lane Squeeze | Easy_Squeeze, Medium_Squeeze, Hard_SqueezeGauntlet | two lanes walled off for 9-15 m, one clear lane carrying the packages (it moves at most one lane between squeezes). Their ? spot **always** gets a Mystery Parcel (TrackSegment > Bonus Mystery) |
| Oncoming Alley | Medium_OncomingAlley, Hard_OncomingDouble | a wrong-way van (`MovingHazard`) waits in its lane, starts driving at you (7 m/s) when you're 45 m away and stops after its travel distance. Another lane is always clear |
| Delivery Stretch | Easy_DeliveryStretch, Easy_PorchParade | no hazards: packages in every lane and a porch every 4 m instead of 8 |

For reaction spacing, a van's whole path counts as a wall in its lane, and where it stops counts as a row. The passability bot also avoids the whole path.

## Making your own chunk

1. Duplicate a prefab in `Prefabs/DevChunks` and give it a new name. The builder overwrites the original names.
2. Keep the root pivot at the **entrance**: z = 0, road surface at y = 0. The chunk runs to z = `chunkLength` (40). Keep the first and last 4 m flat and empty. The green gizmo boxes show those zones.
3. Lane centres are x = -3 / 0 / 3.
4. Hazards: a cube with a collider on the **Obstacle** layer, plus an `Obstacle` component (set a Crash Reason). For punch walls use `BreakableBarrier` instead.
5. Floors, ramps and platforms go on the **Ground** layer with no `Obstacle` component. Ramps are the `Art/GB_Wedge` mesh with a convex MeshCollider.
6. Delivery spots: add possible package positions to `TrackSegment` > Package Slots and houses to House Slots. Put them where a player can actually reach them; the director picks one per order.
7. Drag the road renderer into Road Renderers so it gets the map's tint. Set the Difficulty.
8. Right-click `TrackSegment` > **Validate Chunk**, then add the prefab to `SegmentSpawner` > Segment Prefabs.
9. Run `-ddplay` (below) to prove the chunk is passable on every map.

## Commands

Headless (with the editor closed, or from a copy of the project):

```
Unity.exe -batchmode -quit -projectPath C:\Users\gavin\DeliveryDriver -executeMethod DeliveryDriver.EditorTools.DevMapBuilder.BuildBatch
Unity.exe -batchmode -quit -projectPath C:\Users\gavin\DeliveryDriver -executeMethod DeliveryDriver.EditorTools.DevBuild.BuildWindows -ddout <dir>\DeliveryDriver.exe [-ddrelease]
<dir>\DeliveryDriver.exe -ddtest <folder>     # movement bot: autotest.txt + screenshots
<dir>\DeliveryDriver.exe -ddplay <folder>     # passability bot: every chunk, every map, 2 speeds -> playthrough.txt
```

The play build is at `Builds/Windows/DeliveryDriver.exe`.

## Known shortcuts

- The ragdoll is one rigid box with a spin, not a jointed ragdoll yet.
- Power-up visuals are greybox: speed lines, a wire-frame bubble, a horseshoe magnet, a box drone, and a "2x TIPS" sign.
- The player-facing UI is greybox uGUI (flat boxes, LiberationSans). Only the dev stats box still uses OnGUI.

## Menus

- **Title:** DELIVERY DRIVER / SIMULATOR, best Tips and Distance, Start Shift, and a row of **How to Play**, **Upgrades / Shop**, **Settings**, **Clock Out**. The controls line says what E does on each map.
- **How to Play** (`HowToPlayPanel`): the job, controls, reading the obstacle colours, each map's gear and its timer, parked cars, and power-ups. The text is the `Left` / `Right` strings in `HowToPlayPanel.cs`.
- **Tip Shop:** six upgrades. New: **Snowboard Wax** (+0.5 s snowboard time per level, 4 levels: $15 / 30 / 50 / 80) and **Quick Recharge** (-0.5 s snowboard / rocket cooldown per level, 3 levels: $30 / 60 / 100, never below 0.25 s). They apply as soon as you buy them.
- **Settings:** the controls legend explains E per map.

## Seeing what's coming

- **Chase camera** (`ChaseCamera`): 5 m up, 7.8 m behind, looking 14 m ahead (was 3.6 / 7.2 / 9). Looking down over the obstacles means the row behind a block shows up long before you reach the block. Over a 2.2 m block 10 m ahead you can now see the road from 14 m behind it; before, a 3 m block could hide up to ~85 m.
- **Lower obstacles:** red blocks 3 m → 2.2 m, duck signs now span 1.1-2.3 m (were 1.1-4.0), punch walls 5 m → 2.6 m. All still can't be jumped on foot (jump peak 1.7 m). Kicker walls stay 4.5 m (you fly over them).

## Oncoming traffic you jump onto (hop cars)

Taxi-yellow **hop cars** (`HopCar` / `Convoy` in DevMapBuilder.Maps.cs; `MovingHazard` with **Hoppable** on) are low cars (roof 1.15 m) driving at you at 6-10 m/s. Run into the bumper and your shift is over; jump and you land on the roof and ride it. A **convoy** (1 m between bumpers) sets off together, so its roofs form one moving road; bigger gaps mean jumping roof to roof. Packages hang 2.6 m up over where the cars stop, so only roof riders and jumpers get them. The row analysis treats a hop car's whole drive as a jump (its lane stays open), and the `-ddplay` bot jumps onto them using the closing speed.

| Chunk | Idea | Maps |
|---|---|---|
| Easy_TaxiRank | one taxi per lane, staggered | Main Street, Zero-G |
| Easy_HopCar | blocks either side, taxi down the middle | Main Street, Frostbite |
| Medium_HopConvoy | 3-car convoy in the middle, a magenta car and a van filling the side lanes: ride the roofs | all |
| Medium_ParkAndRide | up a parked car, straight onto an oncoming convoy, side lanes driving at you | Main Street, Zero-G |
| Medium_StraightTraffic | taxis down the middle, hurdles beside (no steering, for the ice) | Main Street, Frostbite |
| Hard_RoofRelay | three 2-car convoys, one per lane, set off together in a staircase: relay across | Main Street, Zero-G |
| Hard_Stampede | six taxis at different speeds in every lane, a parked car to launch from | Main Street, Zero-G |

Every map also has a traffic opener in its intro list (Intro_MainStreetTraffic, Intro_FrostbiteTraffic, Intro_ZeroGTraffic).

## Density (keeping it busy)

- **Reaction spacing** is back down to 0.55 s (0.75 s on Frostbite) now that the higher camera shows what's behind each row.
- **No difficulty phases:** every chunk in a map's pool is equally likely from the first metre (the Easy/Medium/Hard tag is ignored). A chunk can't repeat until 6 others have been placed (`SegmentSpawner.recentCount`). The only thing that ramps is the speed (and the reaction spacing and breather swaps that follow it).
- **Fewer empty chunks:** a breather (no obstacles) is swapped for a real chunk 50% of the time at the start speed, rising with speed to 85% at the top speed (`DifficultyRamp.obstacleDensityBase` / `Cap`).
- **FillGaps** (DevMapBuilder.Patterns.cs) runs on every chunk at build time: any stretch of 14 m or more with nothing in any lane gets a single-lane hurdle or duck sign in the middle, repeated until no long gap is left. It skips breathers, kicker/ramp chunks and the Choice Tunnel, and only uses hurdles in chunks with parked cars, platforms or hop cars (a duck sign could catch you mid-air).

## Sky remap (clear top only)

The "puresky" HDRIs are blurry below the horizon and hazy just above it, which is all the chase camera (looking ~17 deg down) would see. `Tools/prepare_skies.py` now keeps only the clear part: source elevations from CLEAR_FROM (Main Street 8 deg, Frostbite 5, Zero-G 0) up to the zenith are stretched over output -15..90 deg, and mirrored below -15 deg (never in view). Main Street's sun ends up at about 38 deg (was 50; the scene's directional light is at 18). Fog colours follow the new horizon (TrackTheme skyVersion 2).

## Sidewalks

Each side is a 0.35 m textured slab (top at CurbHeight 0.14, as before) on a plain concrete `SidewalkBase` that reaches 3 m below the road, from the road edge out to x 20 (was 13: deep buildings could overhang). The base carries the only sidewalk collider (Ground layer), sized up through the slab so its top is flush with the walking surface. Both stretch with the chunk like the road.

## 20 more chunks per map (DevMapBuilder.More.cs)

`BuildMoreChunks` adds 60 chunks (per map: 6 Easy, 8 Medium, 6 Hard), each registered straight into its map's pool (`MorePools`, merged by `PoolNames` in AssignChunkPools). Same rules as the rest: the open lane moves at most one lane per row, everything (hazard sweeps included) stays in z 4..36, nothing before a kicker wall, no deadly walls in a hop car's lane.

- **Main Street** (`*_MS_*`): Crosswalk, BinDay, PorchHop, TaxiLane, SlowVan, KnockKnock / DoubleParked, PunchAndDuck, TaxiChain, SedanSlalom, RoofRun, WrongWay, TaxiCross, ShopFronts / PunchTraffic, TaxiWave, Gauntlet, ParkingGarage, DoubleDecker, FinalMile.
- **Frostbite** (`*_FB_*`, straight lines): Sledding, SnowmanRow, KickerLine, Drifts, Icicles, BigKicker / IceWallRight, TruckMiddle, FrozenLanes, SlideStack, SnowCars, KickerChain, TaxiGlide, WhiteOut / IceWallTwin, Avalanche, TruckSide, SnowConvoy, Bobsled, BigAirTaxis.
- **Zero-G** (`*_ZG_*`, air time): Craters, PadHop, Satellites, LowOrbit, Bridge, TaxiFloat / ForceFieldLeft, ForceFieldOuter, PadSlalom, AsteroidBelt, Moonbridge, TaxiRelay, Spacewalk, PadStairs / ForceFieldDuo, MeteorShower, StarBridge, CometTrail, Gravity, PadGauntlet.

### Sharp skies

The skybox is now the full 4096 x 2048 EXR drawn directly by **Skybox/Panoramic** (Texture2D, BC6H, no mipmaps, U repeat / V clamp). As a cubemap, Unity resampled it to 1024 px faces, which blurred it. Reflections use `Sky_<Map>_Reflect.exr` (1024 wide), imported as a convolved 256 px cubemap (`TrackTheme.reflectionCubemap`). `prepare_skies.py` also mirrors at -4 deg instead of -15 (so the clear sky is stretched 1.1x instead of 1.28x) and applies a light log-space unsharp mask.

## Roadside props (decoration only)

`Tools/prepare_props.py` (Blender, headless) turns the downloaded models into `Assets/_Game/Art/Props/Prop_*.glb`: strips cameras / lights / floors / the retro bike's display globe, merges, decimates (the bikes came in at 0.5-1.5 M triangles), scales to real size, stands each on its base facing the road, shrinks textures to 512 px.

| Prop | Size | Triangles |
|---|---|---|
| StreetLight (one pole + 20 m of wire) | 6.3 m tall | 6k |
| Tree_A / B / C (split from tree_animate, static) | 3.3-4.8 m tall | 4-5k |
| Grass (tree-pit patch) | 1.6 m | 14k |
| Hydrant | 0.85 m | 3.5k |
| Bench | 1.6 m | 5k |
| RetroBike / Bike / Harley | 1.75 / 1.75 / 2.3 m | 11k / 60k / 15k |

`DevMapBuilder.Props.cs` (`StreetProps`, called from `Houses`) places them on the sidewalks of every chunk: street lights every 20 m (wires join across chunks), a tree + grass between buildings, a hydrant on the curb most chunks, and 1-2 benches / parked bikes per side, all in two non-overlapping bands (curb |x| 5.65, inner |x| 6.45). No colliders, Default layer: pure scenery, never obstacles. Each carries a `StreetProp` marker so the reaction-spacing stretch moves it as one piece. If the importer's axes turn out mirrored, the builder detects it from the street light's wire and turns every prop 180°.
