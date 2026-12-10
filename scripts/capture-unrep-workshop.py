"""Capture the real UNREP Workshop gallery from Sea Power's main menu."""
import argparse
from contextlib import contextmanager
import json
import os
import subprocess
import tempfile
import time
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
SUPPLIER = "Taskforce1Vessel1"


def cli(*args):
    result = subprocess.run([options.cli, *map(str, args), "--json"], capture_output=True, text=True, encoding="utf-8")
    if result.returncode:
        raise RuntimeError(f"{args[0]}: {result.stderr.strip() or result.stdout.strip()}")
    return json.loads(result.stdout)


def control(query):
    ui = cli("wait-control", "--where", query, "--timeout", 12)
    return ui["snapshot"], ui["results"][0]


def action(query, verb="click", *args, checked=None):
    snapshot, row = control(query)
    if checked is None or row["isChecked"] != checked:
        cli(verb, "--snapshot", snapshot, "--id", row["id"], *args)


def named(name):
    return f'Name == "{name}"'


def tab(label):
    action(f'Type == "RadioButton" && Text == "{label}"', checked=True)


def menu_shot(name, anchor):
    snapshot, row = control(named(anchor))
    ancestors = cli("details", "--snapshot", snapshot, "--id", row["id"], "--depth", 0)["ancestors"]
    window = next(node for node in ancestors if node["type"] == "SeapowerUI.Window")
    canvas = next(node for node in ancestors if node["name"] == "OverlayCanvasNew")
    values = window["localValues"]
    x, y = values["Window.XProperty"], values["Window.YProperty"]
    w, h = (window["layout"][key] for key in ("ActualWidth", "ActualHeight"))
    # The tactical UI tree can become available before the loading artwork fades.
    deadline = time.monotonic() + 30
    while time.monotonic() < deadline:
        frame = Path(cli("screenshot")["path"])
        try:
            with Image.open(frame) as image:
                scale = image.width / canvas["layout"]["ActualWidth"]
                box = tuple(round(n * scale) for n in (x, y, x + w, y + h))
                if box[0] < -2 or box[1] < -2 or box[2] > image.width + 2 or box[3] > image.height + 2:
                    raise RuntimeError("Move the Unit Status window fully on screen and rerun capture.")
                panel = image.crop(box).convert("RGB")
                sample = panel.resize((150, 100), Image.Resampling.NEAREST)
                # Native panels have a flat charcoal background behind the controls.
                if any(count > 1500 and 20 <= min(rgb) and max(rgb) < 75 and max(rgb)-min(rgb) < 15
                       for count, rgb in sample.getcolors(15000)):
                    image.convert("RGB").save(staging / name, quality=96, subsampling=0)
                    return
        finally:
            frame.unlink(missing_ok=True)
        time.sleep(.5)
    raise RuntimeError(f"The {anchor} panel was present but never visible in the screenshot.")


def ship_shot(name, right, up, forward, yaw, pitch, distance, fov):
    cli("camera", "--ship", SUPPLIER, "--right", right, "--up", up, "--forward", forward,
        "--yaw", yaw, "--pitch", pitch, "--distance", distance, "--fov", fov)
    cli("screenshot", "--hide-hud", "--output", staging / name)


def wait_for_rig(log, events):
    expected = iter(events)
    wanted = next(expected)
    deadline = time.monotonic() + 90
    while time.monotonic() < deadline:
        for line in log:
            for event in set(events):
                if event in line:
                    if event != wanted:
                        raise RuntimeError(f"Expected {wanted!r} before {event!r}")
                    wanted = next(expected, None)
                    if wanted is None:
                        return
                    break
        time.sleep(.25)
    raise RuntimeError(f"Timed out waiting for {wanted!r}")


def alongside(log):
    start, ready = "Drew SuspendedHose", "Hose connected at receiver"
    wait_for_rig(log, [start, ready, start, ready])
    ship_shot("01-alongside.jpg", 30, 7, -10, 70, 42, 235, 50)
    ship_shot("02-between-ships.jpg", 46, 10, 0, 8, 13, 125, 49)
    ship_shot("03-hose-rig.jpg", 30, 11, 10, -145, 14, 62, 46)


