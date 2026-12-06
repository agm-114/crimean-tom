# UNREP

### Rigging demos

Enable **[CT] UNREP** and **Controls & Settings**. In Unit Status, open **Supplies** and select **Enable UNREP** on the supplier. A queued fuel transfer on ships with matching fittings deploys the hose when the receiver takes station. **Sacramento refuels
Spruance** shows a hose between the oiler and a stationary destroyer.
**Sacramento alongside rigging** rigs one 400-foot hose between two Sacramento-class ships.
In **Sacramento and Spruance underway**, both ships steam north in sea state 3.
The supplier fires a light messenger line. The receiver uses it to pull the support wire across, then the hose travels along the wire on sliding hooks.
The hose starts in loops beside the supplier. Each loop hangs as far as the deck edge allows
and opens as its hooks move apart. The leading hook lowers the end to the receiving fitting.
Each hanging loop swings around its two hooks as the fittings move. Damping
settles the swing, and the coil stays on deck. The loops feel Sea Power's wind relative to their moving hooks. When the ships draw apart, the receiving end releases while the hose still has slack.
The free end drops into the water and trails the moving supplier.
The hose bears against both hulls as it trails aft. After three seconds the supplier starts hauling it aboard. The deck lead comes in last.

A mission selects the two vessel sections in `[UNREPRigging]`. Each
`[UNREPLineN]` names a supplier and receiver station, for example:

```ini
[UNREPLine1]
Type=SuspendedHose
SupplierStation=UNREPStarboard
ReceiverStation=UNREPPort
```

**Kazbek astern hose** shows Kazbek passing a light line to Spruance before paying hose from its stern reel. The hose drops into the sea, streams with the tanker's motion and comes aboard at Spruance's bow. The slack follows the water surface between the ships. With Kazbek stopped, the free end hangs below the stern. Orders in Supplies use Kazbek's forward kingpost on either side, one ship at a time.

