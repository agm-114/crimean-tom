# Amphibs change notes

## 0.1.8 unreleased

- Added optional flight, sea state, flotation, spray and foam settings.
  Numbered floats inherit common defaults and can vary independently.
  Updated the A-40 example. No migration or new dependency is required.
- Release and offline motion checks passed. Verified default, legacy and
  four-float settings with Sea Power 0.9.3-261116 and flew the two-float
  A-40 through a landing and takeoff in sea state 2.

## 0.1.7 unreleased

- Removed a second bow spray emitter. Water takeoffs rotate smoothly into
  the climb and leave the existing wake to dissipate on the water.
- Release build and offline flight checks passed, including climb rate
  and clearance checks. Existing INIs and dependencies are unchanged.
- Verified the A-40 in sea state 2 on Sea Power 0.9.3-261116. Reviewed
  touchdown and liftoff frames and confirmed return to the waypoint.

## 0.1.6 unreleased

- Fixed the one-frame foam flash at touchdown. Added a forward bow wave
  and optional mirrored tip floats with independent water contact and roll
  support. The A-40 example includes the new settings. No new dependencies.
- Checked the first touchdown frames in game and verified port, starboard
  and level float behaviour with a controlled A-40 bank test.

## 0.1.5 unreleased

- Added a landing flare, planing lift, wave roll, water displacement, spray
  and a speed-dependent foam trail. Added optional A-40 INI settings.
- Release build and offline movement checks passed. Verified touchdown,
  stopping afloat and takeoff with the Workshop A-40 v1.7 in sea state 2
  on Sea Power 0.9.3-261116. No new dependencies.

## 0.1.4 unreleased

- Added opt-in water landing, go-around, heading changes, takeoff and abort
  commands for fixed-wing aircraft with `[Amphibs] Seaplane=True`.
- Existing units and dependencies are unchanged. Verified in Sea Power with
  a test C-130, including go-around, abort, turning and return to flight.

## 0.1.3 unreleased

- Uses the Controls runtime and the Settings and UI namespaces.
- Verification passed for the Release solution build.

## 0.1.2 unreleased

- Builds against the pinned sp-controls checkout and requires Controls & Settings
  0.2.2 or newer. Initialize Git submodules before building.
- Verification passed for the migrated Release solution build.

## 0.1.1 — unreleased

- Uses Controls & Settings 0.2.1 or newer for native controls, the scripted Gameplay
  page, and the live water-effects editor. Existing settings files are retained.
- Declares dependency and startup order for both Anchor Chain and Keel.
