# Deck Tweaks change notes

## 0.1.26 unreleased

- On carriers with `DeckTweaksClearance=True`, taxiing aircraft reserve their route and destination before moving. Other aircraft can use cleared legs as the first aircraft moves on. Checks include turns, parked aircraft and deck edges marked as obstructions.
- The Operations table reserves room for the destination dropdown. Each staged group stays on one row, with counts for aircraft on an elevator, in transit and in position.
- A parked aircraft can move to a free launch point so an aircraft on the lift can take its stand. Turn off staging on launch points to keep pads clear.
- Helicopter clearance checks account for fence and rotor height. Rotors keep their full traffic footprint until folding finishes. A helicopter can back onto a pad when turning forward would hit an obstruction.
- The deck layout shows taxi routes and available parking paths. Select a pad, elevator or stand to change its availability for the mission. Elevators also have an idle pose setting.
- On Kaga, five F-35Bs staged, launched from pads 4 and 5 and returned to the hangar. Three SH-60Ks also completed a staging, launch and recovery cycle. A stock Nimitz held and recovered an A-7E using its native deck logic.

## 0.1.25 unreleased

- Set `ElevatorParkingBus` in a parking zone to join its elevator to the parking guides. List the guides from the lift outward, alternating guide and transition names. A returning aircraft follows them back to the elevator boarding waypoint.

## 0.1.24 unreleased

- Parking clearance checks cover a straight taxi leg in one footprint test per obstacle. Turns near traffic still use the aircraft’s changing heading.

## 0.1.23 unreleased

- A carrier with recovery parking enabled can set `ParkingCenterlineStart` and `ParkingCenterlineEnd` in `[FlightDeck]`. Parking routes join this deck-local line with rounded corners and follow it toward the destination.

## 0.1.22 unreleased

- Numbered parking boxes can omit `NumberOfParkingSpots`. Changing a box count redistributes its stands evenly. Set `ParkingBoxNHeading` to keep a row facing the same direction when other rows change size.

## 0.1.21 unreleased

- A parking preset can divide several rectangles into rows. Set `NumberOfParkingBoxes` and give each box a start, end and count, for example `ParkingBox1Start`, `ParkingBox1End` and `ParkingBox1Spots`. Stands are numbered in box order. Set `ConnectedTaxiPaths` and `Via` once for the preset or override them per stand.

## 0.1.20 unreleased

- The deck board shows aircraft heading with top-down fighter and helicopter icons. Parked helicopters with folding rotors have a narrower silhouette.

## 0.1.19 unreleased

- Ready groups keep their size controls until the first aircraft moves onto the deck. Aircraft staged together share one Flight Operations row and order menu.
- The squadron column omits the aircraft type. The table background matches the disabled minus button.
- Open **Unit Status â†’ Flight Deck â†’ Deck layout** for a live deck plan. Switch to helicopter or aircraft packing to see compatible stands and toggle clearance outlines.
- Helicopters with a rotor-fold animation use their folded footprint for parking. Landing and taxi checks use the operating footprint.
- Carriers with parking enabled can define stand exits for a specific launch point and parking heading. A parked aircraft waits for its lane or an authored shortcut to clear.
- Tested on Kaga with two F-35Bs staged as one group and an SH-60K parked forward. Both fighters departed from the rolling launch point, with the second waiting for the first to clear.

## 0.1.18 unreleased

- The Flight Operations table uses a neutral grey just below the stock table brightness.

## 0.1.17 unreleased

- Flight Operations uses a dark grey table with lighter grey loadout and order dropdowns.

## 0.1.16 unreleased

- Flight Deck uses a free compatible launch point when parking stands fill. Stock carriers hold aircraft at launch points. Departing aircraft join the outbound taxi route from their stand.
- Select **Storage** in the order dropdown to return aircraft to the hangar. During unloading, choose another order to resume preparation. The Flight Operations table uses a darker background.
- Launch and Ready keep the assigned aircraft count up to the number still available.
- Tested in Sea Power 0.9.3-261116 with Kaga and Nimitz. Two F-35Bs parked on Kaga, a third held at LaunchPoint4, and a parked F-35B departed via LaunchPoint5. An A-7E held at Nimitz's LaunchPoint1. Checked Storage, cancelling unloading, refitting a ready aircraft to Ferry, and keeping an assigned count of two after launch.

