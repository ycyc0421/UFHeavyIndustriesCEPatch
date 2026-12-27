"""Offline-only fixtures for the matrix protocol. No live command or game process."""
from copy import deepcopy
import csv
import json
import xml.etree.ElementTree as ET

import guard
import closeout
import snapshot
import live
import matrix
import matrix_merge
import matrix_results as results
from evidence import CE, GPU, PROFILE_HOOKS, REQUIRED_HOOKS, UF, check_hooks, require
from offline import duplicate, expect, preexisting
from snapshot import digest


def sample_selection(temp):
    rows = [dict(id=key, pack=pack, kind=kind, defName="Test_" + key, owner="", mode="verb1",
                 family="primary", label="模拟 " + key, status=status, source="fixture", expected={})
            for key, pack, kind, status in (("A", "ufhi", "ranged", "active"),
                                            ("B", "ufpc", "ranged", "optional"),
                                            ("C", "dragoon", "mech", "inactive"))]
    path = temp / "fixture.json"
    path.write_text(json.dumps(dict(rows=rows)))
    cli = matrix.parser()

    def plan(*args):
        return matrix.selection(cli.parse_args(["plan", *args]), path)

    subset = plan("--pack", "ufhi,ufpc", "--status", "active", "--kind", "ranged", "--family", "primary", "--id", "A",
                  "--id", "B", "--defName", "Test_A", "--scenario", "empty,armor", "--scenario", "armor")
    require([(r["id"], r["scenario"]) for r in subset["selection"]] == [("A", "empty"), ("A", "armor")],
            "filter intersection or repeated scenarios")
    require(matrix.tsv(subset["selection"][:1]) == b"A\tufhi\tranged\tTest_A\t\tverb1\tprimary\tempty\n",
            "wire order, tabs or encoding")
    full = plan("--all", "--scenario", "all", "--batch-size", "4")
    require(len(full["selection"]) == 15 and full["batches"] == 4, "batch partition")
    active = plan("--active", "--ammo", "off", "--scenario", "all", "--applicable")
    require(active["ammo"] == "off" and [row["scenario"] for row in active["selection"]] ==
            ["basic", "fragile", "armor", "shield"], "active selection and static applicability")
    require(matrix.applicability(dict(rows[0], kind="melee"), "shield") == "no-belt-interaction"
            and matrix.applicability(dict(rows[0], family="flyover"), "armor") == "basic-only",
            "special scenario mismatch")
    require(matrix.applicability(dict(rows[0], expected={"magazineSize": 5}), "empty") == "candidate",
            "magazine omitted")
    require(matrix.applicability(dict(rows[0], expected={"projectileClass": "Beam"}), "fragile") == "candidate",
            "beam omitted")
    world = dict(rows[0], kind="strike", mode="UFHICHE_WorldStrike_small")
    mixed = [rows[0], world, world, *rows]
    require(list(matrix.assignment(mixed, 3)) == [1, 2, 3, 4, 4, 4]
            and list(matrix.assignment(mixed, 3, exclusive=False)) == [1, 1, 1, 2, 2, 2],
            "exclusive one-row world or legacy partition")
    require(len(plan("--profile", "core11")["selection"]) == 1, "core diagnostic")
    core = cli.parse_args(["plan", "--profile", "core11"])
    mixed = [*rows, dict(rows[0], id="mixed", ownerPack="ufpc")]
    require([r["id"] for r in matrix.choose(mixed, core)] == ["A"], "missing expansion carrier in core11")
    for args in [("--scenario", "unknown"), ("--all", "--kind", "mech"), ("--pack", "ufpc", "--id", "C"),
                 ("--id", "A,bad"), ("--batch-size", "0"), ("--batch-size", "51"),
                 ("--profile", "core11", "--pack", "dragoon"), ("--active", "--status", "optional"),
                 ("--retry-only", "failed"), ("--group", "unknown")]:
        expect(ValueError, plan, *args)
    sample = plan("--all", "--scenario", "basic,shield")
    for invalid in [rows[0], dict(rows[0], id="D", owner="a\tb"), dict(rows[0], id="无效")]:
        path.write_text(json.dumps(dict(rows=[*rows, invalid])))
        expect(ValueError, plan)
    return rows, sample


