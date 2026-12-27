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

from check_package_xml import FALLBACK, ORIGINAL, check_xml
from package_profiles import (DRAGOON, MOD, PACKAGE, ROOT, UFPC, UFLI, WORKSHOP, package_paths,
                              profile_options, require, validate_profiles)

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
    "Patches/Gear/Dragoon.xml", "Patches/Gear/UFPC.xml", "Patches/Compatibility/UFPC_Power.xml",
    "Patches/Shields/ATField.xml", "Patches/Turrets/Feeds.xml", "Patches/Turrets/Projectiles.xml",
}
EXPECTED = DLLS | DEFS | PATCHES | {"About/About.xml"}
# Harmony's PatchClassProcessor also resolves auxiliary methods by name.
# Require an exact set, including the explicit no-argument UFPC presence check.
HARMONY_AUXILIARIES = {
    "UFHICE.NativeArms": {"Fire::TargetMethods", "SettingsBridge::TargetMethod"},
    "UFHI.Arms": {"BeforeWarmup::TargetMethod", "Magazine::TargetMethods", "Settings::TargetMethod",
                  "JetImpact::TargetMethods", "BackpackTracking::TargetMethods"},
    "UFHI.Turrets": {"LaserAds::TargetMethods", "TurretSettings::TargetMethod"},
    "UFHI.Gear": {"AreaArmor::Prepare"},
}
SRA_BRIDGES = {"UFHICE.NativeArms": "GuidedArmor", "UFHI.Arms": "SraArmor",
               "UFHI.Turrets": "SpecialArmor", "UFHI.Gear": "AreaArmor"}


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
    # Paired load/map suites use the base configuration, independent of matrix profiles.
    return [folder for key, folder in package_paths("core11").items() if key != PACKAGE]


def sources(module):
    folder = "Source/NativeArms" if module == "UFHICE.NativeArms" else "modules/" + module.split(".")[1]
    paths = sorted((ROOT / folder).glob("*.cs"))
    require(paths, f"{module}: no sources at {folder}")
    return paths


def check_paths(profile, with_ufli):
    require(__debug__ and not os.environ.get("PYTHONOPTIMIZE"), "module checks require Python assertions")
    profiles = validate_profiles(profile, with_ufli)
    for name, paths in profiles.items():
        print(name, " -> ".join(paths))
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
    configured = WORKSHOP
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
    for ref in (harmony, sra):
        require((workshop / ref).read_bytes() == (configured / ref).read_bytes(),
                f"mixed module references: {ref}")


def check_hook_signature(il, original, signature):
    owner, method = original.rsplit(".", 1)
    block, end, _ = il.partition("// end of class " + owner + "\n")
    body = block.rsplit("\n.class ", 1)[-1]
    matches = re.findall(r"\s" + re.escape(method) + r" \(([^()]*)\) cil managed", body)
    require(end and len(matches) == 1, f"missing or ambiguous upstream target: {original}")
    args = re.sub(r"\[[^\]]+\]", "", matches[0]).replace("/", "+")
    args = args.replace("float32", "System.Single").replace("bool ", "System.Boolean ")
    actual = ",".join(arg.split()[-2] for arg in args.split(",") if arg.strip())
    require(actual == signature, f"{original}: QA expects ({signature}), installed ({actual})")


def required_hooks(profile):
    # Parse the offline contract without importing QA or running any of its code.
    tree = ast.parse((ROOT / "qa/evidence.py").read_text())
    tables = {t.id: ast.literal_eval(node.value) for node in tree.body if isinstance(node, ast.Assign)
              for t in node.targets if isinstance(t, ast.Name) and t.id in ("REQUIRED_HOOKS", "PROFILE_HOOKS")}
    hooks = tables["REQUIRED_HOOKS"]
    require(hooks.keys() == BUILD.keys(), "QA hook modules differ from the full package")
    gated = tables["PROFILE_HOOKS"]
    require({key: len(values) for key, values in gated.items()} == {PACKAGE: 1, UFPC: 1, DRAGOON: 3},
            "review QA profile hook coverage")
    paths = package_paths("core11" if profile == "core11" else "full17")
    providers = {"SRA": paths["dizhuan.sralib"] / "1.7/Assemblies/SRALib.dll",
                 "CombatExtended": paths["ceteam.combatextended"] / "Assemblies/CombatExtended.dll"}
    if DRAGOON in paths:
        providers["Exosuit"] = paths["aoba.exosuit.framework"] / "1.7/Assemblies/Exosuit.dll"
    assemblies = {}
    for package, entries in gated.items():
        if package not in paths:
            continue
        for module, original, callback, signature in entries:
            dll = providers[original.split(".")[0]]
            if dll not in assemblies:
                assemblies[dll] = subprocess.check_output(
                    ["ilspycmd", "--disable-updatecheck", "--ilcode", dll], text=True)
            check_hook_signature(assemblies[dll], original, signature)
            hooks[module].append(("transpiler", original, callback))
            print(f"{package}: {module}.{callback} -> {original}({signature})")
    return hooks


