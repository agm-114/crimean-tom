# UNREP change notes

## 0.2.20 | 2026-12-06

- Sacramento starts with 14,490,000 kg of marine fuel cargo, 7,170,000 kg of aviation fuel, 450,000 kg of food and 90,000 kg of spares. Its mixed load is based on figures shared by G3arJammer. The fixed SM-2MR Block II stock increases from 12 to 96 as a gameplay allowance.
- Sacramento carries fixed carrier air-wing stores, escort missiles and ship ammunition, plus 1,200,000 general aviation points and a 1,400,000-point naval gun pool for other eligible rounds.
- Mod authors can set `CargoFuelKg` in `[UNREP]` to set the initial stock of a UNREP cargo fuel tank. It defaults to the configured capacity and is capped at that capacity.
- Verified the new starting quantities in Sacramento's Supplies tab in a fresh Sea Power 0.9.3-261116 scenario, including all 96 dedicated SM-2s and the mixed fuel and stores load.
- In Sea Power 0.9.3-261116, the transfer check refilled Iowa's 16-inch and 5-inch magazines and supplied Bunker Hill with an SM-2 and a 5-inch round from fixed cargo. Kitty Hawk received Phoenix, Harpoon, air torpedoes and general ordnance through a queued alongside transfer.
- Iowa-class battleships can supply fuel through a starboard hose and still receive on either side. If a ship pair can rig a fuel hose on only one side, receivers queue for that side.
- Verified nine 500 kg fuel orders in Sea Power 0.9.3-261116, including a Spruance crossing from Iowa's port side, two receivers sharing Iowa's starboard station in sequence, and both Belknap variants receiving from Sacramento.

## 0.2.19 | 2026-12-05

- All seven stock replenishment ships carry role-based ammunition point pools. Pools can supply eligible rounds from any navy. Fixed cargo owns its named round even when the last unit is gone. Pool balances and remaining fixed cargo carry over in new saves.
- Mod authors can set a ship's balances in `[UNREPAmmoPools]` and assign a round with `[General] UNREPAmmoPool`. Carrier aviation points remain separate.
- Verified on Sea Power 0.9.3-261116. Sacramento supplied 12 of 13 requested SM-2s and kept its 64,000 area-defense points. Three 127 mm shells cost 117 points. The regression also checked an empty Sunburn stock, a Soviet pool supplying a US round, and a save-data round trip.

## 0.2.18 | included in 0.2.19

- Expand Fuel, Supplies, Missiles, Ballistic, or Misc directly in the inventory. Click an item total to see each magazine, mount, or hold. Search includes collapsed entries. Requires Controls & Settings 0.3.2.
- Expand Chaff under Misc to inspect variants or set their individual minimums. Counted quantities use units. The Minimum retained column stays blank until a positive minimum is set.

## 0.2.17 | included in 0.2.19

- Supplies and transfer orders show ammunition designations and nicknames. Storage locations identify ammunition holds, cargo holds, and the tanks used for each supply.
- Checked 471 stock ammunition definitions and 196 TRAM cargo references in English with native and NATO names. Verified the Supplies table aboard Sacramento in Sea Power 0.9.3-261116.

## 0.2.16 | included in 0.2.19

- Sacramento and Kilauea can replenish ship chaff and carrier common ammunition points in normal UNREP. A spent magazine-less chaff launcher can fire its replacement rounds.
- In Sea Power 0.9.3-261116 with TRAM disabled, Sacramento and Kilauea each supplied Kitty Hawk with 35 chaff rounds and 775.5 carrier points. Kitty Hawk fired a replenished round after the Kilauea transfer.

## 0.2.15 | included in 0.2.19

- Kazbek and Kilauea bring receivers closer so their 400 ft hoses have slack after accounting for the hose on deck. A hose uncoupled for normal return can finish stowing as the ships drift apart.
- Sacramento and Kilauea carry a scenario allowance of twelve SM-2 rounds for compatible ship magazines. Bunker Hill can receive these in its Mk 41; the optional TRAM pack enables heavier Tomahawk reloads and other hypothetical transfers.
- All 48 receivers across two fleet trials received their ordered fuel and cleared station in Sea Power 0.9.3-261116. A separate ten-order run included Kazbek refuelling Shanghai II from either side, Kazbek with Yukan, and five Kilauea-Haruna transfers.

## 0.2.14 | included in 0.2.19

- Mission triggers can detect completed CONREP visits using a Boolean per supplier and receiver. Starting orders and fuel quantities are optional. See the scenario completion example in the UNREP guide.
- The fleet trial automatically queues 24 receivers. In Sea Power 0.9.3-261116 each received 500 kg, cleared station and despawned. The last receiver cleared at 56:41 and all eight suppliers remained. On a second run, cancelling Ticonderoga kept it on the map while the other 23 receivers finished.

## 0.2.13 | included in 0.2.19

- CONREP waits for both ships to make at least 0.5 knots ahead. A stopped supplier keeps its receiver orders queued. If either ship stops during transfer, cargo pauses and the hose returns along the guide. Orders resume when the ships regain station underway.
- The fuel row starts showing Transferring when a hose connects.
- Added UNREP fleet pairing trials with 32 stock ships across eight lanes. All 24 orders were exercised in Sea Power. A stopped Sacramento and Boghammar stayed queued for three simulated minutes with 0 kg delivered.

## 0.2.12 | 2026-12-04

- An emergency breakaway leaves a small oil slick on the water beneath the receiving end of a connected fuel hose. A normal hose return leaves the water clear.
- Tested with Sacramento and Spruance in Sea Power 0.9.3-261116. One slick stayed at the release point, spread to 10 m, and disappeared after 60 seconds.

