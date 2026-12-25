# Seaplane INI settings

Add the following to a fixed-wing aircraft INI or a local mod's
`#!extend aircraft/<unit>.ini` file to enable the Seaplane tab in Unit Status.

```ini
[Amphibs]
Seaplane=True
```

All other entries are optional. The [A-40 example](wp_a40_water.ini) includes
an aircraft-specific waterline, two floats and separate spray sources.
The game still needs a model with the desired hull or floats.

## Choosing overrides

The most specific section wins. A missing or invalid numeric value uses the
inherited value. For example, this aircraft can take off in sea state 4 but
requires sea state 2 or lower to land.

```ini
[Amphibs]
Seaplane=True
MaxSeaState=4
MaxLandingSeaState=2
```

- Put a shared value in `[Amphibs]`. The flotation, bow and stern
  sections can each override that value by using the same key.
- A numbered float inherits from `[AmphibsFloatDefaults]`, then `[Amphibs]`.
  Specify its own `PositionMeters` in the numbered section.
- Vectors use metres in local right, up, forward order. Port, down and aft
  are negative. Pitch settings use positive degrees for nose up.
- `MaxSeaState` accepts integers 0–12 and defaults to 12. The current sea
  state is checked when starting a landing or takeoff. Above the limit the
  tab explains why the command is unavailable. Go-around, turning and abort
  remain available in their normal phases.

## Flight settings in `[Amphibs]`

Put landing and takeoff settings together in the main section. For example,
the A-40 uses the same magnitude for acceleration and braking.

```ini
[Amphibs]
Seaplane=True
MaxSeaState=4
WaterAccelerationMps2=3.5
WaterDecelerationMps2=3.5
```

The speed defaults use the aircraft's configured stall speed, with a 10-knot
minimum. Explicit speeds must be between that reference and 350 knots.
Amphibs includes flare and rotation time in its open-water distance check.

| Key | Default | Meaning |
|---|---|---|
| MaxSeaState | 12 | Maximum sea state for starting either an approach or a takeoff |
| MaxLandingSeaState | MaxSeaState | Override for starting a landing, 0–12 |
| MaxTakeoffSeaState | MaxSeaState | Override for starting a takeoff, 0–12 |
| WaterAccelerationMps2 | 2 | Acceleration on the water or when below approach speed, 0.25–10 |
| WaterDecelerationMps2 | 2 | Braking during approach, runout and aborted takeoff, 0.25–10 |
| MaxApproachHeightMeters | 300 | Maximum height above the floating pose, 10–1000 |
| TouchdownSpeedKnots | 1.15 × stall | Target speed at water contact |
| DescentRateMps | 3 | Maximum sink rate, 0.5–10 |
| ApproachPitchDegrees | 0 | Pitch before the flare, −20 to 20 |
| TouchdownPitchDegrees | 4 | Pitch at contact, −10 to 25. Decreases as the aircraft stops |
| FlareHeightMeters | 7 | Height where the nose starts to rise, 0.1–100 |
| FlareSeconds | 3 | Time to reduce sink rate to zero, 0–30. Zero keeps a constant descent rate |
| LiftoffSpeedKnots | 1.25 × stall | Speed required to leave the water |
| PlaningPitchDegrees | 4 | Pitch target before rotation, scaled by speed, −10 to 25 |
| RotationStartFraction | 0.87 | Fraction of liftoff speed where rotation starts, 0–0.99 |
| LiftoffPitchDegrees | 6 | Pitch target at liftoff, −10 to 30 |
| RotationSeconds | 1.5 | Time to build up to the climb rate after liftoff, 0–30. Zero applies it immediately |
| ClimbRateMps | 5 | Vertical speed after rotation, 1–20 |
| ClimbPitchDegrees | automatic | Derived from climb rate and liftoff speed. Override with 0–45 |
| HandoffHeightMeters | 30 | Height above the floating pose for returning to normal flight, 10–1000 |

## [AmphibsFlotation]

Set the waterline first. The offset measures the model origin above the
surface at rest. The hull length is the part touching the water. Below,
**L** means this water-contact length in metres.

| Key | Default | Meaning |
|---|---|---|
| WaterlineOffsetMeters | 1 | Height of origin at rest, −5 to 15 |
| WaterHullLengthMeters | 55% of aircraft length, limited to 3–60 | Override with 2–100 |
| PlaningLiftMeters | 0.024 × L, up to 0.6 | Extra height at liftoff speed, 0–10 |
| WaveSampleSpanMeters | 0.5 × L | Distance between port and starboard samples, 0.1–200 |
| WaveResponsePerSecond | 3 | Larger values follow wave changes faster, 0–100 |
| WaveHeightMultiplier | 1 | Vertical wave movement of the hull, 0–5 |
| WaveBlendHeightMeters | 8 | Height at which wave motion and planing lift fade out, 0.1–100 |
| MaxRollDegrees | 5 | Maximum wave roll, 0–45 |
| MaxFloatRollDegrees | 4 | Additional roll correction from floats, 0–30 |
| MaxFloatPitchDegrees | 2 | Pitch correction from floats, 0–30 |
| MaxFloatLiftMeters | 0.5 | Additional rise from immersed floats, 0–10 |
| PitchRateDegreesPerSecond | 3 | Pitch adjustment rate, 0.1–90 |
| BankRateDegreesPerSecond | 20 | Rate of levelling the wings, 0.1–180 |
| TurnStepDegrees | 15 | Heading change per port or starboard command at rest, 1–180 |
| WaterWakeScale | 1 | Overall effect scale, 0–3. Zero disables all water effects while preserving float support |
| DisplacementMeters | 0.25 | Peak hull displacement before overall scaling, 0–5 |

