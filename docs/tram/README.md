# TRAM

TRAM adds hypothetical ammunition transfers to **[CT] UNREP 0.2.15 or later**. Enable both mods and queue the receiving ship from Sacramento’s or Kilauea’s Supplies tab. Each round delivered uses one matching round from the supplier’s cargo. Normal station, speed and reserve settings apply.

Bunker Hill’s original Mk 41 strikedown crane was trialled for underway rearming. It could handle Standard missiles and had a weight limit that excluded Tomahawk. Standard UNREP supplies the stock ship’s SM-2. TRAM adds the Tomahawk and expands resupply to other stock weapons, including Harpoon canisters. [Contemporary account of the Bunker Hill trial](https://www.usni.org/magazines/proceedings/1987/december/professional-notes)

From a fresh checkout, run `./scripts/create-mod-icons.ps1 -Mod tram` to restore the Workshop thumbnail. Copy the [mod folder](../../content/workshop/tram) into Sea Power’s Mods folder as `TRAM`. The pack contains INIs and a thumbnail. The twelve SM-2 rounds in standard UNREP and the additional 100 rounds per ammunition type in TRAM are scenario allowances.

## 0.1.0 · December 5, 2026

Initial data for stock vessels in Sea Power 0.9.3-261116. To regenerate the overlays after a game update, run `python scripts/generate-tram.py "<StreamingAssets/original>"` from the repository root.

In two Sacramento–Bunker Hill scenarios, the cruiser began one round short in each of three stores. Standard UNREP replaced the SM-2. With TRAM enabled, the same queue also replaced the VLS Tomahawk and canister Harpoon. The supplier’s inventory decreased by one for each round delivered.
