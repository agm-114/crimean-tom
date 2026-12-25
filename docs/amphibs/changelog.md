# Amphibs change notes

## 0.1.9 unreleased

- Add `Seaplane=True` under `[Amphibs]` to enable water landings, go-arounds,
  turns afloat, takeoffs and aborts on a fixed-wing aircraft. Stock aircraft
  remain unchanged. No migration or additional dependencies are required.
- Set acceleration, braking and sea-state limits in the same section.
  Tune flotation, bow spray and stern wake independently. Numbered floats
  support individual lengths and optional mirroring along X, Y or Z.
- Release build and offline flight and settings checks passed, including
  all three mirror axes and the A-40 example. Earlier builds flew the
  Workshop A-40 v1.7 in sea state 2 on Sea Power 0.9.3-261116. Verified
  touchdown, independent wingtip contact, stopping, takeoff and return to
  the waypoint. A C-130 test covered go-around, turning and abort.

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
