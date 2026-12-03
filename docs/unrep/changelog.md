# UNREP change notes

## 0.2.1 unreleased

- Sacramento and Spruance now get their hose stations through separate `_unrep_rigging.ini` vessel extensions. Supply settings stay in `_unrep.ini`. Move any custom station settings from the old UNREP `ships` folder into an extension for the corresponding vessel.
- Queued fuel orders now connect the hose using the fittings on both ships. Aligned receivers can join directly from the assigned side.
- Verified in Sea Power with ordinary Sacramento-to-Spruance fuel orders. The hose connected and fuel reached the receiver in all three tests, including approaches from astern on both sides.

## 0.2.0 unreleased

- Includes animated fuel hoses, ship fittings and three rigging scenarios. Disable the old standalone rigging demo when upgrading. Sacramento can connect to Spruance on either side. Fuel starts flowing once the hose connects.
- On breakaway the receiving end drops into the water. The loose hose follows waves, trails under water drag and slides against the ships as the supplier hauls it in. The default recovery speed is 1.5 m/s.
- Targets Sea Power `0.9.3-261116`. Requires Controls & Settings 0.3.0 or newer.

## 0.1.3 unreleased

- Uses the Controls runtime and the Settings and UI namespaces.
- Verification passed for the Release solution build.

## 0.1.2 unreleased

- Builds against the pinned sp-controls checkout and requires Controls & Settings
  0.2.2 or newer. Initialize Git submodules before building.
- Verification passed for the migrated Release solution build.

## 0.1.1 — unreleased

- Uses Controls & Settings 0.2.1 or newer for native controls and the scripted
  Gameplay page. Existing settings files are retained.
- Declares dependency and startup order for both Anchor Chain and Keel.