## Floats

Each `[AmphibsFloatN]` defines a bottom contact point and optionally a
mirrored partner. Use any positive integer suffix. Gaps are allowed and
there is no count field. This example has a forward centre float and two
aft floats. The aft pair overrides the shared length.

```ini
[AmphibsFloatDefaults]
LengthMeters=3
Buoyancy=0.6
SprayScale=0.9

[AmphibsFloat1]
PositionMeters=0,-1.2,4
Buoyancy=0.8
SprayScale=0.5

[AmphibsFloat3]
PositionMeters=-3,-1.2,-2
MirrorAxis=X
LengthMeters=4
```

`MirrorAxis` flips one local coordinate about the model origin. Use `X`
for port and starboard, `Y` for up and down or `Z` for forward and aft.
The second float uses the same length, buoyancy and effects, with spray
and foam offsets reflected along that axis. Each float samples the water
independently. A zero coordinate on the selected axis produces one float.

Use separate sections without mirroring if the floats differ. Set
`MirrorAxis=None` to override a mirror axis in `[AmphibsFloatDefaults]`.

| Key | Default | Meaning |
|---|---|---|
| Enabled | True | False skips the float entirely |
| PositionMeters | required | Bottom point relative to model origin. An invalid or missing point is skipped |
| MirrorAxis | None | X, Y, Z or None, case-insensitive. An unknown value keeps only the original float |
| LengthMeters | 0.2 × L, minimum 0.5 | Length of each float for support and effects, 0.5–50 |
| Buoyancy | 0.7 | Support strength, 0–5. Zero allows effects without support |
| FullImmersionMeters | 0.1 | Depth where the float produces full effects, 0.01–5 |

Each immersed point contributes lift and pitch or roll correction according
to its position. The highest lift contribution is used. Pitch and roll
contributions add up to the configured limits. These are simplified
corrections to the hull pose. The native game still treats the unit as an aircraft.

Omit the numbered sections for a hull without floats.

## Spray and foam

Use `[AmphibsBowWave]`, `[AmphibsSternWake]`, `[AmphibsFloatDefaults]`
or a numbered float. The bow contact is measured from the aircraft origin
along its heading. `WaterBowMeters` defaults to 0.5 × L and accepts 0–100.
Zero disables the bow source. `BowRetreatFraction` sets the fraction of
that distance lost at liftoff speed, from 0 to 1, default 0.48.

The offsets below are relative to the moving bow contact, the aircraft
origin projected to the water for the stern, or the individual float contact.
**F** means the length of that float. Listed widths precede overall scaling.

| Key | Default | Meaning |
|---|---|---|
| EffectsEnabled | True | False disables this source while keeping physical support |
| SprayPrefab | bow and floats use `ships/particles/bowwave_v_small`, stern uses `ships/particles/propwash_v_small` | Full Sea Power particle resource name. Missing custom resources fall back to the default |
| SprayOffsetMeters | 0,0,0 except stern 0,0,−0.38 × L | Local spray offset |
| SprayScale | 0.85 hull, 1.15 floats | Size multiplier, 0–10. Zero disables spray |
| SpraySpeedMultiplier | 0.75 | Particle velocity multiplier, 0–10 |
| SprayOpacity | 0.9 bow, 0.65 stern, 1 floats | Running spray strength, 0–1. Zero disables spray |
| SplashSeconds | 1.6 | Extra touchdown spray duration, 0–30 |
| FoamOffsetMeters | 0,0,0 except stern 0,0,−0.3 × L | Local foam offset |
| FoamWidthMeters | 0.644 × L bow, 0.98 × L stern, 0.5 × F floats | Width at speed, 0–200. Zero disables the foam footprint. The engine has a minimum trail size of about 6.7 m |
| FoamOpacity | 1 | Foam strength, 0–2. Zero disables foam |
| FoamLifetimeSeconds | 0 bow, 9 stern, 4 floats | Trail lifetime, 0–120. Zero disables the trail but keeps contact ripples |
| FoamExpansionMps | 0.06 × L or F | Trail expansion rate, 0–20 |
| RippleStrength | 2 | Surface normal strength, 0–10. The stern setting controls hull ripples |
