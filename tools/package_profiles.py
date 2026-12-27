"""Offline package order for integration. No QA imports or player configuration."""
import ast
import os
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
MOD = ROOT / "mod"
WORKSHOP = Path(os.environ.get("RIMWORLD_WORKSHOP") or
                Path.home() / ".local/share/Steam/steamapps/workshop/content/294100")
PACKAGE = "rimdev.ufhi.ce17"
UFPC = "kindseal.ufpc"
DRAGOON = "kindseal.mobiledragoon"
UFLI = "kindseal.ufli"
CORE_MODS = ("brrainz.harmony", "dizhuan.sralib", "ceteam.combatextended", "kindseal.lol")
EXPANSIONS = (UFPC, "aoba.framework", "aoba.exosuit.framework", "aoba.deadmanswitch.core",
              "aoba.deadmanswitch.mobiledragoon", DRAGOON)
DLC = ("Core", "Royalty", "Ideology", "Biotech", "Anomaly", "Odyssey")
# The 1.7 MobileDragoon load list explicitly includes its 1.6 data and CE patch.
PROFILE_INPUTS = {
    "brrainz.harmony": ("1.7/Assemblies/0Harmony.dll",),
    "dizhuan.sralib": ("1.7/Assemblies/SRALib.dll",),
    "ceteam.combatextended": ("Assemblies/CombatExtended.dll", "Defs/Ammo"),
    "kindseal.lol": ("1.7/Defs", "1.7/Odyssey/Defs"),
    UFPC: ("1.7/Defs", "1.7/Assemblies/UFPC.dll", "1.7/Assemblies/ClMapRuntime.dll"),
    "aoba.framework": ("1.7/Assemblies/Fortified.dll", "1.7/CE/Assemblies/FortifiedCE.dll"),
    "aoba.exosuit.framework": ("1.7/Assemblies/Exosuit.dll", "1.7/CE/Assemblies/Exosuit_CE.dll"),
    "aoba.deadmanswitch.core": ("1.7/Assemblies/DMS.dll",),
    "aoba.deadmanswitch.mobiledragoon": ("1.6/Defs/Base_Defs/Base.xml", "1.6/CE/Patches/CE_Frames.xml"),
    DRAGOON: ("Defs",),
    UFLI: ("1.7/Defs", "1.7/Assemblies/UFLIFB.dll"),
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def profile_options(parser):
    parser.add_argument("--profile", choices=("core11", "full17", "both"), default="both",
                        help="validate the selected package order and XML branches (default: both)")
    parser.add_argument("--with-ufli", action="store_true",
                        help="also require and check full17 with the optional furniture provider")


def package_paths(profile, with_ufli=False):
    require(profile in ("core11", "full17"), f"unknown profile: {profile}")
    require(not with_ufli or profile == "full17", "--with-ufli requires full17 or both")
    # Keep the ordering and Workshop IDs in sync with the actual matrix entry point.
    tree = ast.parse((ROOT / "qa/matrix.py").read_text())
    mapping = next((ast.literal_eval(n.value) for n in tree.body if isinstance(n, ast.Assign)
                    and any(isinstance(t, ast.Name) and t.id == "WORKSHOP" for t in n.targets)), {})
    require(tuple(mapping) == CORE_MODS + EXPANSIONS, "review package list in qa/matrix.py")
    paths = {"brrainz.harmony": WORKSHOP / mapping["brrainz.harmony"]}
    for name in DLC:
        suffix = "" if name == "Core" else "." + name.lower()
        paths["ludeon.rimworld" + suffix] = ROOT / "game/Data" / name
    paths["dizhuan.sralib"] = WORKSHOP / mapping["dizhuan.sralib"]
    paths["ceteam.combatextended"] = ROOT / "upstream/CombatExtended"
    paths["kindseal.lol"] = ROOT / "upstream/UFHI"
    if profile == "full17":
        paths.update((key, WORKSHOP / mapping[key]) for key in EXPANSIONS)
    if with_ufli:
        paths[UFLI] = WORKSHOP / "3651799915"
    paths[PACKAGE] = MOD
    return paths


def validate_profiles(profile, with_ufli):
    names = ("core11", "full17") if profile == "both" else (profile,)
    require(not with_ufli or "full17" in names, "--with-ufli requires full17 or both")
    profiles = {name: package_paths(name) for name in names}
    if with_ufli:
        profiles["full17+UFLI"] = package_paths("full17", True)
    for name, paths in profiles.items():
        order = list(paths)
        for index, (key, folder) in enumerate(paths.items()):
            about = ET.parse(folder / "About/About.xml")
            require(about.findtext("packageId", "").strip().lower() == key,
                    f"{name}: expected {key} at {folder}")
            for item in PROFILE_INPUTS.get(key, ()):
                path = folder / item
                available = path.is_file() and path.stat().st_size > 0 if path.suffix else path.is_dir()
                require(available, f"{name}: missing or empty dependency {key}/{item}")
            if key != "ludeon.rimworld":
                require("1.7" in [v.text.strip() for v in about.findall("supportedVersions/li")],
                        f"{name}: missing 1.7 support for {key}")
            for field in ("modDependencies/li/packageId", "loadAfter/li", "loadBefore/li"):
                ids = [item.text.strip().lower() for item in about.findall(field)]
                if field.startswith("modDependencies"):
                    require(set(ids) <= paths.keys(), f"{name}: {key} missing {set(ids) - paths.keys()}")
                    if key == PACKAGE:
                        require(sorted(ids) == sorted(CORE_MODS), "unexpected hard dependencies")
                if key == PACKAGE and field == "loadAfter/li":
                    require(sorted(ids) == sorted((*CORE_MODS, UFPC, DRAGOON)), "review loadAfter")
                for other in ids:
                    if other in paths:
                        expected = order[index + 1:] if field == "loadBefore/li" else order[:index]
                        require(other in expected, f"{name}: wrong order for {key} {field} {other}")
    return profiles