def simulated_log(side, record, rows):
    messages = ["INFO [Verse] " + CE, "INFO [Verse] " + UF,
                "ERROR [Verse] Could not find type named UFLIFB.CompProperties_BuildingDrawExtraFourRot from node <li>",
                "ERROR [Verse] " + GPU + "Test_east",
                "ERROR [Verse] Error in ParallelForEach(): System.Exception: Plant_Grass.graphicData",
                "INFO [Verse] QA packages " + ",".join(record["packages"])]
    hooks = []
    if record["patched"]:
        for dll, required in REQUIRED_HOOKS.items():
            owner = "rimdev.ufhi.ce17." + dll.split(".")[-1].lower()
            for kind, target, patch in required:
                hooks.append(f"INFO [Verse] QA hook {owner} {dll} {kind} {target} via={dll}.{patch} args=()")
        for package, targets in PROFILE_HOOKS.items():
            if package in record["packages"]:
                for dll, target, patch, args in targets:
                    owner = "rimdev.ufhi.ce17." + dll.split(".")[-1].lower()
                    hooks.append(f"INFO [Verse] QA hook {owner} {dll} transpiler {target} via={dll}.{patch} args=({args})")
    messages.extend(hooks)
    messages.append(f"INFO [Verse] QA runtime complete hooks={len(hooks)}")
    messages.append(f"INFO [Verse] QA matrix begin rows={len(rows)} patched={record['patched']} ammo=True")
    statuses = {"baseline": ["PASS", "PASS", "FAIL", "PASS", "BLOCKED", "PASS"],
                "patched": ["PASS", "FAIL", "PASS", "SKIP", "BLOCKED", "PASS"]}
    for i, row in enumerate(rows):
        status = statuses[side][i]
        evidence = "damage" if status == "PASS" else "none"
        detail = "damage=2" if i == 5 and record["patched"] else "damage=1"
        messages.append("\t".join(["INFO [Verse] " + results.TAG, row["id"], row["scenario"],
                                   status, evidence, detail]))
    messages.append(f"INFO [Verse] QA matrix complete rows={len(rows)}")
    return "".join("2026-01-01 00:00:00.000 " + m + "\n" for m in messages)


def negative_logs(fd, temp, old, data):
    hit = next(l for l in data.splitlines(keepends=True) if results.TAG in l)
    console = temp / "offline.console"
    console.write_text("")
    errors = [data.replace(hit, ""), data + hit, data.replace(hit, hit * 2),
              data.replace(hit, hit.replace("\tA\t", "\tunknown\t")),
              data.replace(hit, hit.replace("basic", "shield")), data.replace(hit, hit.replace("\t", "\\t")),
              data.replace(hit, hit.replace("PASS", "BROKEN")), data.replace(hit, hit.replace("damage\t", "none\t")),
              data.replace(hit, hit.replace("damage=1", "observer setup: exception")),
              data.replace(hit, hit.replace("damage=1", "err=cleanup:exception")),
              data.replace("QA matrix complete", "missing"), data.replace("patched=False", "patched=True"),
              data.replace("ammo=True", "ammo=False"), data.replace("FourRot", "FourRot.Other"),
              data.replace("FourRot", "FourRotExtra"), data.replace(CE, "missing"),
              data + "FATAL [Verse] " + GPU + "Test\n", data + "ERROR [Verse] unrelated\n",
              data + "WARN [Verse] System.InvalidOperationException\n",
              data + "Unhandled exception\n", data + "ERROR [Verse] QA failed matrix\n"]
    for bad in errors:
        expect(ValueError, results.inspect, bad, old.copy(), console)
    expect(ValueError, results.inspect, data, dict(old, profile="core11"), console)
    console.write_text("\x1b[33m01:02:03 FATAL crash\n")
    expect(ValueError, results.inspect, data, old.copy(), console)
    console.unlink()
    expect(ValueError, results.inspect, data, old.copy(), console)
    console.write_text("")
    for bad in (errors[0], errors[-1], errors[-5]):
        attempts = []

        def attempt(side):
            attempts.append(side)
            results.inspect(bad, old.copy(), console)

        expect(ValueError, guard.serial, fd, attempt)
        require(attempts == ["baseline"], "advanced past incomplete baseline")
    return len(errors) + 3


