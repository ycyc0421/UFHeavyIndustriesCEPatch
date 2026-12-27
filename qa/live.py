"""Paired headless runs of a verified, frozen package through run.py only."""
from collections import Counter
import os
import uuid
from pathlib import Path
import shutil
from tempfile import TemporaryDirectory
import time
import xml.etree.ElementTree as ET

from evidence import QA, ROOT, CE, UF, LOAD_SOURCES, MAP_SOURCES, inspect_log, compare, require, check_hooks
from guard import MIB, MAX_FILE, GAME_FILE, serial, supervise, idle, children
from snapshot import MODULES, digest, fingerprint, freeze, inventory


PLAYER = ".config/unity3d/Ludeon Studios/RimWorld by Ludeon Studios/Logs/Player.log"
WORKSHOP = Path.home() / ".local/share/Steam/steamapps/workshop/content/294100"
MODS = [WORKSHOP / "2009463077", WORKSHOP / "3565275325",
        ROOT / "upstream/CombatExtended", ROOT / "upstream/UFHI"]
GAME = ROOT / "game"
EXPANSIONS = "Core Royalty Ideology Biotech Anomaly Odyssey".split()
SEQUENCE = ("load", "map", "map-off")


class MapFailure(ValueError):
    """Completed patched map with failed assertions, eligible for ammo-off diagnosis."""


def authorize(mode):
    # Live runs require a fresh release from the original user.
    raise PermissionError(f"{mode}: awaiting the original user's explicit release")


def sandbox(fd):
    return ["/usr/bin/bwrap", "--unshare-all", "--die-with-parent", "--new-session",
            "--sync-fd", str(fd), "--clearenv", "--setenv", "PATH", "/usr/bin",
            "--setenv", "HOME", "/work", "--setenv", "LANG", "C.UTF-8",
            "--ro-bind", "/usr", "/usr", "--symlink", "usr/bin", "/bin",
            "--symlink", "usr/lib", "/lib", "--symlink", "usr/lib", "/lib64",
            "--ro-bind", "/etc", "/etc", "--dev", "/dev", "--proc", "/proc",
            "--size", str(256 * MIB), "--tmpfs", "/tmp"]


def references(map_test, mods=MODS, game=GAME):
    refs = [game / (name + ".dll") for name in (
        "System.Private.CoreLib", "System.Runtime", "System.Collections", "System.Linq", "mscorlib", "netstandard",
        "Assembly-CSharp", "UnityStubs")]
    refs.extend([mods[2] / "Assemblies/CombatExtended.dll", mods[1] / "1.7/Assemblies/SRALib.dll",
                 mods[3] / "1.7/Assemblies/KT_Weapon_Adjustment.dll",
                 mods[0] / "1.7/Assemblies/0Harmony.dll"])
    if map_test:
        refs.extend([game / "System.Text.RegularExpressions.dll",
                     mods[3] / "1.7/Assemblies/TurbojetBackpack.dll"])
    return refs


def build(fd, temp, out, map_test, report, frozen=None, mods=MODS, game=GAME, *, sources=None):
    probe = temp / "probe"
    (probe / "About").mkdir(parents=True)
    (probe / "Assemblies").mkdir()
    (probe / "About/About.xml").write_text(
        "<ModMetaData><name>UFHI isolated QA</name><author>QA</author>"
        "<packageId>rimdev.ufhi.test</packageId><supportedVersions><li>1.7</li>"
        "</supportedVersions><loadAfter><li>rimdev.ufhi.ce17</li></loadAfter></ModMetaData>")
    if sources is None:
        sources = LOAD_SOURCES + MAP_SOURCES if map_test else LOAD_SOURCES
    refs = references(map_test, mods, game)
    for src in [*sources, QA / "targets.txt"]:
        if frozen:
            src = frozen / src.relative_to(ROOT)
        shutil.copyfile(src, temp / src.name)
    report["inputs"] = {src.name: digest(temp / src.name) for src in [*sources, QA / "targets.txt"]}
    report["inputs"].update({p.name: digest(p) for p in refs})
    sdk = max(Path("/usr/share/dotnet/sdk").glob("10.0.[0-9]*"),
              key=lambda p: int(p.name.split(".")[-1]))
    report["sdk"] = sdk.name
    cmd = sandbox(fd) + ["--bind", temp, "/work", "--chdir", "/work"]
    for path in refs:
        cmd.extend(["--ro-bind", path.resolve(strict=True), "/refs/" + path.name])
    cmd.extend(["/usr/bin/dotnet", sdk / "Roslyn/bincore/csc.dll", "-nologo", "-noconfig",
                "-nostdlib", "-deterministic+", "-warnaserror+", "-target:library",
                "-out:probe/Assemblies/Check.dll", "-resource:targets.txt,targets",
                *("-r:/refs/" + p.name for p in refs), *(p.name for p in sources)])
    report["build"] = {}
    supervise(fd, cmd, out / "compile.log", 30, report["build"])
    report["probe_sha256"] = digest(probe / "Assemblies/Check.dll")
    return probe


