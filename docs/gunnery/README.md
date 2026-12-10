# Gunnery

## 0.2.4 (unreleased)

Regenerate the Workshop thumbnail with `./scripts/create-mod-icons.ps1 -Mod gunnery`. The script checks the source hash, crops Hugh Llewelyn’s photograph and adds the Gunnery title. The thumbnail shares the photograph’s license. [Original photograph](https://commons.wikimedia.org/wiki/File:OTO_Melara_guns_of_Bundesmarine_Type_148_Tiger_Class_-_P6154,_P6155,_P6156,_P6157.jpg) · [CC BY-SA 2.0](https://creativecommons.org/licenses/by-sa/2.0/)

## 0.2.3 (unreleased)

Add the [illumination sections](../../examples/gunnery/illumination-sections.ini) to a projectile in your own mod. A single circular zone needs just two settings.

```ini
[GunneryIllumination]
Enabled=True
RadiiMeters=800
```

For an illumination round the gun slews to its highest permitted elevation, or its fixed angle on a fixed-angle mount. The shell keeps its normal model and trail on a visual arc whose peak is over the predicted aim point. Gunnery takes the peak height from the game projectile at launch and releases the flare at the shell position. Sea Power supplies target lead, dispersion and flight time. An optional `DeploymentHeightMeters` caps the release height above the aim point. An optional `FlightSeconds` changes arrival time and adjusts the lead accordingly.

The shell ends without an impact explosion. The flare uses the shell mesh and material by default. Set `MeshRoot` and `Mesh` to a game resource root and mesh name, `Material` to a material resource path and `MeshScale` to a positive scale.

`DurationSeconds=-1` keeps the flare active for the mission. A positive duration expires in simulation seconds. `DownwardDriftMps` defaults to 1 and stops at the original aim-point elevation. Set it to 0 for a stationary flare. The point light defaults to white, with `LightColor=1,1,1`, `LightIntensity=1` and `LightRangeMeters=800`. Each RGB channel takes a value from 0 to 1.

### Illumination zones

Put shared settings in `[GunneryIllumination]`. Each numbered zone inherits the main shape, dimensions, intensity and ID speed. A key in the zone overrides that key for that zone alone. The main section also creates its own zone when it defines a usable shape and radius. Set `MainZoneEnabled=False` to use its values only as defaults. `ZoneCount` counts additional zones. To keep only the main zone, use `ZoneCount=0`. For a purely visual flare with geometry defined, set both `MainZoneEnabled=False` and `ZoneCount=0`. Existing shells that used the main section only for inheritance can add `MainZoneEnabled=False` to preserve that behavior.

A circle measures horizontal distance from the flare's ground projection. A sphere measures 3D distance from the flare. A cylinder measures horizontal distance within `HeightMeters` below the flare. All three shapes use the same radial bands.

Use `RadiiMeters`, `Intensities` and `VisualIDSpeedMultipliers` for a profile of any length. Radii are meters in increasing order. Inside the first radius the zone holds its first values. Between radii it interpolates both stats. Beyond the last radius the zone ends. Supply one stat value to hold it constant across all radii, or one per radius. Both stats default to 1 when omitted from the zone and its parent. Numbered zones inherit lists independently. An invalid list skips that zone and logs the reason.

The older radius-band keys also work.

| Distance from the center | Intensity and visual ID speed |
| --- | --- |
| Through `RadiusMeters` | Hold `Intensity` and `VisualIDSpeedMultiplier`. |
| From `RadiusMeters` to `EdgeRadiusMeters` | Interpolate both values linearly toward `EdgeIntensity` and `EdgeVisualIDSpeedMultiplier`. |
| From `EdgeRadiusMeters` through `OuterRadiusMeters` | Hold both edge values. |
| Beyond `OuterRadiusMeters` | The zone contributes nothing. |

Each omitted edge stat uses its corresponding core stat after inheritance. An omitted edge radius uses the core radius, so a separately defined outer band switches to the edge stats immediately outside the core. An omitted outer radius ends the zone at the edge. Radii must be in nondecreasing order. A cylinder defaults to an 800 m radius and height. A circle or sphere requires a radius locally or on its parent.

Intensity runs from 0 to 1, where 1 gives full daylight visual range under the current weather. ID speed accepts fractional multipliers from 1 to 32. Sea Power identifies on eligible scans, so a 1.5× multiplier schedules three scan opportunities across two native cycles. In overlaps, the strongest local intensity wins. Ties use the higher local ID speed.

In the example, the main circle gives intensity 1 through 400 m. Zone 1 specifies three radii and extends to 1,000 m. Just beyond 400 m the main circle ends, so the effective intensity steps down to just under 0.8. At 600 m its intensity is 0.5 and its ID speed is 1.5×. From 800 through 1,000 m its intensity is 0.2 and its ID speed is 1×.

For existing shells, an edge-only radius keeps the old gradient from the center. A lone `RadiusMeters` now defines a uniform core. To migrate an older center-to-edge gradient written with `RadiusMeters`, rename that key to `EdgeRadiusMeters`.

Sea Power 0.9.3-261116 deployed the 0.2.3 list example with four zones in the local midnight mission. Parser and sampling checks covered inheritance, disabling the main zone, interpolation, constant values, and the cutoff beyond the last radius.

The 0.2.2 Release build passed. Sea Power 0.9.3-261116 deployed the three-zone test flare in the local midnight scenario. Separate boundary checks exercised the example, omitted bands, inheritance, fractional scan scheduling and legacy edge-only gradients.

Keel 0.9.0 loaded Gunnery 0.2.1 on Sea Power 0.9.3-261116. In the midnight moving-target scenario, the uncapped shot released at 36,566.6 meters above the aim point. With a 300-meter ceiling the game reported 300.0 meters and white light when RGB was omitted. Both shots loaded all three zones. A separate parser check verified inherited and overridden ID multipliers. Visual ID timing and lead error have not been measured.

## 0.1.1 (unreleased)

Gunnery loads through AnchorChain. Loading it alone has no gameplay effect.

Call `Gunnery.Flares.TrySpawn(vessel)` on the game thread to spawn one distress flare. It returns true when Sea Power spawns the effect. The vessel's INI supplies the effect and its local spawn position. This example comes from the stock single-person life raft:

```ini
[Particles]
DistressFlareEffect=effects/ships/emitters/distress_flare
DistressFlareEffectPosition=0,0.007,0
```

The Release build passed against the installed Sea Power assemblies. In-game verification is pending.

## Demo videos

Install the local demo with `examples/gunnery/Install-StarshellDemo.ps1` and load its midnight mission through `seapower-cli`. Frame the range vessel and run `./examples/gunnery/Record-StarshellDemo.ps1 -Clip midnight` before the flare appears. Choose `-Clip demo` for a 32-second cut. The recorder requires a Windows FFmpeg build with gdigrab and libx264. To encode an existing capture, pass `-InputVideo recording.mkv -StartSeconds 90` and adjust the start time to the shot. Use `-OutputDirectory` to keep another take. The clips stay local.
