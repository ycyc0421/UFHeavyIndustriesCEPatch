"""Serial module builds and read-only checks of the full package consumed by qa/."""
import argparse
import ast
import fcntl
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import shlex
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

from check_package_xml import ROOT, MOD, check_xml, require

PACKAGE = "rimdev.ufhi.ce17"
PROBE = "rimdev.ufhi.test"
BUILD = {
    "UFHICE.NativeArms": ["bash", "tools/build.sh"],
    "UFHI.Arms": ["bash", "modules/Arms/build.sh"],
    "UFHI.Gear": ["bash", "modules/Gear/build.sh"],
    "UFHI.Shields": ["dotnet", "build", "modules/Shields/UFHI.Shields.csproj", "-c", "Release", "-warnaserror"],
    "UFHI.Turrets": ["python3", "-B", "modules/Turrets/build.py"],
}
DLLS = {f"Assemblies/{module}.dll" for module in BUILD}
DEFS = {"Defs/UFHICE_NativeAmmo.xml", "Defs/Arms/Ammo.xml", "Defs/Turrets/AmmoSets.xml"}
PATCHES = {
    "Patches/Laser.xml", "Patches/UFHICE_NativeArms.xml",
    "Patches/Arms/Projectiles.xml", "Patches/Arms/Support.xml", "Patches/Arms/Weapons.xml",
    "Patches/Gear/Apparel.xml", "Patches/Gear/AreaManeuvers.xml",
    "Patches/Gear/Mechanoids.xml", "Patches/Gear/Melee.xml", "Patches/Gear/WeaponTools.xml",
    "Patches/Shields/ATField.xml", "Patches/Turrets/Feeds.xml", "Patches/Turrets/Projectiles.xml",
}
EXPECTED = DLLS | DEFS | PATCHES | {"About/About.xml"}
# Harmony's PatchClassProcessor also resolves auxiliary methods by name.
# These are the intentional dynamic target selectors in the five assemblies.
TARGET_SELECTORS = {
    "UFHICE.NativeArms": {"Fire::TargetMethods", "SettingsBridge::TargetMethod"},
    "UFHI.Arms": {"BeforeWarmup::TargetMethod", "Magazine::TargetMethods", "Settings::TargetMethod",
                  "JetImpact::TargetMethods", "BackpackTracking::TargetMethods"},
    "UFHI.Turrets": {"LaserAds::TargetMethods", "TurretSettings::TargetMethod"},
}
SRA_BRIDGES = {"UFHICE.NativeArms": "GuidedArmor", "UFHI.Arms": "SraArmor", "UFHI.Turrets": "SpecialArmor"}


def inventory(folder):
    require(folder.is_dir() and not folder.is_symlink(), f"invalid package directory: {folder}")
    files = {}
    for path in sorted(folder.rglob("*")):
        require(not path.is_symlink(), f"symlink in package: {path}")
        if path.is_dir():
            continue
        require(path.is_file(), f"non-regular file: {path}")
        files[path.relative_to(folder).as_posix()] = sha256(path.read_bytes()).hexdigest()
    return files


def check_layout(files):
    missing = sorted(EXPECTED - files.keys())
    extra = sorted(files.keys() - EXPECTED)
    require(not missing and not extra, f"full package mismatch: missing={missing}, unexpected={extra}")


def manifest(files):
    # Full QA copies this directory and binds its private snapshot after its four dependencies.
    complete = files.keys() == EXPECTED
    return {
        "scope": "full-mod" if complete else "invalid-layout",
        "source": str(MOD),
        "runner": "qa/run.py",
        "development_package_mounts": {
            "baseline": [],
            "patched": [{"package": PACKAGE, "snapshot": "patched", "read_only": True,
                         "target": "/game/Mods/mod4"}] if complete else [],
        },
        "missing": sorted(EXPECTED - files.keys()),
        "unexpected": sorted(files.keys() - EXPECTED),
        "patch_fingerprint": sha256(json.dumps(files, sort_keys=True).encode()).hexdigest(),
        "patch": files,
    }