def action_isolation(temp, sample, folder):
    pair = sample["stages"]["batch-0001"]
    console = temp / "trial.console"
    console.write_text("00:00:01 ERROR real message\n")
    actual = (folder / "patched.log").read_text()
    hit = next(line for line in actual.splitlines(keepends=True) if results.TAG in line)
    error = "ERROR [Verse] real message\n   at Verse.Log.ErrorOnce()\n   at UFHIWeaponQA.Trial.Cast()\n"
    for status, detail in (("FAIL", "errors=2 err=fire null map"), ("PASS", "errors=0 err="),
                           ("FAIL", "errors=1 err=" + "x" * 900)):
        changed = deepcopy(sample)
        batch = changed["stages"]["batch-0001"]
        row = hit.replace("damage=1", detail).replace("PASS", status)
        results.inspect(actual.replace(hit, error + row), batch["patched"], console)
        results.compare(batch)
        results.check_delta(batch)
        rows = results.account(changed)
        require(rows[0]["delta"] == "REGRESSION" and rows[0]["patched_raw"] == status
                and "real message" in rows[0]["patched_actions"] and batch["delta"]["actions_added"]
                and all(r["delta"] != "INCOMPLETE" for r in rows) and changed["result"] == "FINDINGS",
                "failed to isolate a patched log error")
    console.write_text("")
    job = ("ERROR [Verse] JobDriver threw exception in toil init\n"
           "System.NullReferenceException: test\n[Ref 12345678]\n"
           "   at Verse.Log.Error()\n   at UFHIWeaponQA.Trial.AdvanceWorld()\n")
    record = pair["patched"].copy()
    results.inspect(actual.replace(hit, job + hit), record, console)
    require(record["events"][0]["status"] == "FAIL" and
            record["events"][0]["action_errors"][0]["exception"] == "System.NullReferenceException: test",
            "lost multiline JobDriver exception")
    for bad in (actual.replace(hit, error.replace("ERROR", "FATAL") + hit),
                actual.replace(hit, job.replace("[Ref 12345678]", "unframed") + hit),
                actual.replace(hit, job.replace("Trial.AdvanceWorld", "Trial.Cleanup") + hit),
                actual.replace(hit, job.replace("ERROR", "FATAL") + hit),
                actual.replace(hit, error.replace("Trial.Cast", "Trial.Cleanup") + hit),
                actual.replace(hit, "ERROR [Verse] unknown\n" + hit),
                error + actual, actual.replace("INFO [Verse] QA matrix complete", error + "INFO [Verse] QA matrix complete"),
                actual.replace(hit, hit.replace("damage=1", "lost isolated world")),
                actual.replace(hit, hit.replace("damage=1", "ammoOn=False")),
                actual.replace(hit, hit.replace("damage=1", "errors=0 cleanup=failed"))):
        expect(ValueError, results.inspect, bad, pair["patched"].copy(), console)
    off_log = actual.replace("ammo=True", "ammo=False")
    results.inspect(off_log, dict(pair["patched"], ammo="off"), console)
    expect(ValueError, results.inspect, off_log, pair["patched"].copy(), console)
    expect(ValueError, results.inspect, actual, dict(pair["patched"], ammo="off"), console)


