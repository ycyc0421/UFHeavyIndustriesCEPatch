"""Read-only reference compilation and harmless offline process fixtures."""
from pathlib import Path
import json
import signal
import shutil
import subprocess
import sys

from evidence import (QA, ROOT, TARGETS, LASERS, RELOAD, NATIVE, FAMILY, MECHS, MIXED, PACKS,
                      CASES, RAIL, REQUIRED_HOOKS, PROFILE_HOOKS, WALKERS, ABILITIES, PARENTS, check_hooks,
                      ROLES, LOAD_SOURCES, MAP_SOURCES, CE, UF, require, inspect_log, compare)
import guard
from live import MODS, authorize, sandbox, digest, build, references, ordered
from snapshot import APPROVED_PATCH, EXPECTED, MODULES, fingerprint, inventory


def prepare(fd, temp, out, report):
    package = inventory(ROOT / "mod")
    manifest_path = ROOT / "integration-manifest.json"
    manifest_hash = digest(manifest_path)
    manifest = json.loads(manifest_path.read_text())
    recorded = manifest["patch"]
    actual = fingerprint(package)
    report["package"] = dict(
        fingerprint=actual, files=len(package), approved=APPROVED_PATCH, manifest_sha256=manifest_hash,
        manifest_fingerprint=manifest["patch_fingerprint"], matches_pin=actual == APPROVED_PATCH,
        matches_manifest=actual == manifest["patch_fingerprint"] and package == recorded,
        changed=sorted(k for k in set(package) | set(recorded) if package.get(k) != recorded.get(k)),
        unexpected=sorted(package.keys() - EXPECTED), missing=sorted(EXPECTED - package.keys()))
    report["modules"] = {Path(k).name: v for k, v in package.items() if k.startswith("Assemblies/") and k.endswith(".dll")}
    for name in ("load", "map"):
        (temp / name).mkdir()
        (out / name).mkdir()
        report[name] = {}
        probe = build(fd, temp / name, out / name, name == "map", report[name])
        shutil.copyfile(probe / "Assemblies/Check.dll", out / name / "Check.dll")
    for src, value in report["load"]["inputs"].items():
        require(report["map"]["inputs"][src] == value, "input changed: " + src)
    sdk = Path("/usr/share/dotnet")
    roslyn = sdk / "sdk" / report["map"]["sdk"] / "Roslyn/bincore"
    refpack = max((sdk / "packs/Microsoft.NETCore.App.Ref").glob("10.0.*")) / "ref/net10.0"
    shutil.copyfile(QA / "References.cs", temp / "References.cs")
    shutil.copyfile(roslyn / "csc.runtimeconfig.json", temp / "References.runtimeconfig.json")
    cmd = sandbox(fd) + ["--bind", temp, "/work", "--chdir", "/work"]
    report["metadata_build"] = {}
    guard.supervise(fd, cmd + ["/usr/bin/dotnet", roslyn / "csc.dll", "-nologo", "-noconfig",
                     "-warnaserror+", "-out:References.dll", *("-r:" + str(p) for p in refpack.glob("*.dll")),
                     "References.cs"], out / "references-build.log", 20, report["metadata_build"])
    require(report["modules"].keys() == {m + ".dll" for m in MODULES}, "expected five product DLLs")
    deflector = MODS[3] / "1.7/Assemblies/deflectorshield.serval.dll"
    report["deflector_sha256"] = digest(deflector)
    for path in [*references(True), deflector, *(ROOT / "mod/Assemblies" / p for p in report["modules"])]:
        cmd.extend(["--ro-bind", path.resolve(strict=True), "/refs/" + path.name])
    report["metadata_check"] = {}
    log = out / "references.log"
    hooks = [f"{target} {dll}.{method}" for dll, expected in REQUIRED_HOOKS.items()
             for _, target, method in expected]
    guard.supervise(fd, cmd + ["/usr/bin/dotnet", "References.dll", *hooks], log, 20, report["metadata_check"])
    report["metadata"] = log.read_text().splitlines()
    report["return_api"] = {}
    for line in report["metadata"]:
        if line.startswith("return-api "):
            _, member, value = line.split()
            report["return_api"][member] = value == "True"
    require(len(report["return_api"]) == 3, "missing point defense metadata")
    require(report["deflector_sha256"] == digest(deflector), "deflector metadata changed")
    for path in [*LOAD_SOURCES, *MAP_SOURCES, *references(True), QA / "targets.txt"]:
        require(digest(path) == report["map"]["inputs"][path.name], "changed during preparation: " + path.name)
    require(package == inventory(ROOT / "mod") and manifest_hash == digest(manifest_path),
            "package or manifest changed during preparation")


