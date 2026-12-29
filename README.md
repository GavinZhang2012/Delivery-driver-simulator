# Delivery Driver (working title)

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
| Random choice-tunnel placement, Delivery Stars, menus, final art | later |

## Auto-Delivery

There are no coins, Tips markers or item boxes on the road. Deliveries are the only collectible.

`DeliveryDirector` (on the Track object) keeps the road busy:
1. **Packages:** every chunk gets 2-3 brown packages, the first about 40 m into a run. That's roughly one package every 17 m. Running through one gives +10 score.
2. **Houses:** houses line both sides of the whole road, one every 8 m. Most are **red** and want nothing. Each package turns one house 1-3 chunks ahead **purple**, which is its address, so many orders are open at once. Once a house gets its package, it flashes and goes back to red.
3. **Delivering:** pass the house in **any lane** with the package and it's thrown to the porch automatically (the lilac band across the road is the porch zone). The house flashes gold, then white; you get +1 tip and +50 score.
4. **Missed delivery:** missing a package costs 50 score (Miss Penalty; the score never goes below 0). A red banner says so.
5. **Double packages:** about 1 in 4 spots (Double Chance) holds two boxes stacked together. Picking it up gives you both, and they go to one purple house; you throw both as you pass it. Each package of a double is worth **2×** (DeliveryCarrier > Double Multiplier): +20 each on pickup, +100 and 2 tips each on delivery. A double is worth 240 in all, against 120 for two singles. Missing a double costs 2 × 50. The HUD calls it "Next DOUBLE package" and shows the house as "x2", and you carry two stacked boxes.

The HUD's top line shows the next package's lane and distance, and the next house. All of these values are on the DeliveryDirector inspector (Packages Per Chunk, House After Chunks, Miss Penalty and so on).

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

## Stage Tester (Tools > Delivery Runner > Stage Tester)

Also opens from the PlayerController's component menu: right-click > Open Stage Tester.

- **Play Mode:**
  - Switch stage instantly: Dev Map (base moveset), Main Street, Frostbite or Zero-G.
  - Spawn Choice Tunnel Now: lays one about 1 s ahead. The left gate goes to Main Street, middle to Frostbite, right to Zero-G.
  - Lock speed, jump to top speed, or follow the curve.
  - Add or clear test packages.
  - Test Crash / Wipeout, and Restart.
  - Power-ups: Trigger Random Power-Up, one button per power-up (lit while active), Clear Power-Ups, and a live readout of what's running.
- **Edit Mode:** the stage buttons pick which stage the next Play starts on (DevRunManager > Start Theme Index; -1 = Dev Map).
- A checklist reports any missing system (spawner, themes, tunnel prefab) instead of erroring.
- It's editor-only (Editor folder plus `#if UNITY_EDITOR`), so it never ships in the .exe.

## Layout

```
Assets/_Game/
  Scripts/Core     GameInput, ChaseCamera, DevRunManager (maps / restart), MovementModifiers, IPunchable
  Scripts/Player   PlayerController, DeliveryCarrier, PowerUpManager, PowerUpType
  Scripts/Track    TrackSegment, SegmentSpawner, TrackTheme (SO), Obstacle, BreakableBarrier,
                   PackagePickup, DeliveryTarget, DeliveryDirector, MysteryParcel, MysteryParcelDirector, ChoiceTunnel/Gate
  Scripts/UI       GreyboxDebugHud
  Scripts/Dev      DevAutotest (-ddtest), DevPlaythrough (-ddplay)
  Scripts/Editor   DevMapBuilder (generates chunks + scene), DevMapAutoOpen, DevBuild
  Prefabs/DevChunks        9 chunk prefabs (Easy_*, Medium_*, Hard_*)
  ScriptableObjects/Themes the 3 TrackTheme assets
  Scenes/DevMap.unity
```

## Controls

- **A / D** or the arrow keys: change lane
- **Space / W**: jump
- **S / Ctrl**: slide on the ground, or fast-fall in the air
- **E / F / left click**: punch (Main Street only)
- **1 / 2 / 3**: switch map
- **R** or the HUD button: restart

## Rules

- Touching any obstacle ends the run, whether head-on or from the side. Obstacle tops are walkable.
- Punch walls need the Punch ability (`Obstacle.RequiredAbility`). The spawner hides them on maps that don't have it.
- Sliding uses a tiny step offset so the CharacterController can't lift itself into DUCK signs.

## Dev Map colour guide

| Colour | Meaning |
|---|---|
| grey | road (each map gets its own neutral grey) |
| green | ramps and hills |
| blue | raised platforms |
| red | hazards |
| bright red | low barrier: jump |
| light red | DUCK sign: slide |
| dark red | block or truck: dodge |
| orange-red | punch wall |
| brown box | a package |
| two stacked brown boxes | double package (each worth 2×) |
| yellow ? box | Priority Mystery Parcel (random power-up) |
| red house | doesn't need a package (scenery) |
| purple house | waiting for one of your packages; the lilac band across the road is its porch zone |
| orange / cyan / indigo gates | Choice Tunnel to Main Street / Frostbite / Zero-G |

## How the Dev Map is wired

The scene is generated by `Delivery Driver > Build Dev Map`. It's rebuilt automatically when it's missing or when `DevMapBuilder.Version` goes up, and pressing Play always starts it.

Delivery spots on `TrackSegment`: Package Slots (one `PackagePickup` each) and House Slots (`DeliveryTarget`). They're all hidden when a chunk spawns; the DeliveryDirector switches on only the current order's package and house. Packages, houses and gates use trigger colliders on the **Pickup** layer.

| GameObject | Components | Wired to |
|---|---|---|
| `Player` | CharacterController (h 1.8, r 0.4, step 0.35, slope 50), PlayerController | Visual Root = `VisualRoot`; Starting Theme = MainStreet; Ground Mask = Ground + Obstacle; Punch Mask = Obstacle |
| `Player/VisualRoot` | Rigidbody (kinematic), BoxCollider (disabled), box meshes | becomes the flung body on a crash |
| `Main Camera` | Camera (solid colour), ChaseCamera | Player |
| `Track (SegmentSpawner)` | SegmentSpawner | Player, View Camera = Main Camera, Segment Prefabs = the 9 DevChunks, Start Segment = Easy_OpenRoad |
| `DevRun` | DevRunManager, GreyboxDebugHud | Player, Spawner, Camera, Themes = the 3 theme assets |

Layers: 8 Ground, 9 Obstacle, 10 Player, 11 Pickup.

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
- The debug HUD uses OnGUI. The real HUD will be uGUI or UI Toolkit.