def check_report(files, report):
    check_layout(files)
    require(isinstance(report, dict), "expected QA summary object")
    actual = report.get("patch")
    require(isinstance(actual, dict), "QA report lacks patch snapshot")
    diff = sorted(k for k in files.keys() | actual.keys() if k not in files or files[k] != actual.get(k))
    require(not diff, f"QA snapshot mismatch: {diff}")
    require(report.get("result") == "AUTOMATED_CHECKS_OK_REVIEW_DELTAS" and report.get("clean") is True,
            f"QA incomplete or unsuccessful: {report.get('result')}")
    modes = ("load", "map", "map-off")
    if report.get("mode") == "suite":
        phases = report.get("phases")
        require(isinstance(phases, dict) and phases.keys() == set(modes), "incomplete QA suite")
        snapshot = report.get("snapshot", {}).get("copy")
        require(snapshot, "missing suite snapshot")
        for mode in modes:
            phase = phases[mode]
            require(isinstance(phase, dict) and phase.get("mode") == mode and
                    phase.get("snapshot", {}).get("copy") == snapshot, f"QA suite mismatch: {mode}")
            check_report(files, phase)
        return
    require(report.get("mode") in modes, "not a paired QA report")
    before = report.get("baseline", {}).get("packages")
    after = report.get("patched", {}).get("packages")
    expected = [ET.parse(folder / "About/About.xml").findtext("packageId").strip().lower()
                for folder in qa_dependencies()]
    require(before == [*expected, PROBE] and after == [*expected, PACKAGE, PROBE],
            "QA baseline/patched package order mismatch")
    print(f"{report['mode']}: QA patch hashes and package lists match. Review QA deltas separately.")


def qa_dependencies():
    workshop = Path.home() / ".local/share/Steam/steamapps/workshop/content/294100"
    expansions = "Core Royalty Ideology Biotech Anomaly Odyssey".split()
    return [workshop / "2009463077", *(ROOT / "game/Data" / name for name in expansions),
            workshop / "3565275325", ROOT / "upstream/CombatExtended", ROOT / "upstream/UFHI"]


def sources(module):
    folder = "Source/NativeArms" if module == "UFHICE.NativeArms" else "modules/" + module.split(".")[1]
    paths = sorted((ROOT / folder).glob("*.cs"))
    require(paths, f"{module}: no sources at {folder}")
    return paths


def check_paths():
    for tool in ("bash", "dotnet", "python3", "xmllint", "ilspycmd"):
        path = shutil.which(tool)
        require(path, f"missing tool: {tool}")
        print(tool, path)
    sdks = subprocess.check_output(["dotnet", "--list-sdks"], text=True)
    compilers = [Path(base) / version / "Roslyn/bincore/csc.dll"
                 for version, base in re.findall(r"^(10\.\S+) \[(.+)\]$", sdks, re.M)]
    require(compilers and all(p.is_file() for p in compilers), "missing .NET 10 SDK / Roslyn")
    workshop = Path.home() / ".local/share/Steam/steamapps/workshop/content/294100"
    harmony = "2009463077/1.7/Assemblies/0Harmony.dll"
    sra = "3565275325/1.7/Assemblies/SRALib.dll"
    configured = Path(os.environ.get("RIMWORLD_WORKSHOP") or workshop)
    gear = Path(os.environ.get("GEAR_CSC") or "/usr/share/dotnet/sdk/10.0.116/Roslyn/bincore/csc.dll")
    print("Roslyn", *compilers, "Gear", gear)
    paths = [
        gear, workshop / harmony, workshop / sra, configured / harmony, configured / sra,
        Path(os.environ.get("GEAR_SRA") or configured / sra),
        Path(os.environ.get("GEAR_HARMONY") or configured / harmony),
        Path("upstream/CombatExtended/Assemblies/CombatExtended.dll"),
        Path("upstream/UFHI/1.7/Assemblies/KT_Weapon_Adjustment.dll"),
        Path("upstream/UFHI/1.7/Assemblies/ElectromagneticCannon.dll"),
        Path("upstream/UFHI/1.7/Assemblies/TurbojetBackpack.dll"),
        Path("tools/check_lasers.py"), Path("modules/Arms/check.py"),
        Path("qa/run.py"), Path("qa/live.py"), Path("qa/evidence.py"), Path("qa/targets.txt"),
        Path("qa/snapshot.py"),
    ]
    paths.extend(Path("game") / (name + ".dll") for name in (
        "System.Private.CoreLib", "System.Runtime", "System.Collections", "System.Linq",
        "System.Reflection.Emit", "System.Reflection.Emit.ILGeneration", "System.Reflection.Primitives",
        "System.Reflection.Emit.Lightweight", "System.Text.RegularExpressions", "mscorlib", "netstandard",
        "Assembly-CSharp", "UnityStubs", "Waylith.UnityCompat", "Waylith", "Brutal.Core.Maths"))
    paths.extend(folder / "About/About.xml" for folder in qa_dependencies())
    for module, command in BUILD.items():
        inputs = sources(module)
        print(f"{module} ({len(inputs)} C# files) =>", shlex.join(command))
        if command[0] == "bash":
            script = (ROOT / command[1]).read_text()
            for path in inputs:
                require(str(path.relative_to(ROOT)) in script, f"check {command[1]} for {path.name}")
        paths.extend(Path(arg) for arg in command if arg.endswith((".py", ".csproj", ".sh")))
    # Read declarations only. Importing the QA entry point is outside this tool's remit.
    evidence = (ROOT / "qa/evidence.py").read_text()
    for group in ("LOAD_SOURCES", "MAP_SOURCES"):
        source_list = re.search(rf"^{group}\s*=\s*\[([^\]]+)\]", evidence, re.M)
        require(source_list, f"review QA source paths: {group}")
        refs = re.findall(r'(ROOT|QA)\s*/\s*"([^"]+\.cs)"', source_list[1])
        require(refs and len(refs) == source_list[1].count(".cs"), f"unrecognized {group}")
        paths.extend(Path("qa" if base == "QA" else ".") / name for base, name in refs)
    missing = sorted({str(p) for p in paths if not (ROOT / p).is_file()})
    require(not missing, f"missing build or QA inputs: {missing}")