def syntax(fd, temp, report):
    """Ask SDK Roslyn to parse only. No loading, resolving or executing mods."""
    sdk = Path("/usr/share/dotnet")
    roslyn = max((sdk / "sdk").glob("10.0.[0-9]*")) / "Roslyn/bincore"
    refs = max((sdk / "packs/Microsoft.NETCore.App.Ref").glob("10.0.*")) / "ref/net10.0"
    script = temp / "Parse.cs"
    script.write_text("""
using System;
using System.IO;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
foreach (var file in args)
    foreach (var d in CSharpSyntaxTree.ParseText(File.ReadAllText(file), path: file).GetDiagnostics())
        if (d.Severity == DiagnosticSeverity.Error) { Console.WriteLine(d); Environment.ExitCode = 1; }
""")
    sources = [*LOAD_SOURCES, *MAP_SOURCES]
    for p in sources:
        shutil.copyfile(p, temp / p.name)
    report["parsed_sha256"] = {p.name: digest(temp / p.name) for p in sources}
    shutil.copyfile(roslyn / "csc.runtimeconfig.json", temp / "Parse.runtimeconfig.json")
    assemblies = list(roslyn.glob("Microsoft.CodeAnalysis*.dll"))
    for lib in assemblies:
        (temp / lib.name).symlink_to(lib)
    prefix = sandbox(fd) + ["--bind", temp, "/work", "--chdir", "/work", "/usr/bin/dotnet"]
    compile_cmd = [roslyn / "csc.dll", "-nologo", "-noconfig", "-out:Parse.dll",
                   *("-r:" + str(p) for p in [*refs.glob("*.dll"), *assemblies]), "Parse.cs"]
    for label, args in (("parser", compile_cmd), ("syntax", ["Parse.dll", *(p.name for p in sources)])):
        output = temp / label
        try:
            guard.supervise(fd, prefix + args, output, 20, {})
        except RuntimeError:
            print(output.read_text()[-2000:], file=sys.stderr)
            raise


def duplicate(fd, cwd):
    # Independent open, no inherited lock descriptor. Distinguish flock from a ps hit.
    check = subprocess.run([sys.executable, "-B", QA / "run.py", "check"], cwd=cwd,
                           env={"PATH": "/usr/bin", "TMPDIR": str(cwd)},
                           capture_output=True, text=True, timeout=5)
    require(check.returncode == 75 and "lock held:" in check.stderr, "duplicate accepted")
    guard.verify_lock(fd)


def preexisting(fd, label):
    # Only argv[0] is synthetic. cat waits for EOF and exits normally.
    with subprocess.Popen([label], executable="/usr/bin/cat", stdin=subprocess.PIPE,
                          stdout=subprocess.DEVNULL, pass_fds=(fd,)) as child:
        try:
            guard.idle(fd)
        except guard.Busy:
            require(any(p["pid"] == child.pid for p in guard.conflicts()), "wrong conflict")
            require(child.poll() is None, "existing process affected")
        else:
            raise ValueError(f"did not reject {label}")
        finally:
            child.stdin.close()
        require(child.wait(timeout=3) == 0, "cat did not exit cleanly")


