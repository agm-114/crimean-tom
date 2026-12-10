## 0.6.2 unreleased

- After breakaway the loose hose follows the waves. Water drag sweeps it aft as the supplier moves. The winch recovers it from the supplier end at 1.5 m/s by default. Set `HoseRecoveryMetersPerSecond` on the supplier station or mission line to change the speed.

## 0.6.0 unreleased

- The guide travels from the supplier to the receiver before the hose pays out. The hooks travel with the hose, then the end lowers to the receiving fitting.
- If the ships exceed the available length, the hose separates at the receiving ship. The rig recoils and drops while the supplier end stays attached.

## 0.5.0 unreleased

- Hose loops respond to the game wind relative to their moving hooks. The underway demo has a northwesterly wind.
- Each Sacramento demo uses 400 ft (121.92 m) of hose including the deck coils and leads.

Verified in Sea Power 0.9.3-261116 with Sacramento and Spruance underway at 5.2 knots in a northwesterly and with the stationary two-oiler rig in a westerly. Both rendered 121.9 m.

## 0.4.0 unreleased

- Each hanging hose loop swings about its hooks as the ships move. The hose disconnects when the deployed length can no longer span the gap.
- **Sacramento and Spruance underway** demonstrates the rig in sea state 3.

Verified in Sea Power 0.9.3-261116 with both ships underway at 5.2 knots. The rig released when the ships drew apart.

## 0.3.0 unreleased

- Ships can define hose stations and receiving points in their vessel INI. Missions select a station and can override individual settings.
- Sacramento’s deployed hose follows the stock coils on deck before rising to the first hook. The demo includes a Spruance-class receiving ship.

Verified in Sea Power 0.9.3-261116. The Spruance demo rendered 58.5 m of hose with 15.0 m on deck. A Sacramento–Camden mission override rendered three loops and 112.0 m total, including both 15 m coils.

## 0.2.1

- The demo uses the combined length of the stock hoses (118.57 m). Both outer hooks connect to their ship's deck fitting. `HoseLengthMeters` sets the total payout independently of guide-wire sag.

## 0.2.0

- Sacramento and Camden now rig a guide wire between their offset cranes. A fuel hose hangs from evenly spaced hooks along the wire.
- Each ship hides the stowed hose at its connected crane. Set `ShowHose=False` in the scenario to leave the hoses stowed and show the guide wire alone.