def classification(sample):
    fixture = deepcopy(sample)
    batch = fixture["stages"]["batch-0001"]
    row = fixture["selection"][0]
    row["scenario"] = "empty"
    for name in results.SIDES:
        batch[name]["events"][0]["scenario"] = "empty"
        batch[name]["expected"][0][1] = "empty"
    old, new = (batch[name]["events"][0] for name in results.SIDES)
    old.update(status="BLOCKED", detail="reason=bind:no ranged CE magazine for empty control seed=1 mag=-1/-1")
    new.update(status="PASS", evidence="dry-rejection", detail="success=0 mag=0/0 paid=0")
    record = results.account(fixture)[0]
    summary = {}
    results.summarize(summary, [record])
    require(record["baseline_raw"] == "BLOCKED" and record["baseline"] == "N/A"
            and record["delta"] == "PATCH_ONLY_PASS" and not record["retry"]
            and summary["result"] == "PASS" and not summary["uncovered"], "expected empty control")
    old["status"] = "SKIP"
    require(results.account(fixture)[0]["delta"] == "PATCH_ONLY_PASS", "new probe SKIP empty control")
    new["status"] = "FAIL"
    require(results.account(fixture)[0]["delta"] == "PATCH_FAIL", "missed broken empty control")
    new["status"] = "PASS"
    old["detail"] = "reason=bind:no target"
    require(results.account(fixture)[0]["delta"] == "UNCOVERED", "unrelated block ignored")
    old.update(status="PASS", evidence="damage", detail="from=1,1 to=2,2 damage=99 warnings=0")
    new.update(evidence="damage", detail="from=3,3 to=4,4 damage=99 warnings=0")
    require(results.account(fixture)[0]["delta"] == "PASS_CHANGED", "translation needs review")
    for field, value in (("detail", "from=3,3 to=4,4 damage=1 warnings=0"),
                         ("detail", "from=3,3 to=4,4 damage=99 warnings=1"),
                         ("evidence", "armor-deflected"), ("action_warnings", [dict(message="CE warning")])):
        new.update(old)
        new[field] = value
        record = results.account(fixture)[0]
        require(record["delta"] == "REVIEW" and record["retry"] and matrix.retry_matches(record, "review")
                and not matrix.retry_matches(record, "failed"), "material difference passed")
    incomplete = dict(record, delta="INCOMPLETE", role="main")
    valid = dict(record, role="main")
    require(matrix_merge.select_pair([incomplete, valid]) is valid, "lost complete pair")
    regression = dict(valid, delta="REGRESSION", patched="FAIL", role="retry")
    require(matrix_merge.select_pair([valid, regression]) is regression and regression["conflict"],
            "repeat concealed a failure")