def check_callbacks(module, il, hooks):
    methods = re.findall(r"// end of method (\S+)", il)
    require(methods, f"{module}: cannot read IL method declarations")
    auxiliary = [m for m in methods if m.endswith(("::Prepare", "::Cleanup", "::TargetMethod", "::TargetMethods"))]
    require(sorted(auxiliary) == sorted(HARMONY_AUXILIARIES.get(module, ())),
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
    if module == "UFHI.Gear":
        prepare = body.partition("// end of method AreaArmor::Prepare")[0].rsplit(".method ", 1)[-1]
        require(re.search(r"static\s+bool Prepare \(\)", prepare) and 'ldstr "UFC_SA_cut"' in prepare
                and "Verse.DamageDef>::GetNamedSilentFail(string)" in prepare
                and "AreaArmor::IsUfpcCut(" in prepare and 'ldstr "Kindseal.UFPC"' in body
                and "get_PackageIdPlayerFacing()" in body
                and "DamageInfo::get_Tool()" in body and "isinst UFHI.Gear.Verb_MeleeAreaCE" in body,
                "Gear: review optional UFPC Harmony Prepare and melee hit guard")
        install = il.partition("// end of method DragoonSweep::Install")[0].rsplit(".method ", 1)[-1]
        require(methods.count("DragoonSweep::Install") == 1 and "call void UFHI.Gear.DragoonSweep::Install(" in il
                and install.count("HarmonyLib.Harmony::Patch(") == 3
                and all(f'ldstr "{name}"' in install for name in (
                    "KTMD_ENERGYSword", "KindSeal.MobileDragoon", "WG_HeavySweep", "Aoba.Exosuit.Framework",
                    "Exosuit.Verb_MeleeSweep", "DoSweep", "GetDeflectDamageInfo", "DoParry"))
                and all(methods.count("DragoonSweep::" + name) == 1 and f'ldstr "{name}"' in install
                        for name in ("TagSector", "SweepDeflection", "Riposte")),
                "Gear: review conditional Exosuit sweep, deflection and riposte hooks")
    elif module in SRA_BRIDGES:
        require('ldstr "KT_Setting.SimpleClass+Ado"' in il and 'ldstr "Doing"' in il and
                all(f"Settings_KT::Weapon_Patch{i}_KT" in il for i in (5, 6, 7)),
                f"{module}: review UFHI weapon settings bridge")
    print(f"{module}: {len(hooks)} QA callback declarations, Harmony auxiliary names {sorted(auxiliary)}")


def check_types(profile):
    types = set()
    required = set()
    hooks = required_hooks(profile)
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


def check_light_provider(dll, component):
    output = subprocess.check_output(["ilspycmd", "--disable-updatecheck", "-l", "c", dll], text=True)
    require(f"Class {component}" in output.splitlines(), f"{dll.name}: missing {component}")


def verify(files, profile, with_ufli):
    check_layout(files)
    check_xml(profile, with_ufli)
    if profile != "core11":
        check_light_provider(WORKSHOP / "3565275325/1.7/Assemblies/SRALib.dll", FALLBACK)
    if with_ufli:
        check_light_provider(package_paths("full17", True)[UFLI] / "1.7/Assemblies/UFLIFB.dll", ORIGINAL)
    check_types(profile)
    failed = []
    for command in (["tools/check_lasers.py", "--il"], ["modules/Arms/check.py"]):
        if subprocess.run(["python3", "-B", *command], cwd=ROOT).returncode:
            failed.append(command[0])
    require(not failed, f"failed checks: {failed}")
    after = inventory(MOD)
    changed = sorted(k for k in files.keys() | after.keys() if files.get(k) != after.get(k))
    require(not changed, f"mod/ changed during verification: {changed}; repeat after edits finish")
    print(f"Full mod static checks passed: {profile}, additional UFLI={with_ufli}")


def run(args):
    if args.action != "manifest":
        check_paths(args.profile, args.with_ufli)
        if args.action == "plan":
            return
    if args.action == "build":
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
    if args.qa_summary:
        check_report(files, json.loads(args.qa_summary.read_text()))
    sys.stdout.flush()
    verify(files, args.profile, args.with_ufli)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("plan", "build", "check", "manifest"))
    parser.add_argument("--full-mod", required=True, action="store_true",
                        help="select all of mod/ as QA's read-only patched input")
    parser.add_argument("--qa-summary", type=Path, help="compare an existing QA summary.json during check")
    profile_options(parser)
    args = parser.parse_args()
    if args.action == "manifest" and (args.profile != "both" or args.with_ufli):
        parser.error("manifest inventories files only; select profiles for plan, build or check")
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