## 0.1.15 unreleased

- The carrier Flight Operations dropdown offers **Launch**, **Preparation** and **Flight Deck**. Flight Deck sends ready aircraft to a compatible parking stand on carriers with recovery parking enabled, or to a launch point on stock carriers. Choose **Launch** on the aircraft's row when it can depart.
- You can change the loadout of aircraft still waiting to spawn, including the remaining members of a batch. They keep their preparation progress and selected order.
- Built in Release against the installed game assemblies. In-game testing is pending.

## 0.1.14 unreleased

- Parking zones can set `ParkingAllowedAircraft` to a comma-separated list of aircraft INI IDs. The entry `Helicopter` admits any helicopter. The rule applies to every parking preset in the zone. Omit it to admit any aircraft that fits.

## 0.1.13 unreleased

- An opted-in parking zone can set `ParkingBoxStart` and `ParkingBoxEnd` to opposite deck-local X,Y,Z corners at the same height. `NumberOfParkingSpots` divides the rectangle evenly along its longest side. Set `ParkingBoxAxis=X` or `Z` to choose the direction. Spot 1 starts at the first corner's end of the row.
- Presets inherit the zone's box unless they supply their own box or explicit `ParkingSpotN` positions. Numbered taxi connections, detours and headings work in either layout. A guide can extend past a zone edge. The stand center must be inside the zone and the parked aircraft must clear its edges and setbacks.
- Kaga uses boxes at the stern and port bow. The starboard bow keeps individually placed stands. Checked all six layouts offline and built the mod in Release.

## 0.1.12 unreleased

- Numbered parking stands on opted-in carriers now get rectangular bounds at load time. The selected layout's anchors, usable zone outline and edge setbacks determine each rectangle. The mod balances adjacent stands around their authored anchors.
- At reservation time the measured aircraft footprint, including its clearance buffer, must fit inside the stand at an allowed heading. The aircraft parks with the footprint centered, including when its colliders sit forward or to one side of its origin. Launch and touchdown still use the game's authored points.
- The Release build passed. Offline checks covered an asymmetric footprint, a collider entirely forward of the origin, oversize rejection and all six Kaga stand layouts. The diagram uses rectangles exported from the runtime geometry code.

## 0.1.11 unreleased

- Kaga's stern and port bow each have two- and three-stand layouts. The starboard bow has four- and five-stand layouts. Set `ParkingPreset` to the desired count in each parking zone. Its value overrides the deck-wide preset for that zone.
- `ParkingHeading` accepts a list of headings in preference order. Set `ParkingSpotNHeading` to override that order at an individual stand. Reservations use the first heading that fits the aircraft, zone boundaries and nearby traffic. Kaga's fifth starboard-bow stand faces forward in the narrower part of the deck.
- The Release build passed. The preview showed eleven parked F-35Bs with all three larger layouts selected and port-bow overflow enabled. Offline checks covered all eight combinations of zone layouts.

## 0.1.10 unreleased

- Select a named stand layout with `ParkingPreset` under `[FlightDeck]`. A zone reads its stand list from `[DeckZoneN.<preset>]` when present and otherwise uses its usual stands. Both layouts use the zone's boundaries and runway restrictions.
- An optional `ParkingHeading` in the stand list sets the deck-relative heading for clearance checks and commands the aircraft to turn when it reaches its stand. On Kaga, `Athwartships` faces port (270Â°) and `Alongship` faces the bow.
- The Release build passed. Offline checks covered all ten rotated F-35B footprints, the buffered zone edges, stand separation and elevator route references.

## 0.1.9 unreleased

- Recovery parking on opted-in carriers accepts any aircraft admitted by its recovery point if its buffered footprint fits the stand and clears nearby aircraft and reservations. An aircraft with no usable footprint waits for the normal elevator route.
- Kaga has eight permanent stands across the stern, starboard bow and port bow. Port-bow parking still requires a free runway. The midships taxi apron has no parking stands.