def perimeter_samples():
    resolved = "def=KT_Bullet_shield_overloader destroyed=True resolves=1 starts=0 requests=0 stages=0"
    yield "QA perimeter path=fmj role=control id=600 pawn=600 intercept=1 active=True/True hp=6400/6386"
    yield ("QA perimeter path=direct role=direct id=601 pawn=601 segment=6.2/5.8 hp=6400/5760 emp=30 "
           "live=1 inward=1 intercept=1 blocked=1 break=1 notify=1 " + resolved)
    index = 700
    for path, repeats in (("edge", 4), ("verb", 1), ("verbEdge", 3)):
        for gun, count in PARENTS.items():
            if path != "edge" and gun == "Gun_KTPLASMACANNON":
                continue
            for seed in range(repeats):
                index += 10
                tag = f"QA perimeter path={path} seed={seed} pawn={index} gun={gun}"
                yield f"{tag} role=mother id={index}"
                for i in range(1, count + 1):
                    yield f"{tag} role=child id={index+i} parent={index} {resolved}"


def late_samples(patched, ammo):
    lines = []
    for name in WALKERS:
        for index, ability in enumerate(ABILITIES):
            lines.append(f"QA walker {name} ability={ability} kind={index} direct={index} granted={index} weapon=sample")
    number = 0
    for index, (source, count) in enumerate({**PARENTS, "direct": 1}.items()):
        parent = 100 + index if source != "direct" else -1
        if source != "direct":
            lines.append(f"QA parentemp Bullet_{source.removeprefix('Gun_')} id={parent} amount=50")
        for _ in range(count):
            number += 1
            lines.append(f"QA payload {source} id={number} parent={parent} resolved=1 stages=0 blasts=0 starts=0 damage=0 destroyed=True")
    lines.append("QA overload id=9 contacts=1 energy=1/1 positive=1/0 control=True")
    lines.extend(perimeter_samples())
    if patched:
        lines.append(f"QA tactical KT_101Rifle ammo={ammo} manager=1 reload=1 accepted=False shots=0 job=True atCast=0 ticks=240 loaded=8 supply=False stock={8 if ammo else 0}/0")
    else:
        lines.append("QA tactical baseline magazine=False")
    for step in ("initial", "changed", "repeated", "restored"):
        sample = "damage=400 ap=2 sharp= blunt="
        if patched:
            sample = ("damage=800 ap=77.5 sharp=77.5 blunt=42.5" if step in ("changed", "repeated")
                      else "damage=400 ap=155 sharp=155 blunt=85")
        lines.append(f"QA scale {step} {sample} primary={400 if step in ('changed', 'repeated') else 200}")
    n = int(patched)
    lines.extend([f"QA incoming id=10 locked={patched} shots={n} aimed={n} own=0 flying={n} engaged={patched}",
                  f"QA defense id=10 hits={n} raw={1000*n} energy=10000/{10000-1000*n} returns={n} "
                  f"ours={patched} theirs=False tracked=False released=True clear=True additional=0 "
                  "intercepts=0 alive=True friendly=True impact=0 blasts=0 throws=0 launched=0/0"])
    for name in ("at", "split"):
        for kind in (("fuse", "he") if patched else ("fuse",)):
            number += 1
            amount = (1238 if kind == "fuse" else 1000) * n
            payload = ("impact=0 blasts=0 throws=0 large=0 small=0" if patched
                       else "impact=1 blasts=1 throws=1 large=23 small=38")
            lines.append(f"QA dome {name} type={kind} id={number+1} center=True height={8 if kind == 'fuse' else 2} "
                         f"fuses={int(kind == 'fuse')} hits={n} raw={amount} energy=10000/{10000-amount} "
                         f"absorb={n} returns=0 {payload} launched={'0/0' if patched else '3/4'} destroyed=True")
    for enabled in (True, False):
        blocked = int(patched and enabled)
        payload = ("throws=0 large=0 small=0 launched=0/0" if blocked else "throws=1 large=16 small=25 launched=2/3")
        lines.append(f"QA ground enabled={enabled} id={20+int(enabled)} impact=1 blasts=1 started={1-blocked} "
                     f"suppressed={blocked} hits={blocked} raw={156*blocked} energy=10000/{10000-156*blocked} "
                     f"{payload} absorb=0 returns=0 destroyed=True")
    return lines