def closeout_test(temp, sample, folder):
    cli = matrix.parser()

    def plan(group, *args):
        return matrix.selection(cli.parse_args(["plan", "--closeout", group, *args]))

    def keys(group, *args):
        return {(row["id"], row["scenario"]) for row in plan(group, *args)["selection"]}

    full = keys("all")
    gaps, controls = keys("gaps"), keys("controls")
    core = plan("all", "--profile", "core11")
    require(len(gaps) == 23 and len(controls) == 20 and not gaps & controls and gaps | controls == full,
            "closeout gaps or controls drift")
    require(set().union(*(keys(g) for g in closeout.GROUPS[3:])) == full, "missing section")
    require(len(core["selection"]) == 23 and len(core["profile_excluded"]) == 20
            and all(row["pack"] == row["ownerPack"] == "ufhi" for row in core["selection"]), "core scope")
    require(keys("emp", "--scenario", "emp3") == {(closeout.EMP + ".verb1", "emp3")}
            and keys("power") == {(closeout.POWER["id"], "power")}, "special key selection")
    expect(ValueError, plan, "power", "--profile", "core11")
    expect(ValueError, plan, "all", "--patch-sha256", "ab")
    current = matrix.catalog()[0]
    next(row for row in current if row["id"] == closeout.LANCE)["owner"] = "wrong"
    expect(ValueError, closeout.cases, current, "full17", "all")
    pin = "a" * 64
    files = dict.fromkeys(snapshot.EXTENDED)
    snapshot.validate_layout(files, pin)
    expect(ValueError, snapshot.validate_layout, files, snapshot.MATRIX_PATCH)
    expect(ValueError, snapshot.validate_layout, files | {"Assemblies/foreign.dll": ""}, pin)
    expect(ValueError, snapshot.validate_layout, files | {"Patches/unlisted.xml": ""}, pin)
    files.pop("Assemblies/UFHI.Gear.dll")
    expect(ValueError, snapshot.validate_layout, files, pin)

    console = temp / "bounds.console"
    console.write_text("")
    log = (folder / "patched.log").read_text()
    hit = next(line for line in log.splitlines(keepends=True) if results.TAG in line)
    error = ("ERROR [Verse] Exception ticking Fragment_Large55 System.Exception: BoundMap(,)\n"
             "   at CombatExtended.BoundsInjector.BoundMap(Graphic graphic, GraphicType type)\n"
             "   at UFHIWeaponQA.Trial.AdvanceWorld()\n")
    record = sample["stages"]["batch-0001"]["patched"].copy()
    results.inspect(log.replace(hit, error + hit), record, console)
    event = record["events"][0]
    require(event["status"] == "FAIL" and event["action_errors"][0]["ce_bounds"] == "fragment"
            and not results.bounds_origin("System.Exception: BoundMap(,)"), "Bounds attribution or hidden error")
    power = dict(id=closeout.POWER["id"], scenario="power")
    record["expected"] = [[power["id"], "power"]]
    unproven = simulated_log("patched", record, [power])
    expect(ValueError, results.inspect, unproven, record, console)
    power_log = unproven.replace("\tdamage\tdamage=1", "\tgenerator-fueled-output\tgeneratorSpawn=True "
                                 "drawInstance=SRA.Properties/SRA.Comp spentShell=True output=0/250000 powerOn=True")
    results.inspect(power_log, record, console)
    require(record["events"][0]["status"] == "FAIL", "missing type masked by positive generator")
    fixed = "".join(line for line in power_log.splitlines(keepends=True) if "UFLIFB." not in line)
    results.inspect(fixed, record, console)
    require(record["events"][0]["status"] == "PASS", "removed generator error persisted")
    expect(ValueError, results.inspect, fixed.replace("QA matrix complete", "absent"), record, console)
    for scenario in ("bare", "power", "emp2", "emp3", "exposed"):
        require(not results.special_proof(scenario, "damage", "damage=1"), "unsupported positive " + scenario)
    require(not results.special_proof("bare", "bare-ground-fire", "sweepSteps=60 groundCalls=4 groundFires=0"),
            "ignition attempt treated as a real fire")
    require(not results.special_proof("emp2", "emp-stun", "emp=True/True primary=1 empTicks=0"),
            "zero-duration EMP counted")


def ammo_config(fd, temp, out, request, report):
    ids = matrix.profile_ids("full17")
    mods = []
    for package in [ids[0], *ids[7:], matrix.PROBE]:
        root = temp / package
        (root / "About").mkdir(parents=True)
        (root / "About/About.xml").write_text(f"<ModMetaData><packageId>{package}</packageId></ModMetaData>")
        mods.append(root)
    for flag in (True, False):
        work = temp / str(flag)
        require(live.configure(work, mods[:-1], "1.7.0", flag) == ids, "mod order")
        config = work / "save/Config/Mod_mod2_Controller.xml"
        require(config.exists() != flag, "wrong isolated CE file")
        if not flag:
            require(ET.parse(config).findtext("ModSettings/enableAmmoSystem") == "false", "CE off configuration")
        mode = "on" if flag else "off"
        folder = out / ("ammo-" + mode)
        folder.mkdir()
        audit = dict(packages=ids, version="1.7.0", ammo=mode)
        matrix.check_mounts(fd, temp, folder, request, mods[:-2], mods[-2], mods[-1], audit)
        report.setdefault("offline_ammo", {})[mode] = audit["offline_mounts"]