def menus():
    cli("wait-sim", "--seconds", 10, "--timeout", 60)
    cli("pause")
    action('Name == "UnitStatusWindow" && Type == "ToggleButton"', checked=True)
    tab("Supplies")
    for name in ("EnableUnrep", "EnableVertrep"):
        action(named(name), checked=True)
    menu_shot("04-supplies.jpg", "SupplyInventory")
    tab("UNREP")
    action(named("UnrepReceiver"), "expand")
    menu_shot("05-unrep.jpg", "UnrepShipSupplies")
    tab("VERTREP")
    action(named("VertrepTabs"), "select", "--index", 0)
    action(named("VertrepAvailableHelicopters"), "select", "--index", 0)
    action(named("AssignVertrepHelicopter"))
    menu_shot("06-vertrep-helicopters.jpg", "VertrepHelicopters")
    action(named("VertrepTabs"), "select", "--index", 1)
    action(named("VertrepReceiver"), "expand")
    menu_shot("07-vertrep-transfers.jpg", "VertrepShipSupplies")


def ammunition(tram):
    cli("wait-sim", "--seconds", 5, "--timeout", 60)
    cli("pause")
    action('Name == "UnitStatusWindow" && Type == "ToggleButton"', checked=True)
    tab("Supplies")
    action(named("EnableUnrep"), checked=True)
    if tram:
        action(named("SupplySearch"), "set-text", "--text", "109")
        control('Type == "TextBlock" && Text.Contains("RGM-109C")')
        menu_shot("01-tram-ammunition.jpg", "SupplyInventory")
    else:
        action(named("SupplySearch"), "set-text", "--text", "pool/")
        control('Type == "TextBlock" && Text.Contains("Area-defense missiles")')
        menu_shot("10-ammunition-pools.jpg", "SupplyInventory")


@contextmanager
def mission(path):
    # load-scenario refuses to replace an active mission. Only unload our own scenario.
    cli("load-scenario", "--scenario", ROOT / path, "--confirm")
    try:
        deadline = time.monotonic() + 90
        while time.monotonic() < deadline:
            clock = cli("status")["time"]
            if clock["available"] and not clock["blocked"]:
                break
            time.sleep(.5)
        else:
            raise RuntimeError("Timed out waiting for the tactical view.")
        control('Name == "UnitStatusWindow" && Type == "ToggleButton"')
        cli("speed", 1)
        cli("resume")
        yield
    finally:
        if cli("status")["time"]["available"]:
            try:
                cli("camera-reset")
            finally:
                cli("cancel-scenario", "--confirm")
                cli("wait-for", "--text", "SCENARIOS", "--timeout", 45)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cli", default="seapower-cli")
    parser.add_argument("--output", type=Path)
    parser.add_argument("--group", choices=("all", "alongside", "menus", "astern", "pools", "tram"), default="all")
    options = parser.parse_args()
    if options.output is None:
        mod = "tram" if options.group == "tram" else "unrep"
        options.output = ROOT / "artifacts" / mod / "workshop"
    options.output.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=options.output) as directory:
        staging = Path(directory).resolve()
        player_log = Path(os.environ["USERPROFILE"]) / "AppData/LocalLow/Triassic Games/Sea Power/Player.log"
        if options.group in ("all", "alongside"):
            with player_log.open(encoding="utf-8", errors="replace") as log:
                log.seek(0, 2)
                with mission("docs/unrep/scenarios/workshop.ini"):
                    alongside(log)
        if options.group in ("all", "menus"):
            with mission("docs/unrep/scenarios/vertrep-receivers.ini"):
                menus()
        if options.group in ("all", "pools", "tram"):
            with mission("docs/unrep/scenarios/workshop.ini"):
                ammunition(options.group == "tram")
        if options.group in ("all", "astern"):
            with player_log.open(encoding="utf-8", errors="replace") as log:
                log.seek(0, 2)
                with mission("src/UNREP/scenarios/kazbek-astern.ini"):
                    cli("wait-sim", "--seconds", 10, "--timeout", 60)
                    ship_shot("09-stern-fairlead.jpg", 5, 4, -72, -22, 20, 34, 50)
                    wait_for_rig(log, ["Astern hose reached the receiving bow"])
                    ship_shot("08-astern.jpg", 0, 4, -129, 52, 24, 230, 48)
        for shot in sorted(staging.glob("*.jpg")):
            output = options.output / shot.name
            shot.replace(output)
            print(output)
