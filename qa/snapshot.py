"""Freeze a run's complete development package, dependency mods and probe sources."""
from hashlib import sha256
import json
import os
from pathlib import Path
import shutil

from evidence import CATALOGUE, NATIVE, QA, ROOT, TARGETS, require
from guard import check_cancel

APPROVED_PATCH = "55450262643a8f9f078ef2a2d19ad8488ec9136f59d3f86a747925687538600f"
MATRIX_PATCH = "bba14b5ac6779e33498fabc40889ac459ef10574e1beb6751e4afe38288c1a46"
MODULES = ("UFHICE.NativeArms", "UFHI.Arms", "UFHI.Gear", "UFHI.Shields", "UFHI.Turrets")
EXPECTED = {"About/About.xml", "Defs/UFHICE_NativeAmmo.xml", "Defs/Arms/Ammo.xml",
            "Defs/Turrets/AmmoSets.xml", "Patches/Laser.xml", "Patches/UFHICE_NativeArms.xml",
            "Patches/Arms/Projectiles.xml", "Patches/Arms/Support.xml", "Patches/Arms/Weapons.xml",
            "Patches/Gear/Apparel.xml", "Patches/Gear/AreaManeuvers.xml", "Patches/Gear/Mechanoids.xml",
            "Patches/Gear/Melee.xml", "Patches/Gear/WeaponTools.xml", "Patches/Shields/ATField.xml",
            "Patches/Turrets/Feeds.xml", "Patches/Turrets/Projectiles.xml",
            *(f"Assemblies/{module}.dll" for module in MODULES)}
EXTENDED = EXPECTED | {"Patches/Compatibility/UFPC_Power.xml", "Patches/Gear/Dragoon.xml",
                       "Patches/Gear/UFPC.xml"}


def digest(path):
    with path.open("rb") as stream:
        h = sha256()
        for data in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(data)
        return h.hexdigest()


def fingerprint(files):
    return sha256(json.dumps(files, sort_keys=True).encode()).hexdigest()


def tree(folder):
    require(folder.is_dir() and not folder.is_symlink(), "invalid directory " + str(folder))
    for base, folders, files in os.walk(folder, onerror=raise_error):
        check_cancel()
        for name in folders:
            require(not (Path(base) / name).is_symlink(), "symlink in input " + name)
        for name in files:
            path = Path(base) / name
            require(not path.is_symlink() and path.is_file(), "invalid input " + str(path))
            yield path


def raise_error(error):
    raise error


def inventory(folder):
    return {str(p.relative_to(folder)): digest(p) for p in tree(folder)}


def inputs(mods, extra=()):
    for name, folder in [("mod", ROOT / "mod"), *[(f"dep{i}", m.resolve()) for i, m in enumerate(mods)]]:
        for path in tree(folder):
            yield name + "/" + str(path.relative_to(folder)), path
    for path in [*QA.glob("*.cs"), QA / "targets.txt", *(ROOT / "tools").glob("*Probe.cs"), CATALOGUE,
                 ROOT / "integration-manifest.json", *extra]:
        require(path.is_file() and not path.is_symlink(), "invalid probe source")
        yield str(path.relative_to(ROOT)), path


def validate_layout(patch, pin):
    expected = EXPECTED if pin in (APPROVED_PATCH, MATRIX_PATCH) else EXTENDED
    require(patch.keys() == expected, "full package mismatch " + str(patch.keys() ^ expected))


def freeze(folder, mods, report, out, *, extra=()):
    import re

    paths = dict(inputs(mods, extra))
    before = {name: digest(p) for name, p in paths.items()}
    patch = {name[4:]: value for name, value in before.items() if name.startswith("mod/")}
    pin = (report.get("requested_patch", MATRIX_PATCH)
           if report.get("mode") in ("matrix-prepare", "matrix-run") else APPROVED_PATCH)
    validate_layout(patch, pin)
    for name, src in paths.items():
        check_cancel()
        dest = folder / name
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(src, dest)
        dest.chmod(0o400)
    copy = inventory(folder)
    after = {name: digest(p) for name, p in inputs(mods, extra)}
    report["snapshot"] = dict(before=fingerprint(before), copy=fingerprint(copy), after=fingerprint(after),
                              files=len(copy))
    require(before == copy == after, "source changed during freeze")
    manifest_path = folder / "integration-manifest.json"
    manifest = json.loads(manifest_path.read_text())
    report.update(manifest_sha256=copy[manifest_path.name], patch_fingerprint=fingerprint(patch))
    shutil.copyfile(manifest_path, out / manifest_path.name)
    require(report["patch_fingerprint"] == manifest["patch_fingerprint"] == pin
            and patch == manifest["patch"], "unapproved package or stale manifest")
    require(manifest["source"] == str(ROOT / "mod") and manifest["scope"] == "full-mod"
            and manifest["runner"] == "qa/run.py" and manifest["missing"] == manifest["unexpected"] == []
            and manifest["development_package_mounts"] == {"baseline": [], "patched": [
                dict(package="rimdev.ufhi.ce17", snapshot="patched", read_only=True, target="/game/Mods/mod4")
            ]}, "integration scope or mounts")
    report["patch"] = patch
    report["modules"] = {Path(p).name: v for p, v in patch.items() if p.endswith(".dll")}
    report["probe_sources"] = {p: v for p, v in copy.items() if p.startswith(("qa/", "tools/"))}
    (out / "snapshot.json").write_text(json.dumps(copy, sort_keys=True, indent=2) + "\n")
    require(copy["tools/native_arms.py"] == report["catalogue_sha256"], "changed catalogue")
    catalogue = (folder / "tools/native_arms.py").read_text()
    require(dict(re.findall(r"^    Gun\('([^']+)', '([^']+)'", catalogue, re.M)) == NATIVE, "wrong catalogue")
    require([s.split() for s in (folder / "qa/targets.txt").read_text().splitlines()] == TARGETS, "changed targets")
    for name, value in copy.items():
        if name.startswith("qa/"):
            require(report["qa_sha256"][name.removeprefix("qa/")] == value, "changed QA source " + name)
    return [folder / f"dep{i}" for i in range(len(mods))]