def behavior_test(temp, side):
    markers = side["markers"]
    require(len(side["required_hooks"]) == 26, "full17 registrations")
    for targets in PROFILE_HOOKS.values():
        for _, _, method, args in targets:
            hook = next(m for m in markers if method in m)
            for bad in (markers + [hook], [m for m in markers if m != hook],
                        [m.replace(args, "System.Int32") if m == hook else m for m in markers]):
                expect(ValueError, check_hooks, dict(side, markers=bad), True)
    core = dict(side, packages=matrix.profile_ids("core11"))
    expect(ValueError, check_hooks, core, True)
    core["markers"] = [m for m in markers if "AreaArmor." not in m and "DragoonSweep." not in m]
    check_hooks(core, True)
    require(len(core["required_hooks"]) == 22, "core11 registrations")

    beam = " | ".join(f"run{i}=PASS/sweep-damage sweepSteps=60 nullMap=0 pawnFollowUps=12 guardEntries=2 "
                     "guardLegal=1 guardForwarded=1 guardRejected=1 rejectedPawns=1 detachedCalls=0 "
                     "attachedPawns=1 attachedFire=3/1@8 rejectedAt=4@19 groundFires=6" for i in range(1, 4)) + " beamMissing=none"
    shoulder = ("burstXml=2 burstLive=1 shoulderJobs=4 dryRejected=True reloaded=4 readyAgain=True "
                "charges=4/0 reloadParts=4 consumed=True attempts=4 success=4 primary=4 launches=4 blasts=4 "
                "blastStarts=4 debits203=4 " +
                " ".join(f"job{i}={i} order{i}={i}0-{i}5/{5-i}>{4-i}/1{i}/2{i}/3{i}/300" for i in range(1, 5)))
    sweep = "directCuts=1 directTick=1 sectorTick=4 sectorVictims=1 blastStarts=1 settlements=1/2 "
    deflect = sweep + "direct34=1 sector34=1 " + " /KTMD_ENERGYSword/125/55/Blunt/34/34/False" * 2
    counter = sweep + "positive=2 attempts=0 selectedCounter=Exosuit.Verb_MeleeSweep counterSelected=1"
    for key, mode, level, detail, changes in (
        (closeout.LANCE, "detached", "controlled-sra-fire",
         "controlledFire=True detachedEligible=True removedId=11 guardEntries=2 guardLegal=1 guardForwarded=1 "
         "guardRejected=1 refusedControl=1 attachedPawns=1 fireStarts=1 attachCalls=1 hits=0 attempts=0 "
         "groundCalls=0 detachedCalls=0 nullMap=0 legalRolls=1 detachedRolls=2 fireChecks=3",
         [("detachedEligible=True", "detachedEligible=False"), ("refusedControl=1", "refusedControl=0"),
          ("detachedCalls=0", "detachedCalls=1"), ("fireChecks=3", "fireChecks=2")]),
        ("ufpc.melee.UFC_Shotgunaxe.tool1", "heavyemp", "emp-stun",
         "target=Mech_Apocriton needEmp=True emp=True/True empTicks=125 targetDamage=10",
         [("empTicks=125", "empTicks=0"), ("targetDamage=10", "targetDamage=0")]),
        (closeout.LANCE, "fragile", "sweep-damage", beam,
         [("attachedPawns=1", "attachedPawns=0"), ("rejectedPawns=1", "rejectedPawns=0")]),
        ("dragoon.gear.KTMD_Apparel_ShoulderCannon.verb1", "basic", "four-orders-dry-reload", shoulder,
         [("4>3", "4>2"), ("/31/300", "/31/0"), ("dryRejected=True", "dryRejected=False"),
          ("job4=4", "job4=3"), ("debits203=4", "debits203=3")]),
        (matrix.SWORD, "deflect", "sweep-direct-sector-34", deflect,
         [("34/34", "50/50"), ("sectorTick=4", "sectorTick=1")]),
        (matrix.SWORD, "riposte", "controlled-ce-riposte", counter, [("counterSelected=1", "counterSelected=0")])):
        require(results.behavior_proof(key, mode, level, detail, True), "missing synthetic positive " + mode)
        for old, new in changes:
            require(not results.behavior_proof(key, mode, level, detail.replace(old, new), True), "accepted " + new)

    stale = temp / "stale"
    stale.mkdir()
    (stale / "catalog.json").write_bytes(matrix.CATALOG.read_bytes() + b" ")
    expect(ValueError, matrix.check_catalog, stale)
    (stale / "catalog.json").write_bytes(matrix.CATALOG.read_bytes())
    (stale / "catalog.md").write_text("stale")
    expect(ValueError, matrix.check_catalog, stale)
    options = matrix.parser().parse_args(["plan", "--id", matrix.SWORD, "--scenario", "basic,deflect,riposte"])
    rows = matrix.choose(matrix.catalog()[0], options)
    require([r["scenario"] for r in rows] == ["basic", "deflect", "riposte"], "sweep diagnostics selection")


