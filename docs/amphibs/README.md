# Amphibs

## 0.1.8 unreleased

- Aircraft can override the landing, takeoff, flotation and wake settings
  independently. Each float can have its own position, buoyancy and effects.
  Existing flat INIs and mirrored tip floats still work. No new dependencies.
- See the [seaplane settings reference](seaplanes.md) and
  [A-40 example](wp_a40_water.ini).
- Checked the minimal and legacy INIs, four numbered floats and sea-state
  limits with the game reader. The Workshop A-40 v1.7 landed, stopped and
  returned to its waypoint after takeoff in sea state 2.

## 0.1.7 unreleased

- Removed the duplicate hull bow spray. The bow and stern spray taper as
  the aircraft rotates. Foam already on the water dissipates after liftoff.
- Water takeoffs build up to the configured climb rate over 1.5 seconds.
  No new dependencies or INI changes are required.

## 0.1.6 unreleased

- Fixed an oversized foam patch on the first frame of touchdown. Added a
  forward bow wave and optional paired tip floats. No new dependencies.
- Verified the touchdown frames on the A-40 v1.7 in Sea Power 0.9.3-261116.
  In a controlled bank test, only the immersed float generated a trail.
  Both floats cleared the surface when the aircraft levelled.

## 0.1.5 unreleased

- Seaplanes flare before touchdown, rise as they accelerate on the water
  and roll with the waves while afloat. Spray and foam fade as speed falls.
- Added an optional [Beriev A-40 example](wp_a40_water.ini). No new dependencies.
- Verified a landing, full stop and takeoff in sea state 2 with the Workshop
  A-40 v1.7, Controls 0.4.0 and Sea Power 0.9.3-261116. Rough seas and
  restoring a save on the water still need testing.

## 0.1.4 unreleased