## 0.1.8 unreleased

- A zone can list additional roles in `SecondaryTypes`, separated by commas. Sea Power reads the primary `Type`. Deck Tweaks also recognizes secondary parking and runway roles on opted-in carriers. A zone with both roles uses its own runway points for parking exclusions by default.
- Kaga's port-bow overflow is now a single runway and parking polygon. Each named parking zone uses its numbered points for clearance. The editor draws the separate `[DeckOutline]` perimeter in light grey.

## 0.1.7 unreleased

- Parking zones can hold several named stands. Set `NumberOfParkingSpots`, then give each `ParkingSpotN` a position and `ParkingSpotNConnectedTaxiPaths`. Use `ParkingSpotNVia` for intermediate waypoints. Existing zones that use their center still work.
- Use `UsablePointN` and `NumberOfUsablePoints` when a fence cuts into the visible deck. `EdgeNBuffer` and `EdgeNHeight` are in metres and describe the edge from usable point N to the next point, wrapping at the end. Without a usable outline, the edge numbers follow `PointN`. The buffer controls parking clearance. Height records the obstruction for the preview.
- A parking zone can set `BlockedByRunway=DeckZone3`. The runway zone lists the launch or recovery points it serves. Runway use blocks overflow parking, and an occupied overflow stand blocks runway use.
- Set `DeckTweaksClearance=True` under `[FlightDeck]` to check aircraft clearance at recovery and taxi points. `[DeckClearance]` accepts a carrier-wide `Buffer` in metres. Use one value or four in front, back, left, right order. The mod derives aircraft size from colliders and includes the configured helicopter rotor radius. An aircraft can supply a `Footprint`. A carrier can override it under `[DeckClearance.<aircraft-id>]` or set a `FallbackFootprint` for missing geometry.
- Kaga and an unmodified Izumo each recovered four helicopters in the earlier parking test. The final Kaga outlines and stand positions were checked against the mod's OBJ offline.

## 0.1.6 unreleased

- On carriers with `DeckTweaksRecoveryParking=True`, set `ConnectedTaxiPaths=TaxiPath8,TaxiPath9` on a parking zone to connect it to specific recovery points. Each path must be the game's active direct route to the same elevator and have at least one waypoint. A zone without a valid connection cannot admit a second helicopter.
- The helicopter follows the path to its penultimate waypoint, waits at the center of the parking zone, then returns to the final waypoint for elevator boarding. If the path has only one waypoint, the helicopter goes directly from the recovery point to the stand.
- Tested on Sea Power 0.9.3-261116. Two SH-60Ks parked and resumed on separate Kaga elevators. Kaga and the unmodified Izumo each recovered all four returning helicopters.

## 0.1.5 unreleased

- Set `DeckTweaksRecoveryParking=True` in a carrierâ€™s `[FlightDeck]` to let a second helicopter wait in a `Type=Parking` zone while its elevator handles the first recovery. Each zone serves the nearest elevator. Place its center on clear deck with room to taxi from the landing spot and back to the elevator route.
- Keep the native elevator and launch blocks. Parking admits one extra helicopter at a time on a recovery point with one associated elevator. Lifts that must rise or operate hangar doors before taxiing keep their native admission rules.
- Verified in Sea Power 0.9.3-261116 with four SH-60Ks returning to Kaga and four to Izumo. Kaga's second helicopter parked and resumed taxiing after Elevator 1 cleared. All eight returned to their respective hangars.

## 0.1.3 unreleased

- Uses the Controls runtime and the Settings and UI namespaces.
- Verification passed for the Release solution build.

## 0.1.2 unreleased

- Builds against the pinned sp-controls checkout and requires Controls & Settings
  0.2.2 or newer. Initialize Git submodules before building.
- Verification passed for the migrated Release solution build.

## 0.1.1 â€” unreleased

- Uses Controls & Settings 0.2.1 or newer for native controls and the Gameplay page.
  Enable that dependency alongside Deck Tweaks; existing settings files are retained.
- Declares dependency and startup order for both Anchor Chain and Keel.