def fake_log(patched, ammo=True):
    lines = [UF, CE, f"UFHI active={patched}", f"UFHI ammo={ammo}"]
    lines.extend(f"QA row {name} {kind} verb=sample range={20 + int(patched)}"
                 for kind, name, *_ in TARGETS)
    lines.append("QA complete")
    lines.extend(f"QA equipment {name}" for kind, name, *_ in TARGETS
                 if kind in {"gear", "turret", "special"})
    lines.extend(["QA turret KTMACHINEGUN feeds=sample", "QA turret KTEMPMORTAR feeds=sample"])
    for name in MECHS:
        lines.append(f"QA mech {name} body=sample")
    for name in MIXED:
        lines.append(f"QA mixed {name} primary=sample")
    for name, count in {**MECHS, **MIXED}.items():
        lines.append(f"QA tools {name} count={count} actual=sample")
    lines.extend(["QA tools KT_ChainSword count=1", "QA tools KT_ChainSword_AOE count=2",
                  "QA tools KT_ChainSword count=1",
                  "QA switch KT_ChainSword to=KT_ChainSword_AOE quality=Normal destroyed=True",
                  "QA switch KT_ChainSword_AOE to=KT_ChainSword quality=Normal destroyed=True"])
    for mode in (["area", "single", "hybrid"] if patched else ["area"]):
        area = mode == "area"
        lines.append(f"QA swing {mode} selections={int(area)} effects={int(area)} restores={2 if patched and area else 0}")
        for role in ROLES:
            hit = int(role == "primary" or area and role == "secondary")
            ce = hit if patched else 0
            lines.append(f"QA hit {mode} {role} selected={int(area and role == 'secondary')} "
                         f"rolls={hit * area} logs={hit * area} ce={ce} cuts={hit} emp={hit if mode != 'hybrid' else 0} "
                         f"stun={hit if mode == 'single' else 0} context=True conversions={ce} natural=0 dead=False")
            if hit:
                weapon = {"area": "KT_ChainSword_AOE", "single": "KT_ChainSword", "hybrid": "KT_101Rifle"}[mode]
                lines.append(f"QA damage {role} Cut weapon={weapon} amount=10")
                lines.append(f"QA result {role} weapon={weapon} dealt=5")
                if mode != "hybrid":
                    lines.append(f"QA damage {role} EMP weapon={weapon} amount=10")
                if mode == "single":
                    lines.append(f"QA damage {role} Stun weapon={weapon} amount=12")
            if ce:
                lines.append(f"QA deflect {role} weapon={weapon} expected=90 actual=90 type=Blunt")
    if patched:
        lines.append("QA hybrid KT_101Rifle before=2 after=2 shot=KT_Bullet_101Rifle")
    lines.append("QA gear complete")
    for name in (*MECHS, "KT_Backpack"):
        lines.extend([f"QA shield {name} Bullet input=40 left=0 energy=30/25",
                      f"QA shield {name} KT_Beamflashlight input=40 " +
                      ("left=40 energy=25/25" if patched else "left=0 energy=25/20")])
    for name in PACKS:
        lines.extend([f"QA shield {name} Bullet input=40 absorbed=True energy=500/460",
                      f"QA shield {name} KT_Beamflashlight input=40 absorbed={not patched} energy=460/{460 if patched else 420}",
                      f"QA shield {name} Bullet input=0 absorbed={not patched} energy=400/400"])
    for name in CASES:
        lines.extend(["QA case start " + name, "QA case ok " + name])
    count = int(patched)
    lines.extend(["QA cases complete", "QA worn KT_HeavyShield before=0/0/0 worn=0/0/0",
                  "QA field KTShieldGeneratorBullets fmj=1 total=1 beamLoss=10 active=True",
                  f"QA split Bullet_556x45mmNATO_FMJ id=5 hits={count} plans={count} returns={count} reverse={patched} z=12/{12-count}",
                  f"QA launch Bullet_KTMACHINEGUN source=Gun_KTMACHINEGUN paid={count}"])
    if patched:
        lines.extend(["QA plate Bullet stat=60 layers=1 natural=0 ratings=60/0 out=32 wear=8",
                      "QA plate Blunt stat=110 layers=1 natural=0 ratings=110/0 out=25 wear=0",
                      "QA nested Bullet count=1 ratings=110", "QA nested Blunt count=0 ratings=",
                      "QA plate removed", "QA launch Proj_plasmabullet type=Verse.Projectile_Explosive source=KT_Powerarmor used=1",
                      "QA shoulder plasma charges=8/7 used=1 launches=1",
                      f"QA cannon KTMACHINEGUN shots=1 paid=1 left=1 useAmmo={ammo} fuel=",
                      "QA cannon empty blocked", f"UFHI native {RAIL} parts=2 CE=2 vanilla=0 bluntAP=160"])
    else:
        lines.extend(["QA shoulder baseline type=CombatExtended.ProjectileCE_Explosive charges=8 launch=skipped",
                      "QA cannon KTMACHINEGUN shots=1 paid=0 left= useAmmo= fuel=399"])
    lines.extend(["QA shield complete", "QA equipment complete", "UFHI map start"])
    for name, shot in NATIVE.items():
        lines.extend([f"UFHI resolved {name} sample", f"UFHI check OK {name} -> {shot}"])

    def reload(name):
        size = RELOAD[name]
        prefix = f"QA empty {name} rounds=0 useAmmo={ammo} supply="
        if ammo:
            lines.append(prefix + "0 reload=False")
        lines.append(prefix + f"{size if ammo else 0} reload=True")
        lines.append(f"UFHI map {name} reload useAmmo={ammo} driverTicks=200 loaded={size}")

    for name, (size, count, original, reach) in LASERS.items():
        lines.append(f"UFHI resolved {name} range=sample")
        entry = f"entry damage=10 ap=1 weapon={name}"
        hit = "LIHDBE overlays=1 destroyed=True dealt=10 damaged=True"
        events = [f"hit {hit}", entry]
        if patched:
            events.extend(f"layer={r}" for r in (0, 20, 28, 60, 80, 100, 125))
        events.extend(["miss LIMBE overlays=1 destroyed=True dealt=0 damaged=False", f"field {hit}", entry,
                       "control intercepted=1 hpLoss=0", f"range={reach if patched else original} boundary OK"])
        rounds = ",".join(str(size - i) for i in range(1, count + 1)) if patched else ""
        events.append(f"burst {'LIMBE' * count} overlays={count} rounds={rounds}")
        if patched:
            reload(name)
            events.append("burst LIMBELIMBE overlays=2 rounds=1,0")
            lines.extend([f"QA empty {name} rounds=0 useAmmo={ammo} supply=0 reload=False",
                          f"UFHI map {name} magazine OK useAmmo={ammo}"])
        events.extend(["CE body part=Torso in=10/1 out=Cut/8", f"belt {hit}", entry,
                       "energy charged=1 afterControl=0.9 afterBeam=0.9", "area=bypass belt=bypass"])
        lines.extend(f"UFHI map Bullet_{name} {event}" for event in events)
    for name in FAMILY:
        if patched and name in RELOAD:
            reload(name)
        lines.extend([f"UFHI map {name} children=0", f"UFHI map {name} launch OK"])
    lines.append("UFHI map complete")
    lines.extend(late_samples(patched, ammo))
    return "".join(f"2026-01-01 00:00:00 INFO {s}\n" for s in lines)


