"""Generate Sea Power's optional TRAM overlays from the installed original INIs."""

import argparse
import re
from pathlib import Path


def sections(path):
    result = {}
    fields = {}
    for line in path.read_text(encoding="utf-8-sig", errors="replace").splitlines():
        line = line.split("//", 1)[0].strip()
        if header := re.match(r"^\[([^\]]+)\]", line):
            fields = result.setdefault(header[1], {})
        elif value := re.match(r"^(\w+)\s*=\s*(.*)$", line):
            fields[value[1].lower()] = value[2].strip()
    return result


def receiver(ship, weapons):
    changes = {}
    for section, fields in ship.items():
        kind = fields.get("type", "").lower()
        if "associatedmagazine" in fields or not fields.get("ammunition"):
            continue
        if kind in {"missile", "torpedo", "rbu", "noisemaker"}:
            if fields.get("reloadablewithoutmagazine", "").lower() != "true":
                changes[section] = {"ReloadableWithoutMagazine": "True"}
        elif kind in {"gun", "chaff", "ciws"}:
            system = weapons[fields["systemname"].lower()]
            rounds = system.get("roundsloaded", "0")
            if kind == "ciws":
                rounds = fields.get("roundsloaded", rounds)
            if int(rounds) <= 0:
                continue
            magazine = f"TRAMMagazine_{section}"
            changes[section] = {"AssociatedMagazine": magazine}
            changes[magazine] = {"NumberOfAmmunitionTypes": 1, "Ammunition1": fields["ammunition"],
                                 "Ammunition1_Count": rounds}
            if collider := fields.get("collider"):
                changes[magazine]["Collider"] = collider
    return changes


def generate(original, output):
    weapons = {s.lower(): f for s, f in sections(original / "systems/weapons.ini").items()}
    ammo = {p.stem.lower(): sections(p).get("General", {}) for p in (original / "ammunition").glob("*.ini")}
    cargo = set()
    overlays = {}
    for path in sorted((original / "vessels").glob("*.ini")):
        ship = sections(path)
        for fields in ship.values():
            for key, value in fields.items():
                if not re.fullmatch(r"ammunition\d*", key):
                    continue
                if value.startswith("DateBased_"):
                    alternatives = ship.get("WeaponSystems", {}).get(value.lower(), "").split("|")
                    cargo.update(ref.lower().strip() for item in alternatives
                                 if (ref := item.partition(",")[2]).lower().strip() in ammo)
                elif value.lower() in ammo:
                    cargo.add(value.lower())
        overlays[path.name] = receiver(ship, weapons)

    overlays["usn_cg_bunker_hill.ini"]["UNREP"] = {"HypotheticalReloads": "True"}
    cargo.discard("usn_rim-66h")  # Already aboard the two baseline UNREP suppliers.
    for supplier in ("usn_ae_kilauea.ini", "usn_aoe_sacramento.ini"):
        overlays[supplier]["SupplySystems"] = {"NumberOfSupplySystems": 2}
        supply = {"SystemName": "TRAM ammunition cargo", "Collider": "coll_collider", "UNREPAmmoByReference": "True",
                  "NumberOfAccountableAmmunitionCategories": len(cargo)}
        for index, reference in enumerate(sorted(cargo), 1):
            supply[f"AccountableAmmunitionCategory_{index}"] = f"{reference},100"
        overlays[supplier]["SupplySystem2"] = supply

    output.mkdir(parents=True, exist_ok=True)
    for name, overlay in overlays.items():
        if overlay:
            lines = [f"#!extend vessels/{name}"]
            for section, fields in overlay.items():
                lines.extend(["", f"[{section}]", *(f"{k}={v}" for k, v in fields.items())])
            (output / f"{Path(name).stem}_tram.ini").write_text("\n".join(lines) + "\n", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("original", type=Path)
    parser.add_argument("--output", type=Path, default=Path(__file__).resolve().parents[1] / "content/workshop/tram/unit_extensions")
    args = parser.parse_args()
    generate(args.original, args.output)
