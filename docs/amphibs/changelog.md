# Amphibs change notes

## 0.1.4 unreleased

- Added opt-in water landing, go-around, heading changes, takeoff and abort
  commands for fixed-wing aircraft with `[Amphibs] Seaplane=True`.
- Existing units and dependencies are unchanged. The Release build and
  offline flight-phase checks passed. Live testing is pending.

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