def configure(work, mods, version, ammo):
    config = ET.Element("ModsConfigData")
    ET.SubElement(config, "version").text = version.split()[0]
    active = ET.SubElement(config, "activeMods")
    known = ET.SubElement(config, "knownExpansions")
    data = [GAME / "Data" / name for name in EXPANSIONS]
    for folder in [mods[0], *data, *mods[1:]]:
        package = ET.parse(folder / "About/About.xml").findtext("packageId").strip().lower()
        ET.SubElement(active, "li").text = package
        if folder in data[1:]:
            ET.SubElement(known, "li").text = package
    conf = work / "save/Config/ModsConfig.xml"
    conf.parent.mkdir(parents=True)
    ET.ElementTree(config).write(conf, encoding="utf-8", xml_declaration=True)
    if not ammo:
        require(active[8].text == "ceteam.combatextended", "CE mount changed")
        (conf.parent / "Mod_mod2_Controller.xml").write_text(
            '<SettingsBlock><ModSettings Class="CombatExtended.Settings">'
            '<enableAmmoSystem>false</enableAmmoSystem></ModSettings></SettingsBlock>')
    return [li.text for li in active]


def read_log(work, log):
    if not log.exists():
        return ""
    require(log.resolve().is_relative_to(work) and log.is_file(), "unsafe log path")
    require(log.stat().st_size < MAX_FILE, "truncated Player.log")
    return log.read_text(errors="replace")


# Verify the effective mount flags inside the sandbox before replacing the
# interpreter with the game. The only user data roots are the fresh /work paths.
VERIFY_MOUNTS = """
import os, resource, sys
count = int(sys.argv[1])
roots = ["/game", "/game/Mods"] + [f"/game/Mods/mod{i}" for i in range(count)]
for root in roots:
    if not os.statvfs(root).f_flag & os.ST_RDONLY:
        raise SystemExit("writable input " + root)
if os.listdir("/work/save") != ["Config"]:
    raise SystemExit("unexpected save contents")
rows = os.environ.get("UFHI_MATRIX_ROWS")
if rows and (not os.path.isfile(rows) or not os.statvfs(rows).f_flag & os.ST_RDONLY):
    raise SystemExit("missing or writable matrix input")
limit = resource.getrlimit(resource.RLIMIT_FSIZE)[1]
resource.setrlimit(resource.RLIMIT_FSIZE, (limit, limit))
print("QA game file limit", limit, flush=True)
print("QA readonly", *roots, flush=True)
os.execv(sys.argv[2], sys.argv[2:])
"""


def runtime(record, mods, patched):
    markers = record["markers"]
    assemblies = {}
    owners = Counter()
    targets = {}
    record.update(assemblies=assemblies, harmony=owners, hook_targets=targets)
    for line in markers:
        if line.startswith(("QA dll ", "QA engine ")):
            _, kind, name, version, mvid = line.split()
            require(name not in assemblies, "duplicate assembly " + name)
            guid = uuid.UUID(mvid.split("=")[1])
            if kind == "engine":
                binary = mods[0] / "1.7/Assemblies/0Harmony.dll"
            elif name == "Check":
                binary = mods[-1] / "Assemblies/Check.dll"
            else:
                require(patched and name in MODULES, "unexpected DLL " + name)
                binary = mods[-2] / "Assemblies" / (name + ".dll")
            assemblies[name] = dict(version=version.split("=")[1], mvid=str(guid),
                                    sha256=digest(binary), matched=guid.bytes_le in binary.read_bytes())
        elif line.startswith("QA hook "):
            _, _, owner, name, kind, method, hook = line.split(maxsplit=6)
            owners[owner] += 1
            targets.setdefault(name, []).append(f"{kind} {method} {hook}")
    expected = set(MODULES) if patched else set()
    check_hooks(record, patched)
    require(assemblies.keys() == expected | {"Check", "0Harmony"}, "runtime assembly set")
    require(all(info["matched"] for info in assemblies.values()), "runtime MVID mismatch")
    require(targets.keys() == expected, "missing or unexpected module hooks")
    for name in expected:
        owner = "rimdev.ufhi.ce17." + name.split(".")[-1].lower()
        require(owners[owner] == len(targets[name]) and
                all(f"QA hook {owner} {name} " in m for m in markers if m.startswith(f"QA hook {owner} ")),
                "Harmony owner mismatch " + name)
    require([m for m in markers if m.startswith("QA runtime ")] ==
            [f"QA runtime complete hooks={owners.total()}"], "runtime hook counts")
    require([m for m in markers if m.startswith("QA packages ")] ==
            ["QA packages " + ",".join(record["packages"])], "unexpected runtime mod list")