All 232 powered stock surface vessels have receiving points on both sides. EuroMod adds 283 receiver profiles and two animated suppliers, Teide and Montt. Four receivers require hulls supplied outside the EuroMod collection. See [vessel coverage](vessel-survey.md#euromod).
Sacramento, Boris Chilikin, Kilauea and Kazbek have animated supplier stations. Most
receiving points are approximations sampled from the hull mesh. A ship with
its own supply rig can define separate receiving fittings in `[UNREPReceivePort]` and
`[UNREPReceiveStarboard]`. Its own hose stays stowed while it receives fuel.

Define named stations in the vessel INI or a `<vessel>_unrep_rigging.ini`
extension targeting the stock vessel. A vessel can have multiple stations per
side. Mission settings such as `SupplierFittingUu` and `ReceiverFittingUu` take
precedence over the vessel station, which can override its shared rig.

- `FittingUu` places the guide-wire attachment. `DeckFittingUu` places the hose end.
  Both use vessel-local uu (starboard, up, forward), relative to the named
  `FittingMesh` or to the ship origin if the mesh is omitted.
- `DeckCoilUu` traces the hose lying on deck. Separate the offsets from
  `DeckFittingUu` with `|`. The last point connects to the outer hook.
- Existing metre keys `Fitting`, `DeckFitting` and `DeckCoil` still work.
  If both forms occur in one section, the metre key takes precedence.
- For fuel orders, the receiver prefers a side with matching fittings. If only one side matches, it waits for that station. Ship pairs without matching fittings can still transfer fuel without an animated hose.
- Queued transfers use the supplier station's `HoseLengthMeters`. Omit it to
  make a receive-only station. Scripted lines can draw hose from both ships
  or specify a total in `[UNREPLineN]`. The deck
  coils and leads consume part of this length. The rest hangs from the guide.
  Without a length, `LoopSagMeters` sets the depth of each loop.
- `AlongsideSeparationNm` sets the preferred distance between ship centres. Sacramento uses 0.05 nmi. Wider hulls take extra spacing for collision clearance.
- Set `SharedRig` on both stations when one physical hose can serve either side. Put the common fittings in the named section. An individual station can override a shared setting.
- Set `HoseMaterialMesh` and `HoseMaterialTriangle` to the stock mesh and a zero-based triangle on the rubber at that station. The animated hose uses its material, texture coordinates and vertex color. Sample each physical hose separately.
- Sacramento and Boris Chilikin can run a second fuel hose to large combatants with a second receiving station. The crew rigs one hose at a time. Fuel starts flowing through the first hose as soon as it connects, while the crew rigs the next one. Each connected hose carries the configured fuel rate. The Supplies row shows the hose count during a multi-line transfer.
- To add a hose, define a distinct supply fitting in `[UNREPStarboard2]` or `[UNREPPort2]` with its own `FittingUu` and `HoseLengthMeters`. Define the matching `[UNREPReceivePort2]` or `[UNREPReceiveStarboard2]` on the opposite side of the receiver. Number additional pairs consecutively. The unnumbered pair determines where the ships take station. A small craft needs only its existing unnumbered fitting on each side.
- Cancelling a transfer holds the receiver alongside while the supplier takes the hose back along the guide. The ships separate once the guide is stowed.
- `HoseBreakawaySlackMeters` sets the slack to keep when the ships are drawing apart (default 10 m, capped at 20% of hose length). On a forced breakaway the receiving end drops. `HoseRecoveryMetersPerSecond` sets the haul-in speed (default 1.5 m/s).
- `CableTravelSeconds` (default 6) covers the messenger shot, support-wire haul and final take-up of slack.
  `HosePayoutSeconds` (default 10) sets the time to run out and connect the hose.
  Both use mission time. Set either to zero to skip that stage.
- The supplier sets `HoseLoopCount`, `HoseDiameterMeters`, `HookLengthMeters`,
  `HookDiameterMeters`, guide `DiameterMeters` and guide `SagMeters`.
  The mission can override each of these.
- `StowedHose` names an optional section with `Mesh`, `IndexHash` and inclusive
  `TriangleRanges` to hide on that ship while its hose is deployed.
  `ShowHose=False` in the mission keeps the stock hose and draws only the wire.
  Simple `Wire` and `Hose` lines remain available.

[Spruance scenario](../../src/UNREP/scenarios/spruance-rigging.ini) �
[Sacramento hose stations](../../src/UNREP/unit_extensions/usn_aoe_sacramento_unrep_rigging.ini) �
[Spruance receiving points](../../src/UNREP/unit_extensions/usn_dd_spruance_unrep_rigging.ini)

### Scenario completion triggers

Declare a Boolean in `[CampaignVariables]` for the supplier and receiver. UNREP sets it to true after a successful CONREP visit delivers cargo and the receiver clears the station. A cancelled order, a parted hose, or a failed departure leaves the flag alone. The flag also works for orders queued from the Supplies menu.

```ini
[CampaignVariables]
UNREP_Complete_Taskforce1Vessel1_Taskforce1Vessel2=False

[Trigger1]
Name=Remove the replenished receiver
Condition_Type=VariableCheck
Condition_Variable=UNREP_Complete_Taskforce1Vessel1_Taskforce1Vessel2
Condition_CheckType=IsTrue
Action_Units=Taskforce1Vessel2
Action_DespawnUnits=True
```

Include the trigger in `[Mission].NumberOfTriggers`. Use the ships' mission section names. Other native trigger actions can read the same flag.

To queue orders when a scenario starts, list each supplier and its receivers in `[UNREPOrders]`, for example `Taskforce1Vessel1=Taskforce1Vessel2,Taskforce1Vessel3`. Set `UNREP_FuelOrderKg=500` in the supplier's mission vessel section for a 500 kg fuel order per receiver. Omit the quantity for the usual supply plan. A short delivery leaves the completion flag unset. Starting orders run once on a fresh mission.

[UNREP fleet pairing trials](scenarios/unrep-fleet-pairings.ini) queues 24 receivers across eight suppliers. Camden gets underway three minutes into the test.

### Per-ship positions

In a supplier's vessel INI or unit extension, set the distances you want to
override. Ships inherit the UNREP settings for omitted distances.

```ini
[UNREP]
StationNm=0.12
AlongsideForwardOffsetNm=0.025
RendezvousNm=0.8
BreakawayNm=0.7
StationToleranceNm=0.02
```

`StationNm` sets lateral spacing. A hose station's `AlongsideSeparationNm` takes
precedence for fuel transfers, and wide hulls may need more room.
`AlongsideForwardOffsetNm` moves the receiver toward the bow for positive values.
Omit it to align the hose fittings automatically. `RendezvousNm` is the distance
astern on approach. `BreakawayNm` is the lateral distance to clear on departure.

For a VERTREP visit, the pickup or delivery ship defines the holding pattern.
The default orbit has a radius of 0.5 nmi and an altitude of about 492 ft.

```ini
[VERTREP]
HoldRadiusNm=0.6
HoldHeightFt=650
; Optional track relative to this ship: starboard nmi, height ft, forward nmi
HoldWaypoints=0,650,0.25|0.4,850,-0.25
```

An explicit track starts at the nearest waypoint and repeats in the listed
order. Omit `HoldWaypoints` to use the orbit.

## 0.1.3 unreleased

- Uses the renamed `Controls`, `Settings`, and `UI` projects and namespaces.
- Requires Controls & Settings 0.3.2 or newer.


## 0.1.2 unreleased

- Builds shared UI from the pinned `SEARATS/sp-controls` submodule.
- Initialize dependencies with `git submodule update --init --recursive`
  before building this checkout.
- Verification passed for the migrated Release solution build.
- Requires Controls & Settings 0.2.2 or newer at runtime.

Independent AnchorChain mod for Sea Power `0.9.1-261112`.
Version 0.1.3 (unreleased) requires [Controls & Settings](../../external/sp-controls/src/Controls/README.md)
for its native controls and scripted settings page; existing settings files remain valid.
Flight-deck traffic and zone APIs vary between game assemblies. UNREP uses them
when present. Builds without them use landing-point claims and blocking links,
the existing 30 m conflict check, and a physical recovery-strip clearance check.
Normal flight operations retain priority in both paths. The compatibility fallback
has been compiled against the installed assembly, but has not been verified in-game.
Adds a Supplies tab to Unit Status for player-controlled surface ships.
For development context, verified behavior and a runnable demo, see the
[development handoff](handoff.md).
The Supplies table groups stocks by type. Click anywhere on a group row to see its items.
When an item has several stores, click its total to see each location. For example,
RIM-7M includes the SAM magazine and the rounds loaded in the Mk 29 launcher.
Search also finds stocks in collapsed groups. Minimum retained stays blank for zero reserves.

Enable UNREP and Enable VERTREP checkboxes expose separate Unit Status tabs for
that ship. Both default off. UNREP lists compatible receiving ships with a queue
and an expandable supply plan for each ship. VERTREP has a planned
transfer queue and a pool of assigned helicopters, with no total quantity to enter. Disabling a method hides
its tab and cancels that ship's outgoing jobs of that type, with normal breakaway
or cargo return. Incoming transfers do not require the receiver's tabs enabled.

Expand a ship in UNREP to preview its compatible supplies and current transferable
amounts. Check or uncheck Use to enable or disable individual supplies; select a
row and use UP/DOWN to change their order. ENABLE ALL and DISABLE ALL are shortcuts.
QUEUE adds the ship to the receiver queue. Ship UP/DOWN changes priority for the
next free alongside station; ships already approaching or alongside retain their
station. CANCEL releases the ship through normal breakaway. REQUEUE starts another
visit after completion or cancellation, preserving supply order and enabled rows.

Select a transferable item in Supplies, enter a minimum retained quantity, then
choose SET MINIMUM. This absolute quantity covers all transferable storage with
the same resource key aboard that ship, even across displayed categories.
Mounted weapons do not count toward that floor. UNREP previews, ongoing alongside
deliveries and helicopter pickups respect the minimum. Raising it does not recall
cargo already picked up or delivered. Limits do not prevent combat expenditure,
native automatic replenishment or other mods from consuming stores. The switches
and minimums persist in vessel saves. Receiver queues, supply ordering and enabled
rows are session-only, as are active jobs.
Empty optional rows, including absent aircraft and empty replenishment cargo,
are hidden. Critical UNREP reserves, ship ammunition, and configured aviation
ammunition remain visible when depleted. Rows update as stocks change.
Locations format internal names such as `WeaponMagazineMK45_1` as
`Mk 45 magazine 1`; internal resource identifiers remain unchanged.

## Inventory

- Ship magazines list individual missiles, torpedoes, shells, countermeasures
  and other ammunition present in the ship's native magazine records.
- Mounted launcher weapons are shown separately and cannot be offloaded.
- Aviation stores show native common ammunition points and accountable
  categories. Common points are not a physical per-weapon inventory.
- Aircraft rows show available squadron aircraft, pending launch batches and
  recovery servicing. Aircraft transfer by flying and recovering, not as cargo.
- Replenishment cargo shows each native supply system's fuel, ammunition points
  and accountable categories. Ships with a sourced `CargoFuelCapacityKg` get a
  separate UNREP cargo tank when the game supplies no native cargo tank.
- Fuel reserve, food, fresh water and spare parts use UNREP-owned inventories.
  These are configurable gameplay quantities, not historical manifests.
  Fuel, food and parts are consumed; fresh water is produced up to capacity.
  Aircraft refuelling draws from a separate aviation fuel inventory when enabled.

Use / production shows signed kg/hour for these reserves. Negative rates consume
stock; positive rates produce it. Rates update with engine orders and actual DC
work, and show zero at an empty consuming bin or a full producing bin. While
paused, the column shows the operating rate but quantities do not change.
Consumption applies to living, operational surface ships regardless of whether
their UNREP/VERTREP tabs are enabled. Minimum retained stocks limit transfers,
not onboard consumption.

In **Gameplay → UNREP**, uncheck **Use mod defaults** to edit the fuel percentages,
reserve formulas, or switches for fresh water, food, spare parts and aviation
fuel. Optional reserves are enabled by default. Disabling one removes it from
inventory and transfer plans and stops its use or production.
Existing stock and minimums are preserved for re-enabling it.
An airborne load of a disabled reserve returns to its supplier.

When the propulsion fuel reserve reaches zero, the ship loses thrust and coasts
to a stop. It keeps its speed order and can resume propulsion once fuel reaches
its reserve. In **Gameplay → UNREP**, uncheck **Use mod defaults** and turn off
**Stop propulsion when out of fuel** to keep propulsion available at zero fuel.
The switch takes effect when you accept the settings. Fuel use and inventory
tracking continue with the switch off.

Fuel use follows the demanded engine setting, including during acceleration.
Percentages apply to the ship's fuel burn at Ahead Standard.

| Order | Default fuel use |
| --- | ---: |
| Ahead Flank | 300% |
| Ahead Full | 200% |
| Ahead Standard | 100% |
| Ahead 2/3 | 60% |
| Ahead 1/3 | 30% |
| All Stop | 10% |
| Back Full | 150% |

Custom speeds interpolate between the ship's native telegraph speeds and
their configured percentages. Speeds beyond the ladder use the nearest endpoint.
The percentage fields accept 0–1,000%.

Food and spare parts have a steady hourly draw. Each DC team actually repairing
leaks, fires, flooding, structure or systems adds extra parts use. Teams merely
assigned to an undamaged compartment add nothing. Native repairs continue at
their usual rate even after spare parts reach zero.

The `[Consumption]` section of `supplies.ini` sets each rate as
`BaseKgPerHour + KgPerTonnePerHour × displacement`. Defaults per tonne/hour are
0.65 kg fuel at Ahead Standard, 0.006 kg food, 0.001 kg parts and 0.04 kg water production.
Each active DC team adds 100 kg/hour of parts use. These are gameplay defaults.
The prefixes are `FuelStandard`, `FoodUse`, `SparePartsUse`, `WaterProduction` and
`SparePartsPerDCTeam`. Existing `FuelFull` keys remain aliases for the base
rate, which now represents Ahead Standard. Gameplay changes to amounts,
capacities and base rates apply when the next mission loads. Engine percentages
and optional reserve switches apply when you accept the settings.
All stock changes use simulation time and clamp between zero and capacity.

Ships can participate in UNREP and VERTREP simultaneously by default. To require
one method at a time, edit `supplies.yml` beside the installed `UNREP.dll`:

```yaml
allowConcurrentUnrepAndVertrep: false
```

Restart Sea Power after changing this setting. A missing file or omitted setting
defaults to `true`. Both methods must still be enabled in the ship's Supplies tab.
UNREP leaves receiving space reserved for cargo already aboard VERTREP helicopters.
Deployment includes `YamlDotNet.dll` and preserves existing `supplies.yml` settings.

`supplies.ini` defines initial quantities and capacities as
`BaseKg + KgPerTonne × displacement in tonnes`, using native vessel displacement.
For example, `FoodBaseKg=100` and `FoodKgPerTonne=3` give a 5,000-tonne ship
15,100 kg of food. `FoodCapacityBaseKg` and `FoodCapacityKgPerTonne` determine
its storage limit independently. Fuel, water and spare parts use the same scheme.
`[Defaults]` supplies the initial stock and capacity formulas. Invalid displacement
uses the base alone. Starting stock is clamped to capacity, including when loading
a save. Native stores remain separate from the calculated reserves.

### Per-unit tuning

Name the vessel extension after its stock INI, using `<vessel>_unrep.ini`.
Add an `[UNREP]` section and choose a prefix such as `Food`,
`FoodCapacity`, or `FoodUse` and set any of its coefficients independently.
For quantities, use `BaseKg` and `KgPerTonne`. For rates, use `BaseKgPerHour` and
`KgPerTonnePerHour`. A `Multiplier` multiplies the resulting formula. An
absolute `Kg` or `KgPerHour` replaces the formula and multiplier.

```ini
#!extend vessels/usn_lha_tarawa.ini
[UNREP]
FoodCapacityMultiplier=2
FoodUseMultiplier=2
WaterCapacityKg=85000
```

For each key, local ship sections in `supplies.ini` take precedence over native
extensions, which take precedence over the Gameplay defaults. A local multiplier
of 1 cancels a multiplier supplied by an extension. Values are nonnegative.
Base and absolute values accept up to 1 billion kg or kg/hour, per-tonne
coefficients accept up to 1 million, and multipliers accept 0–100. Formula
outputs are capped at 1 billion kg or kg/hour before the fuel telegraph factor.

Fuel accepts the same overrides, including `FuelCapacityKg`,
`FuelCapacityMultiplier`, `FuelStandardKgPerHour` and `FuelStandardMultiplier`.
The bundled extensions tune provisions and spares using the
[installed vessel survey](vessel-survey.md), which also lists the sourced cargo
tanks and bunker overrides. For a UNREP cargo tank, set `CargoFuelCapacityKg` and optionally
`CargoFuelKg` in the vessel's `[UNREP]` section. The tank starts full by default. Set the starting amount to
zero for an empty tank. The amount is capped at capacity and persists in saves. The donor
sends cargo before drawing from its own propulsion reserve, and the receiver
fills its propulsion reserve first. Both use the same fuel retention floor.
Deployment preserves an installed `supplies.ini`. Restart after editing INI files.

### Aviation fuel and Deck Tweaks

Aviation fuel is its own saved stock, with a separate minimum retained quantity
and alongside transfer row. It is transferable between ships with aviation
tanks. Player-controlled surface ships use it for aircraft internal fuel.
Flight decks with aircraft use the ship-type estimates below or the general
formula of 4 kg per tonne initially and 8 kg per tonne of capacity.
Per-unit `AviationFuelKg` and `AviationFuelCapacityKg` can override those
amounts. An explicit capacity also adds tanks to oilers without embarked
aircraft. Sourced loads are listed in the [vessel survey](vessel-survey.md).

#### Ship-type estimates

With **Estimate reserves by ship type** enabled, these capacity estimates apply
to ships of at least 1,000 tonnes. Starting stock uses half the estimated
capacity. Carrier roles are `Carrier` and `CVS` in the vessel INI.

| Stock and ship type | Base (kg) | Per tonne (kg) |
| --- | ---: | ---: |
| Aviation fuel, carriers of at least 50,000 tonnes | 200,000 | 85 |
| Aviation fuel, smaller carriers | 25,000 | 28 |
| Aviation fuel, other landing ships with aircraft | 20,000 | 5 |
| Propulsion fuel, conventional carriers of at least 50,000 tonnes | 250,000 | 90 |
| Fresh water, surface ships | 15,000 | 10 |

Editing either global coefficient for a stock or capacity uses that global
formula for the corresponding quantity. Per-unit overrides and configured
multipliers still apply. The estimates are rounded gameplay approximations
based on the capacities in the [vessel survey](vessel-survey.md).

- **UNREP alone** keeps native preparation timing. It charges one full internal
  tank when each player aircraft is created for launch. A launch waits if there
  is too little fuel for the next aircraft.
- **UNREP and Deck Tweaks** charge only the fuel added during preparation.
  Recovered or aborted aircraft retain fuel already aboard. A partially fueled
  batch resumes when fuel arrives. Instant preparation still needs stock.
- **Deck Tweaks alone** continues its normal timed preparation with no shared
  ship inventory.

Land airfields, AI and scripted flight tasks, external drop-tank fuel and
helicopter VERTREP are outside aviation-fuel accounting.

## Transfers

Transfers use simulation time and stop while paused. Queue a receiver in UNREP to
send it to an available port or starboard station.
The supplier keeps its route with demanded speed capped at 8 knots. It must be
independent or a formation leader. Two receivers can take stations; others queue.
Receivers leave their formation temporarily and restore their prior route and
speed after breakaway. Replacing a receiver's waypoints releases it to the player.

Receivers choose the nearest free side whose station is clear of other hulls.
An aligned receiver on the assigned side can approach the station directly when
the projected path is clear. Other receivers rendezvous astern first. For fuel
transfers, the receiver aligns its fitting with the supplier's hose station.
Station entry and exit use separate distance tolerances. Transfers require five
simulation seconds of steady supplier course, measured by turn rate.
Native collision steering and escape speed changes remain active; parallel partners
are exempt only when projected hull corridors stay clear for 90 seconds.
Receivers keep trying to reach their assigned station without an approach timeout
or automatic restart farther astern. Breakaway
finishes on clearing the lateral boundary, or reports failure and restores orders
after 300 seconds without progress. These changes have only been build-checked.

Default handling limits are 0.2 nm and 12 knots for both ships, plus station
position, heading and relative-speed checks. Rates are 20 kg/s, 0.1 items/s or
1 ammunition point/s, configurable in `[Transfer]`. Both ships must be controlled
by the player, in the same taskforce, and allow supply in standing orders.
Turning, leaving range or exceeding speed pauses handling. The route planner
does not evaluate a safe replenishment corridor; choose open water clear of land
and other traffic. A stationary supplier does not start moving automatically.

Sacramento carries 1,200,000 general aviation ordnance points, 84 Phoenix missiles, 48 air-launched Harpoons and 160 air torpedoes. Kilauea carries 800,000 general aviation points. Both ships carry 100 rounds each of standard, early, late and RR-144 ship chaff. Queue the carrier or receiving ship in Supplies. Common points replenish the flight deck. Chaff transfers by matching round type and can refill a spent launcher directly when it has no magazine.

Bunker Hill can receive SM-2 rounds in its Mk 41 during ordinary UNREP. Sacramento carries 96 and Kilauea carries 12 as scenario allowances. Sacramento also stocks ship-launched Harpoons, Standard and Sea Sparrow variants, ASROC, torpedoes, gun rounds and CIWS ammunition. Its three 16-inch stocks and 5-inch/38 stock match the stock Iowa's magazine counts. The optional [TRAM pack](../tram/README.md) enables hypothetical transfers such as VLS Tomahawks. Both use the Supplies tab and debit the supplying ship.


### Ship ammunition point pools

A supplier can carry points for occasional requests alongside its fixed stocks. Each entry in the vessel INI sets a pool's starting balance and capacity. For example, Boris Chilikin carries these two missile pools among its stores.

```ini
[UNREPAmmoPools]
Heavy anti-ship missiles=25000
Area-defense missiles=18000
```

Its four fixed `wp_ss-n-22` Sunburns take precedence. After the fourth transfer, another Sunburn request needs physical stock. Other eligible heavy anti-ship missiles can still draw from the 25,000 points. Pool matching works across navies. The receiver must have space in an eligible magazine or launcher.

UNREP charges the round's game ammunition point price for each whole round delivered from a pool. Set a minimum balance for a pool in Supplies. Carrier general ordnance has a separate balance. The seven stock replenishment ships have scenario allowances based on their roles. Sacramento has additional allowances for a US carrier group. The fuel tankers carry smaller gun ammunition and countermeasure inventories.

The [round catalog](../../src/UNREP/ammunition-pools.txt) lists stock assignments. To register a modded round or change an assignment, set `UNREPAmmoPool=Heavy anti-ship missiles` and a positive `AmmoPoints` under its `[General]` section. Use the same pool name on the ship. Unclassified rounds and rounds without a positive price require physical stock.

Transfers debit the source and credit compatible destination storage as work
finishes. Individual rounds transfer by ammunition reference. A supply system
with `UNREPAmmoByReference=True` carries individual rounds in its accountable
cargo entries. An eligible launcher can receive its original round up to its
initial load. A magazine can exclude specific rounds with `UNREPExcludedAmmo`.
Accountable categories and common ammunition points
can move between supply systems and flight decks. Native automatic replenishment
still operates separately. Destroyed ships cancel transfers; damaged storage
cannot participate. Alongside UNREP serves enabled supplies in their listed order,
each to the source minimum or receiving capacity, during one station visit.
Unavailable, disabled or full supplies are skipped. Disabling or moving a supply
changes subsequent handling immediately; delivered quantities remain delivered.
When no enabled supplies can move, the receiver breaks away. Requeue it to make
another visit when more stock or space is available. Delivered counters reset per
visit. Cancel never refunds cargo already delivered.

### Helicopter replenishment

VERTREP has Helicopters and Transfers subtabs, with assigned, flying and idle
counts above both. Helicopters provides the assignment controls and aircraft
table. Transfers lists compatible receiving ships with expandable supply plans.
Each plan shows enabled supplies, available, delivered and airborne quantities.
Use the supply UP/DOWN buttons to set its order and Use switches to exclude items.
QUEUE activates a receiver, and ship UP/DOWN sets its priority. Helicopters choose
the first runnable supply in the first runnable receiver at each pickup.
Reordering does not redirect cargo already airborne.

In Helicopters, select an airborne helicopter and choose ASSIGN. Assigned helicopters serve the
queue continuously, carrying food, water or spare parts using native flight
movement. Their table shows current supply, receiver, cargo, delivered quantity
and flight/handling status. Multiple helicopters share the queue; pickups reserve
receiving space and respect the source minimum across concurrent loads. Each trip
carries at most 500 kg, transferred immediately at touchdown. Helicopters
fly a direct approach to compatible native recovery spots, keep their rotors running,
then use vanilla takeoff for the next leg without a cold-start delay. They wait for a clear spot and acceptable
sea state. Nearby aircraft and Deckpark units can block a landing spot.
Each ship has a shared waiting pool feeding a short queue at each recovery point:
one active helicopter and one selected follower joining or holding at alignment.
Selection runs after all visits update and chooses the nearest compatible waiting
helicopter for each opening. After five simulated minutes waiting, the oldest
eligible helicopter gets priority over newer arrivals. Existing selections remain
stable, and normal-flight interruptions preserve waiting age. Two available points
can select two helicopters in the same update. Everyone else remains in orbit.
The selected helicopter receives one ship-relative approach order to a gate 300 metres behind the
landing entry along the recovery rig's heading. Within 150 metres of that gate,
`HelicopterApproach` takes control of movement. It preserves arrival velocity,
settles onto the approach line and aligns with the rig. It holds there under the
same controller until the deck and corridor are clear, then reserves the landing
spot and advances to the native approach-offset point. Once it moves at least
75 metres forward from alignment, its follower position opens. The next helicopter
can prepare while the first approaches, lands, handles cargo and takes off. The follower stays
at alignment until the first aircraft releases the deck. It issues no micro-waypoints and does not invoke vanilla
Approach or RTB, which can add unwanted routing.
The controller integrates velocity with bounded acceleration and jerk, limits
closure by stopping distance, and accounts for the destination ship's motion.
Pitch and roll follow acceleration; angular rates and movement limits use the
helicopter's native parameters with conservative approach caps. This is a custom
kinematic controller, not the vanilla flight-physics solver or a timed position lerp.
At the entry, within 0.25 metres and 0.05 m/s relative speed with settled attitude,
it hands the current pose to HelicopterLanding without snapping to a target.
Native landing then owns the descent and rotation with no movement override.
Normal queued launches and recoveries have priority. The custom approach claims
the deck only when leaving alignment and yields to normal operations before native
landing starts. Known native flight operations block their own point and conflicting
points/zones. Unallocated native tasks temporarily block the whole deck so they can
choose a point first. A native landing already in progress completes, retaining the
existing cargo turnaround. Cancelling while still in custom approach releases the
queue position and redirects the airborne helicopter without a landing/takeoff detour.
Guided helicopters retain `HasControl` and enabled hitboxes so the native radar,
visual sensors, weapon seekers and damage collision paths still see them. The mod
suppresses only their native movement and own AI while it owns pose. Native landing
and deck turnaround retain that targeting eligibility too. Ship-parented aircraft
keep the original world-origin relocation exception. Destroyed or disabled aircraft
leave the controller and release their slots. Detection and weapon suitability
still follow the game's normal rules.
The previous scheduler and targeting changes loaded on 2026-09-14 in the six-CH-46
fleet playground. Combat behavior remains unverified. The shared-pool/per-point
queue, earlier follower preparation and waiting-age changes are build-checked only;
they have not been deployed or observed in-game.
Waiting helicopters orbit their current destination at 0.5 nm and 150 m altitude:
the supplier before pickup, or the receiver while carrying a delivery. Native
flight controls follow successive ship-relative points, advancing before arrival
to keep moving. Cancelled deliveries returning cargo orbit the supplier instead.
An already committed landing completes, then clears the deck if normal operations
are waiting. Departures wait for a clear corridor.
Departure runs native preflight animations and takeoff, then climbs under native
flight control. The landing spot stays reserved until the helicopter is 20 metres
above the deck; only then does it receive the next transfer route.
Both ships need a compatible helicopter deck. `[Helicopter]`
configures capacity. The old `HandlingSeconds` setting is ignored. These are gameplay
defaults shared by helicopters, not aircraft-specific lift certifications.
Fuel, ammunition and aircraft cannot be carried by this mode.

When source stock reaches its minimum or receiving storage is full, the helicopter
skips that row and serves the next runnable transfer. With no runnable rows, it
stays assigned and waits at the supplier. It resumes automatically when stock
above the minimum and receiving space become available. Lowering a minimum can
resume a waiting operation. Queued receivers remain queued at those limits.
CANCEL removes a receiver from scheduling and returns its airborne cargo while
keeping helicopters assigned. Disabling a supply returns that supply's airborne
cargo and stops new pickups. REQUEUE is available after cargo return, preserves
the receiver's supply settings and resets its delivered counters. UNASSIGN
releases the selected helicopter after returning any cargo. Disabling VERTREP
cancels all outgoing plans and releases the assigned helicopters.
Unavailable ships or source storage, helicopter loss, low fuel and replacement
flight orders can also end the assignment.

Cargo leaves source inventory at pickup and enters receiving inventory at delivery.
Cancelling sends undelivered cargo back to the source. Replacing flight orders
returns undelivered cargo to source accounting immediately and releases the
helicopter. Losing the helicopter loses its sling load. Low fuel ends the shuttle.
Initial launch and final hangar recovery remain player operations. Finishing a
landed assignment first takes off, then resumes the helicopter's previous flight
orders. Deck turnarounds skip hangar taxiing, elevators and despawn, keeping the same aircraft and assignment alive.
There is no visible sling, hose or crane model.

Native saves retain native stock changes. UNREP saves its additional inventories
on each vessel and includes airborne cargo in the source's saved stock.
Active transfer orders are not restored after loading. Finish or cancel transfers
and allow breakaway before saving; native saves can otherwise retain temporary
movement orders without the UNREP job that owns them.

```powershell
./scripts/create-mod-icons.ps1 -Mod unrep
dotnet build src/UNREP/UNREP.csproj
```

Builds deploy `UNREP.dll`, `_info.ini`, the vessel extensions and the generated thumbnail to
`Sea Power_Data/StreamingAssets/UNREP`. Enable UNREP in Mod Manager and restart
the game. For compilation without deployment, use `-p:DeployToGame=false`.

The icon uses [Rentz and Ranger Unrep](https://commons.wikimedia.org/wiki/File:Rentz_and_Ranger_Unrep.jpg),
a U.S. Navy photograph by PH3 Layman. Its download URL and SHA-256 are recorded
in `scripts/mod-icons.sources.json`; the icon script downloads and crops it.

## Regenerating Workshop screenshots

Start Sea Power with UNREP, Controls & Settings, and the Sea Power CLI game bridge enabled. At the main menu, close any news or loader window. From the repository root run:

```powershell
python scripts/capture-unrep-workshop.py
```

Use Python with Pillow, seapower-cli 0.2.3 and Game Bridge 0.2.8 or later. Pass `--cli PATH` to select a local build. Each group captures full-resolution stills in a disposable scenario and returns to the menu. [CLI capture changes](https://github.com/SEARATS/sp-cli/pull/2)

Use `--group alongside`, `menus`, `astern` or `pools` to refresh part of the UNREP gallery in `artifacts/unrep/workshop/`. For the TRAM gallery, enable TRAM and use `--group tram`. Its default directory is `artifacts/tram/workshop/`. Pass `--output DIRECTORY` to choose another folder. The camera presets, scenario and menu steps are the source for regenerating the pictures.
