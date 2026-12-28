"""Build the PolyScript and put only the files understood by PolyMod into the archive."""
from pathlib import Path
import argparse
import json
import struct
import subprocess
import zipfile

ROOT = Path(__file__).resolve().parent
MOD = ROOT / "mod"
ART = ROOT / "image"
CS = ROOT / "src"
TRIBE = "pllogistics"
PORTRAITS = {
    "pltexas": "texas_warrior.png",
    "pllappland": "lappland_warrior.png",
    "plcroissant": "croissant_warrior.png",
    "plexusiai": "exusiai_warrior_v4.png",
    "pllemuen": "lemuen_warrior.png",
    "plmostima": "mostima_warrior.png",
    "plsora": "sora_warrior.png",
    "plbison": "bison_warrior.png",
    "plemperor": "emperor_animal.png",
}
# Sprite key, source PNG, width in world units (height for the head), pivot.
LANDSCAPE = [
    ("head", "character/head.png", 0.21, [0.5, 0.5]),
    ("ground", "terrain/field.png", 0.966, [0.5, 0]),
    ("forest", "forest/forest.png", 0.71, [0.5, 0.40]),
    ("mountain", "Mountain/mountain.png", 0.94, [0.5, 0]),
    ("resourcegfx_fruit", "fruit/fruit.png", 0.29, [0.5, 0.30]),
    ("resourcegfx_crop", "crop/crop.png", 0.62, [0.5, 0.42]),
    ("farm", "crop/farm.png", 0.69, [0.5, 0.42]),
    ("animal", "animal/animal.png", 0.46, [0.5, 0.28]),
    # The game's achievement order is fixed. Align the center of each plinth to the tile.
    *[(f"monument{n}", f"monuments/{name}.png", width, [0.5, pivot])
      for n, (name, width, pivot) in enumerate((
          ("altar_of_peace", 0.65, 0.20), ("tower_of_wisdom", 0.60, 0.18),
          ("grand_bazaar", 0.71, 0.25), ("emperors_tomb", 0.69, 0.23),
          ("gate_of_power", 0.72, 0.26), ("park_of_fortune", 0.71, 0.25),
          ("eye_of_god", 0.64, 0.20)), 1)],
    *[(f"house_{n}", f"City/house_{n}.png", width, [0.5, 0])
      for n, width in ((1, 0.29), (2, 0.29), (3, 0.29), (4, 0.27), (5, 0.24), (7, 0.26))],
    ("roof", "City/roof.png", 0.23, [0.5, 0.39]),
]
# Only the prefab changes. The game still owns passengers, upgrade paths and stats.
SHIPS = {
    "scoutship": (0.59, 0.155),
    "bombership": (0.66, 0.155),
    "rammership": (0.63, 0.12),
    "juggernaut": (0.86, 0.13),
}


def dimensions(path):
    with path.open("rb") as f:
        header = f.read(24)
    if header[:8] != b"\x89PNG\r\n\x1a\n" or header[12:16] != b"IHDR" or len(header) != 24:
        raise ValueError(f"Invalid PNG: {path}")
    return struct.unpack(">II", header[16:24])


def part(sprite, y):
    return {"defaultSpriteName": sprite, "coordinates": [0, y], "tintable": False}