def mounted_inputs(fd, work, name, mods, version, ammo, record, matrix_rows):
    record["packages"] = configure(work, mods, version, ammo)
    require(("rimdev.ufhi.ce17" in record["packages"]) == (name == "patched"), "mod order")
    cmd = sandbox(fd) + ["--bind", work, "/work", "--ro-bind", GAME.resolve(strict=True),
                         "/game", "--tmpfs", "/game/Mods"]
    mounts = list(mods)
    if matrix_rows is not None:
        require(record["packages"] == record["expected_packages"], "matrix mod order")
        # Preserve the manifest's mod4 slot. Active package order is set by configure.
        mounts.insert(4, mounts.pop(-2 if name == "patched" else -1))
        cmd.extend(["--ro-bind", matrix_rows, "/matrix.tsv", "--setenv", "UFHI_MATRIX_ROWS", "/matrix.tsv"])
    for index, folder in enumerate(mounts):
        cmd.extend(["--ro-bind", folder.resolve(strict=True), f"/game/Mods/mod{index}"])
    cmd.extend(["--remount-ro", "/game/Mods", "--chdir", "/game", "/usr/bin/python3",
                "-I", "-B", "-c", VERIFY_MOUNTS, str(len(mods))])
    return cmd


def stage(fd, temp, out, name, mods, version, mode, record, release, *, matrix_rows=None):
    authorize(release)
    matrix = mode == "matrix"
    require(matrix == (matrix_rows is not None) and matrix == (release == "matrix"), "wrong probe mode")
    map_test = mode != "load"
    ammo = record["ammo"] == "on" if matrix else mode != "map-off"
    with TemporaryDirectory(dir=temp, prefix=name) as directory:
        work = Path(directory)
        log = work / PLAYER
        cmd = mounted_inputs(fd, work, name, mods, version, ammo, record, matrix_rows)
        game = record["game_command"] = ["./RimWorld", "-headless", "-savedatafolder=/work/save"]
        record["game_file_limit_bytes"] = GAME_FILE
        if map_test:
            game.append("-quicktest")
        cmd.extend(game)
        tokens = [CE, UF, "QA complete", "UFHI active=", "QA runtime complete"]
        if map_test:
            tokens.append("QA cases complete")
        if matrix:
            tokens = ["QA runtime complete", "QA matrix complete"]
        complete_at = None

        def ready():
            nonlocal complete_at
            data = read_log(work, log)
            tool_done = matrix or not map_test or "UFHI map complete" in data or "UFHI probe error" in data
            failed = "QA failed runtime" in data or (matrix and "QA failed matrix" in data)
            if not (tool_done and all(t in data for t in tokens)) and not failed:
                return False
            if complete_at is None:
                complete_at = time.monotonic()
            return time.monotonic() - complete_at >= 3

        console = out / f"{name}.console"
        try:
            seconds = 600 if matrix else (90 if map_test else 45)
            supervise(fd, cmd, console, seconds, record, ready=ready)
        finally:
            data = read_log(work, log)
            (out / f"{name}.log").write_text(data)
            record["mount_check"] = next((s for s in console.read_text(errors="replace").splitlines()
                                          if s.startswith("QA readonly ")), None) if console.exists() else None
            record["counts"] = {k: data.count(" " + k + " ") for k in ("ERROR", "FATAL", "WARNING", "WARN")}
            try:
                if matrix:
                    import matrix_results
                    matrix_results.inspect(data, record, console)
                else:
                    inspect_log(data, name == "patched", map_test, record, ammo)
            except Exception as exc:
                record["assertion"] = str(exc)
            try:
                runtime(record, mods, name == "patched")
            except Exception as exc:
                record["runtime_assertion"] = str(exc)
        require(record.get("stop") == "markers" and record.get("game_gone") and record["mount_check"],
                "launch, readiness or exit unconfirmed")
        if (mode == "map" and name == "patched" and "assertion" in record
                and "runtime_assertion" not in record and not record["counts"]["FATAL"]
                and "UFHI ammo=True" in record["markers"] and "UFHI active=True" in record["markers"]):
            raise MapFailure(record["assertion"])
        require("assertion" not in record and "runtime_assertion" not in record,
                str([record[k] for k in ("assertion", "runtime_assertion") if k in record]))
        if name == "baseline" and not matrix:
            # Only the documented headless graphics errors are known baseline noise.
            unexpected = [s for s in record["errors"] if "graphicdata" not in s.lower()]
            require(not unexpected and not record["other_exceptions"],
                    f"unexpected baseline errors: {unexpected[:3]} {record['other_exceptions']}")
    record["work_removed"] = not work.exists()