def required_hooks():
    # Parse the offline contract without importing QA or running any of its code.
    tree = ast.parse((ROOT / "qa/evidence.py").read_text())
    for node in tree.body:
        if isinstance(node, ast.Assign) and any(isinstance(t, ast.Name) and t.id == "REQUIRED_HOOKS"
                                                for t in node.targets):
            hooks = ast.literal_eval(node.value)
            require(hooks.keys() == BUILD.keys(), "QA hook modules differ from the full package")
            return hooks
    raise ValueError("missing QA hook declarations")


def check_callbacks(module, il, hooks):
    methods = re.findall(r"// end of method (\S+)", il)
    require(methods, f"{module}: cannot read IL method declarations")
    auxiliary = [m for m in methods if m.endswith(("::Prepare", "::Cleanup", "::TargetMethod", "::TargetMethods"))]
    require(sorted(auxiliary) == sorted(TARGET_SELECTORS.get(module, ())),
            f"{module}: review Harmony auxiliary names: {auxiliary}")
    owner = PACKAGE + "." + module.split(".")[-1].lower()
    require(f'ldstr "{owner}"' in il, f"{module}: missing Harmony owner {owner}")
    for _, _, callback in hooks:
        owner_type, name = callback.rsplit(".", 1)
        method = owner_type.split("+")[-1] + "::" + name
        require(methods.count(method) == 1, f"{module}: missing or ambiguous QA callback {callback}")
    if module in SRA_BRIDGES:
        bridge = SRA_BRIDGES[module]
        block, end, _ = il.partition("// end of class " + module + "." + bridge + "\n")
        body = block.rsplit("\n.class ", 1)[-1]
        require(end and methods.count(bridge + "::Transpiler") == 1 and
                body.count("ArmorUtilityCE::GetAfterArmorDamage(") == 1 and
                body.count("ArmorUtility::GetPostArmorDamage(") == int(module == "UFHI.Arms"),
                f"{module}: review SRA armor routing")
        require('ldstr "KT_Setting.SimpleClass+Ado"' in il and 'ldstr "Doing"' in il and
                all(f"Settings_KT::Weapon_Patch{i}_KT" in il for i in (5, 6, 7)),
                f"{module}: review UFHI weapon settings bridge")
    print(f"{module}: {len(hooks)} QA callback declarations, Harmony auxiliary names {sorted(auxiliary)}")