## 0.2.11 | 2026-12-04

- Ships can override UNREP rendezvous, alongside and breakaway positions. VERTREP destinations can specify a holding radius and altitude or a repeating waypoint track.
- Stock and EuroMod fitting and deck-coil positions now use vessel-local uu. Existing metre-based overrides still work. Hose length and diameter remain in metres.
- Verified the three surface waypoints and a VERTREP hold in Sea Power, checked a legacy fitting override, and compared all 2,199 converted fields against 0.2.10.

## 0.2.10 | 2026-12-03

- In the Kazbek astern demo, a light pickup line crosses first. The hose then drops to the water, trails with the supplier's motion and rises at the receiving bow during haul-in. The floating bend follows the wake.
- Verified in Sea Power with both ships stopped and underway. The stopped hose hung below Kazbek's stern. Underway, Spruance hauled the end aboard across a 52 m span.

## 0.2.9 unreleased

- Mission-defined alongside fuel hoses now deploy in numbered order. The next hose waits for the preceding hose to connect, matching transfers queued through Supplies.
- Astern hoses follow the stern fairlead, drift on the waves and lift onto the receiving bow during the final part of payout. The Kazbek demo pays out over 26 seconds.
- Added a repeatable Workshop gallery capture for ship views and the Supplies, UNREP and VERTREP menus.
- In Sea Power 0.9.3-261116, the second Sacramento rig started one frame after the first connected. The Kazbek test hose reached the receiving bow across an 83.9 m span.

## 0.2.8 unreleased

- Alongside crews wait for each fuel hose to connect before sending the next messenger. Connected hoses keep pumping during setup.
- Verified underway with Sacramento and Spruance. Fuel flowed at 20 kg/s during second-line payout and 40 kg/s once both hoses connected. Both released as Spruance turned away.

## 0.2.7 unreleased

- Sacramento and Boris Chilikin can transfer fuel through two hoses to a compatible receiver. Each hose starts contributing when it connects. Cancelling the visit recovers both hoses.
- Added aft receiving points to 28 stock large-combatant profiles. Existing single-hose profiles continue to work.
- Sea Power 0.9.3-261116 measured 40 kg/s for two connected hoses and 20 kg/s for one. Tested both sides of each two-hose supplier, a Boghammar receiver, Kazbek’s single kingpost and hose recovery after cancellation.

## 0.2.6 unreleased

- The supplier fires a light messenger line. The receiver immediately uses it to haul the heavier support wire across, then takes up the slack before hose payout. Cable setup now takes six seconds by default, including the original 0.64-second shot.
- After a breakaway the hose feeds continuously through the winch. Slack can hang below the fitting, and the guy wire sags between its remaining hooks during recovery.
- Checked the handoff in the Sacramento and Spruance scenario. The hose connected, and cancelling during either the shot or the haul stowed the lines.

## 0.2.5 unreleased

- Alongside hoses start payout with their loops hanging beside the supplier. Each station uses the local deck edge to limit sag and keep low hooks clear of the receiving rail.
- In the stationary Sacramento and Spruance demo, 94.6 m of the 121.9 m hose was visible at the start of payout. The four loops cleared both hull and deck meshes throughout the capture. Guided return and an early breakaway both stowed the hose.

## 0.2.4 unreleased

- Kazbek can supply either side from its shared kingpost. Its astern demo follows the stock reel and fairlead, with a short length of hose free to move between the guides.
- The animated hoses face outward and use the material of the stowed hose at each fitted vanilla station and on both sides of EuroMod's Teide and Montt.
- Compared stowed and deployed hoses on all eight vanilla alongside positions, Kazbek's stern reel and the four EuroMod positions. Checked both sides of all seven vanilla replenishment designs in Sea Power 0.9.3.

## 0.2.3 unreleased

- Corrected receiving points using visual cross-sections of all 232 powered vanilla surface hulls. The generator now distinguishes duplicate Unity mesh names by hull length and follows the hull plating to the deck.
- Added receiving points for 283 EuroMod surface ships and animated the modeled supply hoses on Teide and Montt. Four hulls supplied separately use the loaded mesh for placement.
- Added a two-ship Kazbek and Spruance mission showing a stern hose paying out across the water to the receiving bow.

- Live checks delivered fuel on both sides of Teide and Montt, transferred from Sacramento to Mogami, and sampled both deck edges of a loaded Mogami mesh.

## 0.2.2 unreleased

- Added receiving points on both sides of every powered vanilla surface-vessel definition. Sacramento, Boris Chilikin and Kilauea carry animated supplier rigs. A tanker or RAS role alone does not enable the animation.
- When two fitted supply ships refuel alongside, the supplying ship pays out one hose.
- Cancelling a transfer brings the hose and guide back before the ships separate. Moving out of reach releases the receiving end with slack still in the hose. The default reserve is 10 m.
- The hose keeps its local motion when the receiving end releases. Reeling in shortens the first active link. The remaining links retain their length as they fall and trail in the water.
- Stock receiving points can be regenerated with `scripts/generate-unrep-stations.py` against the installed Sea Power_Data folder. Hand-authored stations take precedence.
- Station spacing accounts for both ships' beam. Verified fuel delivery on both sides of all three rigged suppliers and an unrigged Delvar transfer to Alvand. Regenerating every stock profile produced identical files.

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

## 0.1.1 â€” unreleased

- Uses Controls & Settings 0.2.1 or newer for native controls and the scripted
  Gameplay page. Existing settings files are retained.
- Declares dependency and startup order for both Anchor Chain and Keel.