def execute(fd, temp, out, release, report):
    authorize(release)
    version = (GAME / "Version.txt").read_text().strip()
    report.update(version=version, mounts=[str(m.resolve(strict=True)) for m in MODS])
    report["controller_pid"] = os.getpid()
    require(version.startswith("1.7."), "review game version")
    frozen = temp / "frozen"
    dependencies = freeze(frozen, MODS, report, out)
    bases = [GAME / "RimWorld", GAME / "Version.txt", *GAME.glob("*.dll")]
    report["game_inputs"] = {p.name: digest(p) for p in bases}
    print("FROZEN", report["snapshot"]["copy"], out, flush=True)
    if release != "suite":
        return pair(fd, temp, out, release, report, frozen, dependencies, bases, release)

    def run_mode(mode):
        folder = out / mode
        folder.mkdir()
        part = {key: report[key] for key in ("patch", "modules", "probe_sources", "game_inputs",
                "manifest_sha256", "patch_fingerprint",
                "qa_sha256", "version", "controller_pid", "lock", "cpu", "rss_limit_bytes", "mounts")}
        part.update(mode=mode, snapshot=report["snapshot"].copy(), result="FAILED")
        report["phases"][mode] = part
        with TemporaryDirectory(dir=temp, prefix="phase-") as directory:
            try:
                pair(fd, Path(directory), folder, mode, part, frozen, dependencies, bases, release)
            except MapFailure as exc:
                part["failure"] = str(exc)
                side = part["patched"]
                require(mode == "map" and side["drained"] and side["postcheck"] == "idle"
                        and side["game_gone"] and side["work_removed"] and not side["children"],
                        "unsafe to continue diagnostics")
            except Exception as exc:
                part["failure"] = f"{type(exc).__name__}: {exc}"
                raise
        idle(fd)
        require(not Path(directory).exists() and not children(os.getpid()), "phase cleanup " + mode)
        if "failure" not in part:
            part["result"] = "AUTOMATED_CHECKS_OK_REVIEW_DELTAS"
        print(mode, part["result"], flush=True)

    report["phases"] = {}
    ordered(run_mode)
    require("failure" not in report["phases"]["map"], report["phases"]["map"].get("failure"))


def ordered(run_mode):
    for mode in SEQUENCE:
        run_mode(mode)


def pair(fd, temp, out, mode, report, frozen, dependencies, bases, release):
    authorize(release)
    require(mode in SEQUENCE and release in ("suite", mode), "unauthorized phase")
    map_test = mode != "load"
    snapshot = frozen / "mod"
    probe = build(fd, temp / "compile", out, map_test, report, frozen, dependencies)
    for path, value in report["probe_sources"].items():
        if Path(path).name in report["inputs"]:
            require(report["inputs"][Path(path).name] == value, "unfrozen build input " + path)
    probe_manifest = inventory(probe)

    def verify(label):
        value = fingerprint(inventory(frozen))
        report["snapshot"][label] = value
        require(value == report["snapshot"]["copy"], "snapshot changed " + label)
        require(inventory(probe) == probe_manifest, "probe changed " + label)
        require({p.name: digest(p) for p in bases} == report["game_inputs"], "game changed " + label)
        idle(fd)

    def launch(name):
        mods = [*dependencies, probe] if name == "baseline" else [*dependencies, snapshot, probe]
        verify(name + "_before")
        record = report[name] = {}
        print(name, "preflight idle", flush=True)
        try:
            stage(fd, temp, out, name, mods, report["version"], mode, record, release)
        finally:
            record["work_removed"] = not any(temp.glob(name + "*"))
            record["children"] = children(os.getpid())
            verify(name + "_after")
            print(name, "reaped", record.get("returncode"), record.get("counts"), flush=True)
        require(record["work_removed"] and not record["children"], name + " cleanup")

    try:
        serial(fd, launch)
    finally:
        if "errors" in report.get("patched", {}):
            report["delta"] = {}
            try:
                compare(report["baseline"], report["patched"], report["delta"])
            except ValueError as exc:
                report["delta"]["failure"] = str(exc)
    if mode == "map" and "failure" in report["delta"]:
        raise MapFailure(report["delta"]["failure"])
    require("failure" not in report["delta"], report["delta"].get("failure"))
    report["shield_acceptance"] = "FIELD_BELT_COMPONENT_AND_SPLIT_RETURN" if map_test else "UNTESTED"