- Flying boats and floatplanes can opt into water landings and takeoffs.
  No stock aircraft change by default. See [Seaplanes](#seaplanes).
- Verified landing, go-around, turns, abort and takeoff with a temporary C-130 override.

## 0.1.3 unreleased

- Uses the renamed `Controls`, `Settings`, and `UI` projects and namespaces.
- Requires Controls & Settings 0.3.0 or newer.


## 0.1.2 unreleased

- Builds shared UI from the pinned `SEARATS/sp-controls` submodule.
- Initialize dependencies with `git submodule update --init --recursive`
  before building this checkout.
- Verification passed for the migrated Release solution build.
- Requires Controls & Settings 0.2.2 or newer at runtime.

Independent AnchorChain mod for Sea Power `0.9.3-261116`.
Version 0.1.8 (unreleased) requires [Controls & Settings](../../external/sp-controls/src/Controls/README.md)
for its native controls and scripted settings page; existing settings files remain valid.
The files in `src/Amphibs/unit_extensions/` use Sea Power's `#!extend` directive
to define swimming behavior for seven stock ground units. In Gameplay → Amphibs,
uncheck **Use mod defaults** to edit the two independent checkboxes under Default units.

- **Extend existing units** is on by default. The seven stock units gain swimming behavior in existing missions.
- **Create variants** is off by default. Enable it to add separate `amphibs_` units and load missions that reference those IDs.

Apply your changes and restart Sea Power. Both forms use the same per-vehicle tuning.
To enable swimming on another mobile ground unit, extend its definition with
an `[Amphibs]` section containing `WaterSpeedKnots` and `LengthMeters`.
See [the ground-unit survey](ground-unit-survey.md) for eligibility and sources.

[Workshop listing](https://steamcommunity.com/sharedfiles/filedetails/?id=3817593811).
Use the [Crimean Tom release script](../crimean-tom/workshop-bundle.md) to update
the standalone listing and the bundle together.
The [playground](scenarios/amphibs-playground.ini) starts two Tarawas near the
beach and all seven vehicles on parallel routes ashore in sea state 3. Load it
with `seapower-cli load-scenario` to inspect swimming speeds, flotation and wakes,
launch AAV7s through Boat Ops or issue your own orders.

## Seaplanes

Add this section to a fixed-wing aircraft INI or to a separate mod's
`#!extend aircraft/<unit>.ini` file. Only `Seaplane=True` is required.

```ini
[Amphibs]
Seaplane=True
```

The [settings reference](seaplanes.md) lists all optional overrides. Tune
`WaterlineOffsetMeters` so the hull or floats sit at the waterline.
Optional `TouchdownSpeedKnots`
and `LiftoffSpeedKnots` default to 1.15 and 1.25 times the aircraft's stall
speed. Speeds below stall or above 350 knots fall back to those defaults.
The minimum reference stall speed is 10 knots.

`WaterHullLengthMeters` sets the water-contact length for the wake and wave
sampling. It defaults to 55% of the aircraft length. `WaterWakeScale` defaults
to 1. Set it to 0 to disable the spray, foam and displacement effects.
At rest, the hull disturbs the surface without producing a trailing wake.

`WaterBowMeters` measures the forward water contact from the aircraft origin
at rest. It defaults to half the water hull length. Set it to zero to disable
the bow wave. The spray moves aft as the nose rises.

### Floats

Use one numbered section per modelled float. Each position marks the bottom
contact point in metres from the aircraft origin, ordered right, up, forward.
Numbers can have gaps. No count is needed. For example, the A-40 v1.7 uses

```ini
[AmphibsFloatDefaults]
LengthMeters=5.3

[AmphibsFloat1]
PositionMeters=-20.62,-0.75,-4.4

[AmphibsFloat2]
PositionMeters=20.62,-0.75,-4.4
```

The older `TipFloatMeters` and `TipFloatLengthMeters` pair under `[Amphibs]`
still mirrors a single starboard point when there are no numbered sections.
Neither form creates meshes.

Each float samples the waves separately during water operations. Immersion
supports the hull, corrects pitch and roll, and produces spray
and a short foam trail at speed. A float clear of the waves stays dry.
Setting `WaterWakeScale=0` keeps the roll correction active.

For the [Beriev A-40 Albatros](https://steamcommunity.com/sharedfiles/filedetails/?id=3862974142),
copy [wp_a40_water.ini](wp_a40_water.ini) into a local mod's `unit_extensions`
folder and enable that mod alongside the aircraft and Amphibs. Leave the
Workshop aircraft files intact. The example targets the version 1.7 model
with its origin 2.9 m above the keel.

### Flying the aircraft

1. Select a player-controlled aircraft flying independently. Line up over
   open water and descend below the configured approach height.
2. Open **Unit Status → Seaplane → Land on Water**. The aircraft holds its
   heading, descends, then slows to a stop. **Go Around** cancels the descent.
3. While afloat, turn to choose a departure heading (15° steps by default). Select
   **Take Off** to accelerate or **Abort Takeoff** to stop before liftoff.
   Normal flight resumes at the handoff height (30 m by default).

The draft checks terrain along the current heading every 50 m and rejects
runs over 30 km. Check for vessels and other obstacles yourself. Turns pivot
in place. The aircraft follows wave height while stopped. Taxi routes,
automatic AI water operations and float or landing gear animations are outside
this first version. The simulation still treats the unit as an aircraft.

Tactical saves made during the water run or while afloat request a stationary
restart on the water. Approach and climb revert to normal flight on reload.
Verify these transitions in game before using the draft in a campaign.

## Water movement

Amphibious units follow native ground orders and cap swimming speed at
`WaterSpeedKnots`. Firing afloat is blocked unless `WeaponsAfloat=True`.

`WaterlineOffsetMeters` sets the model origin relative to sea level. Negative
values lower the hull, limited by seabed height in shallow water. `WakeScale`
in `[WakeCoefficients]` scales bow-wave and propwash effects for all units.
Set it to zero to disable those effects.
Effects originate near the bow and stern using `LengthMeters` and remain at
sea level independently of the hull offset. Emission stops on land, at rest or
when destroyed. These are visual wakes, not wake-homing torpedo targets.

The AAV7 and SA-8 passed an initial in-game water-waypoint check at 7 and 4.3 knots.
Waterline offsets are initial tuning, not measured drafts. Flotation samples native
Ceto ocean waves at the bow, stern, port and starboard edges of the measured hull.
It smooths heave, pitch and roll, with a 25-degree tilt limit. Wave queries ignore
wake overlays to avoid feedback. Spray emitters follow the local wave height.
This is kinematic wave following, not the ship compartment-force model: land
steering remains active, and flooding, capsizing and hydrodynamic thrust are not
simulated. Pausing freezes the smoothed pose. Shoreline transitions, save/load and
combat need further checks. `WaterRole`, dimensions other than length, mass and
propulsion are reference data; no sea-state restriction is enforced yet.
Boat Ops can carry and launch the amphibious AAV7 through its ground-unit loader.
Its default Tarawa complement includes four AAV7s, each occupying 2 SUs.

## Amphibs settings

Open **Options → Gameplay → Amphibs** to see the swimming and water-effect
settings. **Use mod defaults** starts checked and follows the settings shipped
with each update. Uncheck it to edit the settings, then select **Accept**.
Custom settings are saved to `CrimeanTom/Settings/Amphibs.ini` under the game's
local data directory. A previous `water-effects.ini` seeds the custom values
the first time you unlock the page.

Enable **Show live water-effects panel** in custom mode to tune effects while
looking at a selected amphibious vehicle.
Bow position defaults to `1`, with a `0.5` to `2` slider range.
Bow position uses the box half-length: `1` is the bow edge, and `1.4` is 20%
of the full hull length beyond it. Other longitudinal coefficients use full length.
Surface, hull and stern foam default to disabled; spray, displacement and ripples remain enabled.
Switch to another unit and back to reopen a closed panel. Wake coefficients update
all spawned amphibious vehicles immediately, including while paused. The Vehicle
box group changes only the selected vehicle type's width, height and length
correction multipliers and waterline offset. Unity's vertical axis is Y.

The mod measures the assembled, undamaged main hull mesh in vehicle-local space
before creating effects. It excludes resource-container layouts, spare meshes,
LODs and mounted equipment.
Width controls foam size and expansion; length controls forward offsets, trail
spacing and momentum; height controls vertical offsets and wave displacement.
Particle scale is proportional to box width relative to a three-metre reference.
Box corrections allow hull-specific tuning. Catalogue dimensions are a logged
fallback when no hull mesh is found.

Separate checkboxes enable displacement, normal-map ripples, surface foam,
hull foam, stern foam, bow spray and propwash. Disable layers to inspect one
effect without losing its values. The native Ceto overlay supplies surface
height, normals and foam; native foam trails leave a fading wake. Spray keeps
uniform scale and uses an adjustable velocity multiplier.

Each effect's sliders sit below its enable checkbox and are disabled with it.
Effects stay on the vehicle centreline; lateral offsets are not configurable.
Old lateral-offset overrides are ignored. Hull and stern foam have independent
forward and vertical offsets, size, lifetime, spacing, expansion,
momentum, spin, jitter and opacity. Bow spray and propwash have separate offsets,
size and velocity controls. General settings control the speed range over which
effects reach full strength, relative to each vehicle's swimming speed. Geometry
sliders are box-relative coefficients; lifetime remains seconds and spin degrees/s.
Ceto's minimum trail spacing is about 6.72 metres.
Foam opacity scales with swimming speed, as it does for vanilla ships.

The panel exposes numeric tuning, not every vanilla asset option: particle
prefabs and overlay textures remain fixed, and cavitation is not implemented.

The live panel's **Save** writes to the same local Amphibs file as the Gameplay
page. **Revert** restores the values from when the panel opened or last saved.

## Build and icon

```powershell
./scripts/create-mod-icons.ps1 -Mod amphibs
dotnet build src/Amphibs/Amphibs.csproj
```

Builds deploy by default to `Sea Power_Data/StreamingAssets/Amphibs`. Close the
game first, or pass `-p:DeployToGame=false` for a compile-only build. Enable the
mod in the game's mod manager and restart to load it.

The icon script downloads the supplied U.S. Navy AAV photograph, verifies its
hash, crops it and adds the Amphibs title using the existing Workshop icon style.
Source and credit are recorded in `scripts/mod-icons.sources.json`.