def test(fd, temp, out, report):
    checks = report["checks"] = []
    expect(PermissionError, live.authorize, "matrix")
    duplicate(fd, temp)
    preexisting(fd, "./RimWorld")
    preexisting(fd, "/mock/qa/run.py")
    for action in ("list", "plan", "analyze", "merge"):
        require(not guard.identify("python3", ["python3", "qa/run.py", "matrix", action]), "reader conflict")
    require(guard.identify("python3", ["python3", "qa/run.py", "matrix", "run"]) == "test", "missing conflict")
    checks.append("closed gate, shared nonblocking flock and harmless argv conflicts")
    rows, sample = sample_selection(temp)
    checks.append("all filters, defaults, scenarios, batching, core11, invalid catalog and exact TSV")
    folder = out / "simulation"
    batch_path = folder / "batch-0001"
    batch_path.mkdir(parents=True)
    selected = sample["selection"]
    request = batch_path / "rows.tsv"
    request.write_bytes(matrix.tsv(selected))
    pair = dict(count=len(selected), rows_sha256=digest(request))
    sample.update(mode="synthetic", matrix_audit=2, version="offline", started=report["started"], packages=matrix.profile_ids("full17"),
                  stages={batch_path.name: pair}, clean=True, post_cleanup=dict(conflicts=[], children=[]))

    def simulate(name):
        patched = name == "patched"
        packages = [*(sample["packages"] if patched else sample["packages"][:-1]), matrix.PROBE]
        side = pair[name] = dict(patched=patched, profile="full17", packages=packages, expected_packages=packages,
                                expected=[[r["id"], r["scenario"]] for r in selected],
                                verified_before=True, verified_after=True, work_removed=True, children=[],
                                drained=True, postcheck="idle", stop="markers", game_gone=True,
                                game_pid="synthetic", returncode=0, mount_check="synthetic")
        log = batch_path / (name + ".log")
        console = batch_path / (name + ".console")
        log.write_text(simulated_log(name, side, selected))
        console.write_text("offline synthetic\n")
        results.inspect(log.read_text(), side, console)
        require(side["diagnostics"] == {"gpu": 1, "graphics": 1, "ufpc_generator": 1}, "separate known errors")
        side["verified"] = True

    guard.serial(fd, simulate)
    behavior_test(temp, pair["patched"])
    checks.append("stale JSON/MD, optional hook scope/signatures, natural beam arms, four orders, sword AP and counter")
    closeout_test(temp, sample, batch_path)
    checks.append("23 gaps, 20 controls, core exclusions, pinned layout, Bounds attribution and generator failures")
    action_isolation(temp, sample, batch_path)
    ammo_config(fd, temp, out, request, report)
    checks.append("isolated Trial ErrorOnce, earlier firstError, fatal stop, world boundaries and both CE settings")
    report["negative_logs"] = negative_logs(fd, temp, pair["baseline"], (batch_path / "baseline.log").read_text())
    checks.append("malformed, missing, duplicate, misplaced, unknown, fixture, console and fatal baseline stop")
    for field, key in (("diagnostics", "gpu"), ("error_lines", "new error")):
        increased = deepcopy(pair)
        increased["patched"][field][key] += 1
        results.compare(increased)
        expect(ValueError, results.check_delta, increased)
    results.compare(pair)
    results.check_delta(pair)
    classification(sample)
    checks.append("N/A control, movement vs substantive review, missing evidence and repeat failure precedence")
    results.compact(pair)
    results.write(folder, sample)
    (folder / "summary.json").write_text(json.dumps(sample, ensure_ascii=False, indent=2))
    with (folder / "results.csv").open() as stream:
        reader = csv.DictReader(stream)
        require(len(reader.fieldnames) == len(set(reader.fieldnames)), "duplicate CSV column")
        records = list(reader)
    require(records[0]["run_mode"] == "synthetic" and records[0]["weapon_mode"] == "verb1", "mode collision")
    require([r["delta"] for r in records] == ["PASS", "REGRESSION", "BASELINE_FAIL", "LOST_COVERAGE",
                                              "UNCOVERED", "REVIEW"], "wrong outcomes")
    require(sample["result"] == "FINDINGS" and sample["failures"] == 2 and sample["uncovered"] == 2
            and records[-1]["changed_fields"] == "damage", "wrong counts")
    checks.append("paired behavior, error deltas, CSV/MD and explicit uncovered")
    replayed, records = results.reconcile(folder, deepcopy(sample))
    require(replayed["result"] == "FINDINGS" and replayed["outcomes"] == sample["outcomes"], "reanalysis drift")
    retry = {(r["id"], r["scenario"]) for r in records if r["retry"]}
    options = matrix.parser().parse_args(["plan", "--profile", "full17"])
    chosen = matrix.choose(rows, options, retry)
    require(len(chosen) == len(retry) == 5 and {(r["id"], r["scenario"]) for r in chosen} == retry, "retry drift")
    expect(ValueError, matrix.choose, rows, options, set())
    for name in ("baseline.log", "patched.console", "rows.tsv"):
        path = batch_path / name
        original = path.read_bytes()
        try:
            path.write_bytes(original + b"\n")
            broken, records = results.reconcile(folder, deepcopy(sample))
            require(broken["result"] == "INCOMPLETE" and all(r["retry"] for r in records), "accepted changed input")
        finally:
            path.write_bytes(original)
    incomplete = deepcopy(sample)
    incomplete["stages"].clear()
    require(all(r["delta"] == "INCOMPLETE" for r in results.account(incomplete)), "missing pair accepted")
    incomplete = deepcopy(sample)
    incomplete["stages"][batch_path.name]["baseline"]["children"] = ["synthetic child"]
    require(all(r["retry"] for r in results.account(incomplete)), "unclean stage accepted")
    passed = deepcopy(sample)
    for side in results.SIDES:
        for event in passed["stages"][batch_path.name][side]["events"]:
            event.update(status="PASS", evidence="damage", detail="damage=1")
    require(not any(r["retry"] for r in results.account(passed)) and passed["result"] == "PASS",
            "complete pairing should pass")
    checks.append("retry only unresolved keys, replay hashes, unstarted batches and child residue")