def expect(error, func, *args):
    try:
        func(*args)
    except error:
        return
    raise ValueError(f"{func.__name__}: expected {error.__name__}")


def test(fd, temp, report):
    checks = report["checks"] = []
    for mode in ("load", "map", "map-off", "suite"):
        expect(PermissionError, authorize, mode)
    checks.append("offline-only release gate")
    sequence = []
    ordered(sequence.append)
    require(sequence == ["load", "map", "map-off"], "wrong suite order")
    for failed in sequence:
        attempted = []

        def attempt(mode):
            attempted.append(mode)
            if mode == failed:
                raise RuntimeError("synthetic failure")

        expect(RuntimeError, ordered, attempt)
        require(attempted == sequence[:sequence.index(failed) + 1], "advanced past failed phase")
    checks.append("offline suite order and per-phase failure stop")
    registered = []
    for dll, required in REQUIRED_HOOKS.items():
        owner = "rimdev.ufhi.ce17." + dll.split(".")[-1].lower()
        for kind, target, patch in required:
            registered.append(f"QA hook {owner} {dll} {kind} {target} via={dll}.{patch} args=()")
    for dll, target, method, args in PROFILE_HOOKS["rimdev.ufhi.ce17"]:
        registered.append(f"QA hook rimdev.ufhi.ce17.turrets {dll} transpiler {target} via={dll}.{method} args=({args})")
    check_hooks({"markers": registered}, True)
    for defect in ([m for m in registered if "NativeShot" not in m], registered + [registered[-1]],
                   [s.replace("BeforeCastShot", "Prepare") for s in registered],
                   [s.replace("TryCastShot", "OtherShot") for s in registered],
                   [s.replace("args=()", "args=(System.Int32)") for s in registered]):
        expect(ValueError, check_hooks, {"markers": defect}, True)
    checks.append("reject missing NativeShot, duplicate, wrong target and overload")
    duplicate(fd, temp)
    checks.append("flock contention from different cwd and TMPDIR")
    for label in ("./RimWorld", "RimWorldLinux.x86_64", "/mock/tools/compare.sh",
                  "tools/smoke.sh", "/mock/qa/run.py"):
        preexisting(fd, label)
        checks.append(f"cat argv0 refusal: {label}")
    require(guard.identify("bwrap", ["bwrap", "./RimWorld", "-headless"]) == "game",
            "missed sandbox launcher")
    require(guard.identify("bash", ["bash", "tools/compare.sh", "--map"]) == "test",
            "missed shell launcher")
    require(guard.identify("rg", ["rg", "RimWorld.log"]) is None, "matched log")
    checks.append("wrapper arguments and log negative control")
    syntax(fd, temp, report)
    checks.append("C# syntax only, SDK Roslyn in isolated bwrap")

    # Exercise the very same controller and bwrap options with no /game mount.
    def launch(name):
        record = report["mock-" + name] = {}
        command = sandbox(fd) + ["--chdir", "/tmp", "/usr/bin/python3", "-I", "-c",
                                 "import time; print('ready', flush=True); time.sleep(5)"]

        def ready():
            if (temp / name).read_text().strip() != "ready":
                return False
            duplicate(fd, temp)
            return True

        guard.supervise(fd, command, temp / name, 4, record, ready=ready)
        require(record["drained"] and not Path(f"/proc/{record['pid']}").exists(), "survivor")
        duplicate(fd, temp)

    guard.serial(fd, launch)
    require("mock-patched" in report, "second simulation missing")
    checks.append("serial bwrap fixtures, duplicate during run, PID and descendant exit barrier")

    record = report["mock-deadline"] = {}
    script = """
import fcntl, os, signal, sys, time
signal.signal(signal.SIGTERM, signal.SIG_IGN)
if os.fork() == 0:
    os.setsid()
    def retry(signum, frame):
        signal.signal(signal.SIGTERM, signal.SIG_IGN)
        with open(sys.argv[1]) as check:
            try:
                fcntl.flock(check, fcntl.LOCK_EX | fcntl.LOCK_NB)
                print("unlocked", flush=True)
            except BlockingIOError:
                print("busy", flush=True)
    signal.signal(signal.SIGTERM, retry)
    print(os.getpid(), flush=True)
time.sleep(15)
"""
    expect(TimeoutError, guard.supervise, fd, [sys.executable, "-I", "-c", script, guard.LOCK],
           temp / "deadline", 0.6, record)
    pid, lock_state = (temp / "deadline").read_text().splitlines()
    require(lock_state == "busy", "lock released during drain")
    orphan = int(pid)
    require(record["returncode"] == -signal.SIGKILL and record["drained"]
            and [orphan, -signal.SIGKILL] in record["adopted"], "orphan not reaped")
    duplicate(fd, temp)
    checks.append("timeout, setsid orphan, flock busy during TERM cleanup, KILL and wait")
    attempts = []

    def fail(name):
        attempts.append(name)
        guard.supervise(fd, ["/usr/bin/false"], temp / "bad", 3, {})

    expect(RuntimeError, guard.serial, fd, fail)
    require(attempts == ["baseline"], "continued after failure")
    checks.append("nonzero baseline prevents second stage")

    before, after = {}, {}
    inspect_log(fake_log(False), False, True, before)
    inspect_log(fake_log(True), True, True, after)
    compare(before, after, {})
    for original, replacement in (("granted=0", "granted=1"), ("stages=0", "stages=1"),
                                  ("starts=0", "starts=1"), ("energy=1/1 positive", "energy=1/0 positive")):
        different = {}
        inspect_log(fake_log(True).replace(original, replacement, 1), True, True, different)
        expect(ValueError, compare, before, different, {})
    checks.append("asymmetric walker grant and child effects fail pair comparison")
    depleted = {}
    inspect_log(fake_log(False).replace("energy=1/1 positive", "energy=1/0 positive"), False, True, depleted)
    require(depleted["late_cases"]["payload"]["belt_depleted"] and
            depleted["late_cases"]["payload"]["effect_observed"] and
            not before["late_cases"]["payload"]["effect_observed"] and
            len(before["late_cases"]["walkers"]["missing"]) == 3, "overload or walker classification")
    checks.append("independent EMP positive control with depleted test belt and explicit absent grants")
    expect(ValueError, inspect_log, fake_log(False).replace("large=23", "large=0"), False, True, {})
    expect(ValueError, inspect_log, fake_log(False).replace("launched=3/4", "launched=0/0"), False, True, {})
    checks.append("unbridged airburst must request actual fragment emission")
    expect(ValueError, inspect_log, fake_log(False), True, True, {})
    expect(ValueError, inspect_log, fake_log(True).replace("UFHI map complete", ""), True, True, {})
    expect(ValueError, inspect_log, fake_log(True).replace("intercepted=1", "intercepted=0"), True, True, {})
    inspect_log(fake_log(True, False), True, True, {}, False)
    inspect_log(fake_log(False, False), False, True, {}, False)
    expect(ValueError, inspect_log, fake_log(True, False), True, True, {})
    expect(ValueError, inspect_log, fake_log(True).replace("KT_SMG magazine OK", ""), True, True, {})
    expect(ValueError, inspect_log, fake_log(True).replace("KT_HPLASMA launch OK", ""), True, True, {})
    changed = {}
    inspect_log(fake_log(True).replace("verb=sample", "verb=changed"), True, True, changed)
    expect(ValueError, compare, before, changed, {})
    expect(ValueError, compare, before, dict(after, errors={"synthetic": 1}), {})
    expect(ValueError, compare, before, dict(after, gpu=1), {})
    checks.append("synthetic logs: activation, completeness, control, errors and GPU counts")
    for token, replacement in [
        ("rounds=59,58,57", "rounds=59,57,57"), ("rounds=1,0", "rounds=1,1"),
        ("supply=60 reload=True", "supply=60 reload=False"), ("driverTicks=200 ", "driverTicks=0 "),
        ("QA empty KT_SMG", "omitted"), ("CE body part=Torso", "omitted"),
        ("afterBeam=0.9", "afterBeam=0.8"), ("left=40 energy=25/25", "left=0 energy=25/20"),
        ("absorbed=False energy=460/460", "absorbed=True energy=460/460"),
        ("effects=1", "effects=2"), ("cuts=1", "cuts=2"), ("context=True", "context=False"),
        ("selected=1", "selected=0"), ("emp=1", "emp=2"), ("actual=90", "actual=20"),
        ("QA switch KT_ChainSword ", "omitted "), ("QA mech KT_AG_TANK", "omitted"),
        ("QA tools KT_Drone_Ghost count=3", "QA tools KT_Drone_Ghost count=2"),
        ("QA mixed KT_SPEAR", "omitted"), ("Gun_KTRAILGUN launch OK", "omitted"),
        ("before=2 after=2", "before=2 after=1"), ("QA result secondary", "omitted"),
        ("QA damage primary Cut", "QA damage primary EMP"), ("QA turret KTEMPMORTAR", "omitted"),
        ("layers=1 natural=0", "layers=2 natural=0"), ("ratings=110/0", "ratings=110/110"),
        ("charges=8/7", "charges=8/6"), ("type=Verse.Projectile_Explosive", "type=Wrong"),
        ("paid=1 left=1", "paid=1 left=2"), ("fmj=1 total=1", "fmj=1 total=2"),
        ("returns=1", "returns=2"), ("reverse=True", "reverse=False"),
        ("parts=2 CE=2", "parts=2 CE=0"), ("vanilla=0", "vanilla=1"),
        ("QA case ok split", "QA failed split synthetic"),
        ("QA payload KT_Plasmagun", "omitted"), ("QA parentemp", "omitted"),
        ("segment=6.2/5.8", "segment=5.8/5.6"), ("hp=6400/5760", "hp=6400/6400"),
        ("role=child", "role=missing"), ("role=mother", "role=missing"),
        ("contacts=1", "contacts=0"), ("positive=1/0", "positive=1/1"), ("parent=100", "parent=101"),
        ("direct=1 granted=1", "direct=1 granted=0"), ("QA walker KT_Main_battlewalker ", "omitted"),
        ("manager=1", "manager=0"), ("reload=1 accepted=False", "reload=0 accepted=True"),
        ("atCast=0", "atCast=1"), ("loaded=8 supply=False", "loaded=8 supply=True"),
        ("stock=8/0", "stock=8/1"), ("primary=400", "primary=200"),
        ("damage=800 ap=77.5", "damage=800 ap=155"), ("restored damage=400", "restored damage=800"),
        ("raw=1238", "raw=0"), ("energy=10000/8762", "energy=10000/10000"),
        ("center=True", "center=False"), ("large=0 small=0", "large=0 small=1"),
        ("height=8 fuses=1", "height=7 fuses=1"), ("launched=0/0 destroyed", "launched=1/0 destroyed"),
        ("energy=10000/9000 returns", "energy=10000/9800 returns"), ("ours=True", "ours=False"),
        ("theirs=False", "theirs=True"), ("tracked=False", "tracked=True"),
        ("started=0 suppressed=1", "started=1 suppressed=0"), ("raw=156 energy=", "raw=1000 energy="),
        ("small=25 launched=2/3", "small=25 launched=0/0"), ("QA ground enabled=True", "omitted"),
        ("absorb=1", "absorb=2"), ("locked=True", "locked=False"), ("aimed=1", "aimed=0"),
        ("flying=1", "flying=0"), ("engaged=True", "engaged=False"),
        ("released=True", "released=False"), ("additional=0", "additional=1"),
        ("alive=True", "alive=False"), ("intercepts=0", "intercepts=1")
    ]:
        log = fake_log(True)
        require(token in log, "stale synthetic input " + token)
        expect(ValueError, inspect_log, log.replace(token, replacement, 1), True, True, {})
        checks.append("synthetic rejection: " + token)
    expect(ValueError, inspect_log, fake_log(True, False).replace("supply=0", "supply=60"), True, True, {}, False)
    expect(ValueError, inspect_log, fake_log(True, False).replace("stock=0/0", "stock=8/0"), True, True, {}, False)
    checks.append("synthetic rejection: physical supply with ammo disabled")