def assets():
    sprites, units, files = {}, [], {}

    def register(sprite, filename, size, pivot=(0.5, 0.5), *, height=False, outline=False, halo=False):
        path = ART / filename
        w, h = dimensions(path)
        files[f"sprites/{sprite}.png"] = path
        pixels = h if height else w
        sprites[sprite] = {"pixelsPerUnit": round(pixels / size), "pivot": pivot}
        if halo or outline:
            # The animal renderer scales the entire sprite down to 64% on the map.
            thickness, blur = (0.035, 0.033) if halo else (0.015, 0)
            if sprite in (f"animal_{TRIBE}", f"resourcegfx_fruit_{TRIBE}"):
                thickness, blur = 0.095, 0.07
            sprites[sprite + "_outline"] = {
                "spriteOrigin": {"name": sprite},
                "outline": {"thickness": max(1, round(pixels * thickness)),
                            "blur": round(pixels * blur)},
            }

    def prefab(unit, tribe, *parts):
        units.append({
            "skinnedKey": {"unitType": unit, "tribeType": tribe, "skinType": "default"},
            "headPositionMarker": parts[0]["defaultSpriteName"],
            "visualParts": list(parts),
        })

    for unit, filename in PORTRAITS.items():
        sprite = unit + "_body"
        giant = unit == "plemperor"
        register(sprite, "character/" + filename, 0.76 if giant else 0.54, height=True, halo=True)
        prefab(unit, "none", part(sprite, 0.31 if giant else 0.215))
        if not giant:
            register(unit + "_raft", f"naval/raft/{unit[2:]}.png", 0.56, halo=True)

    for key, filename, size, pivot in LANDSCAPE:
        register(f"{key}_{TRIBE}", filename, size, pivot, height=key == "head",
                 outline=key in ("head", "roof"),
                 halo=key in ("resourcegfx_fruit", "resourcegfx_crop", "animal"))

    for ship, (width, y) in SHIPS.items():
        sprite = "pl" + ship
        register(sprite, f"naval/{ship}.png", width, halo=True)
        prefab(ship, TRIBE, part(sprite, y))

    # Generic UI thumbnail. On the map each instance gets its own passenger and deck.
    prefab("transportship", TRIBE, part("head_" + TRIBE, 0.12), part("pltexas_raft", 0))

    sprites["polytaur_" + TRIBE] = {"spriteOrigin": {"name": "polytaur_xinxi", "originType": "Inner"}}
    return sprites, {"units": units}, files


def build(bepinex=None):
    args = ["dotnet", "build", str(CS / "PenguinLogistics.csproj"), "-c", "Release", "--nologo"]
    if bepinex:
        args.append(f"-p:BepInExDir={Path(bepinex).resolve()}")
    subprocess.run(args, cwd=ROOT, check=True)
    sprites, prefabs, files = assets()
    data = {p.name: json.loads(p.read_text(encoding="utf-8")) for p in MOD.glob("*.json")}
    patch = data["patch.json"]
    tribe = patch["tribeData"][TRIBE]
    names = set(PORTRAITS)
    if (names != set(patch["unitData"]) or names != set(tribe["unitOverrides"].values())
            or tribe["startingUnit"] not in names):
        raise ValueError("Units, unit overrides and sprites must match")
    for name in names:
        if "unit_names_" + name not in data["localization.json"]:
            raise ValueError(f"Missing localization for {name}")

    data.update({"sprites.json": sprites, "prefabs.json": prefabs})
    files["PenguinLogistics.dll"] = CS / "bin/Release/net6.0/PenguinLogistics.dll"
    files["music/Neon-Dispatch.wav"] = ROOT / "music/Neon-Dispatch.wav"
    output = ROOT / "dist/PenguinLogistics.polymod"
    output.parent.mkdir(exist_ok=True)
    temp = output.with_suffix(".tmp")
    with zipfile.ZipFile(temp, "w") as z:
        for name, obj in sorted(data.items()):
            z.writestr(zipfile.ZipInfo(name), json.dumps(obj, ensure_ascii=False, indent=2), zipfile.ZIP_DEFLATED)
        for name, path in sorted(files.items()):
            z.writestr(zipfile.ZipInfo(name), path.read_bytes(), zipfile.ZIP_DEFLATED)
    with zipfile.ZipFile(temp) as z:
        if z.testzip():
            raise ValueError("Corrupt mod archive")
    temp.replace(output)
    print(f"Built {output} ({len(names)} operators, {len(LANDSCAPE)} scenery and UI textures, "
          f"{len(SHIPS)} ships, {len(names) - 1} rafts)")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--bepinex", help="Use a local BepInEx directory with generated interop assemblies")
    build(parser.parse_args().bepinex)