def check_types():
    types = set()
    required = set()
    hooks = required_hooks()
    for module in BUILD:
        dll = MOD / "Assemblies" / f"{module}.dll"
        output = subprocess.check_output(["ilspycmd", "--disable-updatecheck", "-l", "c", dll], text=True)
        classes = set(re.findall(r"^Class (UFHI(?:CE)?\.\S+)", output, re.M))
        require(classes and all(c.startswith(module + ".") for c in classes),
                f"{dll.name}: unexpected module namespace")
        types.update(classes)
        il = subprocess.check_output(["ilspycmd", "--disable-updatecheck", "--ilcode", dll], text=True)
        check_callbacks(module, il, hooks[module])
        # Include all top-level classes, including the partial shield bridge.
        for source in sources(module):
            names = re.findall(r"^\s*(?:internal|public) (?:(?:static|sealed|partial|abstract) )*class (\w+)",
                               source.read_text(), re.M)
            required.update(module + "." + name for name in names)
    for path in DEFS | PATCHES:
        tree = ET.parse(MOD / path)
        for node in tree.iter():
            for value in [node.text or "", *node.attrib.values()]:
                if value.strip().startswith(("UFHI.", "UFHICE.")):
                    required.add(value.strip())
    require(required <= types, f"missing DLL classes: {sorted(required - types)}")
    print(f"{len(BUILD)} DLL namespaces, {len(required)} source/XML types OK", flush=True)


def verify(files):
    check_layout(files)
    about = ET.parse(MOD / "About/About.xml")
    require(about.findtext("packageId") == PACKAGE, "unexpected packageId")
    dependencies = {"brrainz.harmony", "dizhuan.sralib", "kindseal.lol", "ceteam.combatextended"}
    for path in ("loadAfter/li", "modDependencies/li/packageId"):
        missing = dependencies - {li.text.strip().lower() for li in about.findall(path)}
        require(not missing, f"missing {path}: {sorted(missing)}")
    check_types()
    failed = []
    for command in (["tools/check_lasers.py", "--il"], ["modules/Arms/check.py"]):
        if subprocess.run(["python3", "-B", *command], cwd=ROOT).returncode:
            failed.append(command[0])
    check_xml()
    require(not failed, f"failed checks: {failed}")
    require(inventory(MOD) == files, "mod/ changed during verification; repeat after edits finish")
    print("Full mod static checks passed")


def run(args):
    if args.action == "plan":
        check_paths()
        return
    if args.action == "build":
        check_paths()
        # Missing build products are normal on a fresh checkout. Reject foreign files before writing.
        unexpected = inventory(MOD).keys() - EXPECTED
        require(not unexpected, f"unexpected package files: {sorted(unexpected)}")
        for module, command in BUILD.items():
            print("+", shlex.join(command), flush=True)
            subprocess.run(command, cwd=ROOT, check=True)
            require((MOD / "Assemblies" / f"{module}.dll").is_file(), f"{module}: missing DLL")
    files = inventory(MOD)
    if args.action == "manifest":
        print(json.dumps(manifest(files), ensure_ascii=False, indent=2))
        check_layout(files)
        return
    for name, digest in files.items():
        print(digest, name)
    if args.action == "check":
        check_paths()
    if args.qa_summary:
        check_report(files, json.loads(args.qa_summary.read_text()))
    sys.stdout.flush()
    verify(files)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("plan", "build", "check", "manifest"))
    parser.add_argument("--full-mod", required=True, action="store_true",
                        help="select all of mod/ as QA's read-only patched input")
    parser.add_argument("--qa-summary", type=Path, help="compare an existing QA summary.json during check")
    args = parser.parse_args()
    if args.qa_summary and args.action != "check":
        parser.error("--qa-summary requires check")
    fd = os.open(ROOT, os.O_RDONLY | os.O_DIRECTORY)
    try:
        fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
        run(args)
    except BlockingIOError:
        sys.exit("another integration command is active")
    except (OSError, KeyError, ValueError, ET.ParseError, subprocess.CalledProcessError) as exc:
        sys.exit(f"integration failed: {exc}")
    finally:
        os.close(fd)


if __name__ == "__main__":
    main()
