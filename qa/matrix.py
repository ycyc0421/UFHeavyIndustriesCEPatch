"""Weapon matrix subcommands. All execution is owned by qa/run.py."""
import argparse
from collections import Counter
from hashlib import sha256
import json
from itertools import groupby
import os
from pathlib import Path
import re
import shutil
from tempfile import TemporaryDirectory
import xml.etree.ElementTree as ET

import closeout
import guard
import live
import matrix_results as results
import snapshot
from evidence import QA, ROOT, require

WEAPONS = QA / "weapons"
CATALOG = WEAPONS / "catalog.json"
ENTRY = WEAPONS / "WeaponMatrixProbe.cs"
BRIDGE = WEAPONS / "MatrixMap.cs"
SCENARIOS = ("basic", "fragile", "armor", "shield", "empty")
SWORD = "dragoon.melee.KTMD_ENERGYSword.KTMD_Apparel_ENERGYSword.tool5"
SWORD_CASES = ("deflect", "riposte")
DIAGNOSTICS = ("detached", "heavyemp")
FILTERS = ("pack", "kind", "family", "defName", "id", "status")
COLUMNS = ("id", "pack", "kind", "defName", "owner", "mode", "family", "scenario")
KINDS = ("ranged", "melee", "mech", "turret", "gear", "ability", "strike")
CONFIG = Path.home() / ".config/unity3d/Ludeon Studios/RimWorld by Ludeon Studios/Config/ModsConfig.xml"
WORKSHOP = {
    "brrainz.harmony": "2009463077",
    "dizhuan.sralib": "3565275325",
    "ceteam.combatextended": "2890901044",
    "kindseal.lol": "3555662938",
    "kindseal.ufpc": "3698316804",
    "aoba.framework": "3498575851",
    "aoba.exosuit.framework": "3352894993",
    "aoba.deadmanswitch.core": "3819799478",
    "aoba.deadmanswitch.mobiledragoon": "3377130226",
    "kindseal.mobiledragoon": "3569644276",
}
DEVELOPMENT = "rimdev.ufhi.ce17"
PROBE = "rimdev.ufhi.test"
CORE = ["ludeon.rimworld" + ("" if n == "Core" else "." + n.lower()) for n in live.EXPANSIONS]


def profile_ids(profile):
    ids = list(WORKSHOP)
    if profile == "core11":
        ids = ids[:4]
    return [ids[0], *CORE, *ids[1:], DEVELOPMENT]


def verify_order(profile, folders, patch):
    data = [live.GAME / "Data" / name for name in live.EXPANSIONS]
    paths = [folders[0], *data, *folders[1:], patch]
    expected = profile_ids(profile)
    require(len(paths) == len(expected), "missing profile input")
    for i, path in enumerate(paths):
        about = ET.parse(path / "About/About.xml")
        name = about.findtext("packageId").strip().lower()
        require(name == expected[i], f"package {i+1}: expected {expected[i]}, got {name}")
        for rule in ("modDependencies/li/packageId", "loadAfter/li", "loadBefore/li"):
            for item in about.findall(rule):
                dependency = item.text.strip().lower()
                if rule.startswith("modDependencies"):
                    require(dependency in expected, "missing dependency " + dependency)
                if dependency in expected:
                    require((expected.index(dependency) > i) == rule.startswith("loadBefore"),
                            f"wrong order for {name} {rule} {dependency}")


def profile_folders(profile):
    # Never copy the player's configuration. Only the ordered active IDs are used.
    active = [n.text.strip().lower() for n in ET.parse(CONFIG).findall("activeMods/li")]
    expected = profile_ids(profile)
    if profile == "full17":
        require(active == expected, "active package order changed, expected the verified 17 IDs")
    else:
        require([k for k in active if k in expected] == expected, "core package order changed")
    folders = [live.WORKSHOP / WORKSHOP[k] for k in expected if k in WORKSHOP]
    verify_order(profile, folders, ROOT / "mod")
    return folders


def values(items):
    tokens = [s.strip() for item in items or [] for s in item.split(",")]
    require(all(tokens), "empty selection token")
    return list(dict.fromkeys(tokens))


def catalog(path=CATALOG):
    raw = path.read_bytes()
    data = json.loads(raw.decode("utf-8-sig"))
    rows = data["rows"]
    require(isinstance(rows, list) and rows, "empty weapons catalog")
    if "packages" in data:
        require(sorted(data["packages"]) == sorted(profile_ids("full17")), "catalog package set mismatch")
    if "counts" in data:
        counts = data["counts"]
        require(counts["total"] == len(rows) and
                all(counts[k] == Counter(r[k] for r in rows) for k in ("pack", "kind", "status")),
                "catalog counts mismatch")
    seen = set()
    for r in rows:
        for key in (*COLUMNS[:-1], "label", "source", "status"):
            require(isinstance(r[key], str), "invalid catalog field " + key)
        for key in COLUMNS[:-1]:
            require(not re.search(r'[\x00-\x1f\x7f-\x9f\u2028\u2029"]', r[key]), "unsafe TSV field " + key)
        ident = r["id"]
        require(re.fullmatch(r"[!-~]+", ident) and "," not in ident and ident not in seen,
                "invalid or duplicate catalog id " + ident)
        seen.add(ident)
        require(r["pack"] in ("ufhi", "ufpc", "dragoon") and r.get("ownerPack", r["pack"]) in ("ufhi", "ufpc", "dragoon")
                and r["kind"] in KINDS
                and r["status"] in ("active", "optional", "inactive")
                and r["defName"] and isinstance(r["expected"], dict), "invalid row " + ident)
    return rows, sha256(raw).hexdigest(), bool(data.get("draft"))


def check_catalog(folder=WEAPONS, product=ROOT / "mod", dependencies=None):
    from weapons import catalog as generator
    data = generator.Catalog(live.WORKSHOP, product, dependencies).generate()
    generator.check(data, folder)
    return sha256(generator.render(data).encode()).hexdigest()


def applicability(row, scenario):
    """Static planning hints only. Live bindings are authoritative."""
    if scenario in closeout.EXTRA:
        return "candidate"
    expected = row["expected"]
    mode = row["mode"]
    if scenario == "basic":
        return "candidate"
    if (row["kind"] == "strike" or row["family"] == "flyover" or mode.startswith("pulse")
            or mode in ("intercept", "coaxial", "reflect", "ground", "detonate")):
        return "basic-only"
    if scenario == "shield" and row["kind"] == "melee":
        return "no-belt-interaction"
    if scenario == "empty":
        return "candidate" if expected.get("magazineSize") else "no-declared-magazine"
    if scenario == "fragile":
        pawn_target = (row["kind"] in ("melee", "ability") or mode.endswith("_Narcotic")
                       or any(token in row["defName"] for token in ("EMP", "Narcotic", "Tranquilizer"))
                       or expected.get("impact", {}).get("damageDef") == "EMP")
        if pawn_target:
            return "pawn-target"
    return "candidate"


def assignment(rows, size, *, exclusive=True):
    """Preserve TSV order and isolate destructive world strikes on both sides."""
    number, used = 0, 0
    for row in rows:
        isolated = exclusive and row["kind"] == "strike" and row["mode"].startswith("UFHICHE_WorldStrike")
        if not used or used == size or isolated:
            number += 1
            used = 0
        yield number
        used = size if isolated else used + 1


def choose(rows, options, retry=None, *, omitted=None):
    filters = {k: values(getattr(options, k)) for k in FILTERS if getattr(options, k)}
    if options.active:
        require("status" not in filters, "--active conflicts with --status")
        filters["status"] = ["active"]
    scenarios = values(options.scenario)
    allowed = SCENARIOS + (closeout.EXTRA + SWORD_CASES + DIAGNOSTICS if retry is not None else ())
    if scenarios == ["all"]:
        scenarios = list(allowed)
    require(set(scenarios) <= set(allowed + SWORD_CASES + DIAGNOSTICS), "unknown scenario")
    require(not (options.all and (filters or retry is not None)), "--all conflicts with filters or --retry")
    require(options.action != "run" or options.all or filters or scenarios or retry is not None,
            "specify --all, a filter, scenario or --retry for a live run")
    if retry is not None:
        require(retry, "no unresolved cases to retry")
        require({k for k, _ in retry} <= {r["id"] for r in rows}, "retry id absent from current catalog")
    if options.profile == "core11":
        rows = [row for row in rows if row["pack"] == "ufhi" and row.get("ownerPack", "ufhi") == "ufhi"]
    for key, wanted in filters.items():
        unknown = set(wanted) - {r[key] for r in rows}
        require(not unknown, f"unknown {key} in {options.profile}: {sorted(unknown)}")
    chosen = []
    for row in rows:
        if any(row[k] not in wanted for k, wanted in filters.items()):
            continue
        for scenario in scenarios or (allowed if retry is not None else ("basic",)):
            if scenario in SWORD_CASES and row["id"] != SWORD:
                continue
            if scenario == "detached" and row["id"] != closeout.LANCE:
                continue
            if scenario == "heavyemp" and row["kind"] != "melee":
                continue
            if retry is None or (row["id"], scenario) in retry:
                applicability_hint = applicability(row, scenario)
                if options.applicable and applicability_hint != "candidate":
                    if omitted is not None:
                        omitted[applicability_hint] += 1
                    continue
                item = {k: row[k] for k in (*COLUMNS[:-1], "status", "label")}
                item.update(ownerPack=row.get("ownerPack", row["pack"]), scenario=scenario,
                            applicability=applicability_hint)
                chosen.append(item)
    require(chosen, "no matching cases")
    for row, number in zip(chosen, assignment(chosen, options.batch_size)):
        row["batch"] = number
    if retry is not None and not filters and not scenarios:
        require(len(chosen) == len(retry), "incomplete retry selection")
    return chosen


def tsv(rows):
    return "".join("\t".join(row[k] for k in COLUMNS) + "\n" for row in rows).encode("utf-8")


def parser():
    root = argparse.ArgumentParser(prog="qa/run.py matrix", description=__doc__, allow_abbrev=False)
    commands = root.add_subparsers(dest="action", required=True)
    for name in ("list", "plan", "prepare", "run"):
        cmd = commands.add_parser(name, allow_abbrev=False)
        cmd.add_argument("--profile", choices=("full17", "core11"))
        cmd.add_argument("--closeout", choices=closeout.GROUPS, help="exact reviewed cases plus scoped controls")
        cmd.add_argument("--patch-sha256", help="pin the complete integration package, independently of release")
        cmd.add_argument("--ammo", choices=("on", "off"), help="physical CE ammo, default on or inherited on retry")
        cmd.add_argument("--active", action="store_true", help="select active catalog entries only")
        cmd.add_argument("--applicable", action="store_true", help="limit scenarios to static candidates")
        for key in FILTERS:
            cmd.add_argument("--" + key, action="append", help="exact values, comma separated or repeated")
        cmd.add_argument("--scenario", action="append", help="basic (default), fragile, armor, shield, empty, all; sword tool5: deflect, riposte; lance: detached; melee: heavyemp")
        cmd.add_argument("--all", action="store_true", help="all profile rows, including optional and inactive")
        cmd.add_argument("--batch-size", type=int, default=12, help="pairs of id and scenario per batch (1..50)")
        cmd.add_argument("--retry", type=Path, help="unresolved keys from an audited run or merge")
        cmd.add_argument("--retry-only", choices=("unresolved", "failed", "regression", "review", "blocked", "incomplete"))
        cmd.add_argument("--group", help="unique group hash prefix within --retry")
    cmd = commands.add_parser("analyze", help="read and reconcile an existing matrix run without writes")
    cmd.add_argument("directory", type=Path)
    cmd.add_argument("--format", choices=("md", "csv"), default="md")
    cmd = commands.add_parser("merge", help="offline union of raw runs or campaign directories", allow_abbrev=False)
    cmd.add_argument("directories", nargs="+", type=Path)
    cmd.add_argument("--format", choices=("md", "csv", "attempts", "defs"), default="md")
    cmd.add_argument("--save", action="store_true", help="also write a new report under qa/runs")
    commands.add_parser("selftest", help="offline selection, log and lock fixtures")
    return root


def selection(options, path=CATALOG):
    require(1 <= options.batch_size <= 50, "batch size must be 1..50")
    require(options.retry or not (options.retry_only or options.group), "--retry-only and --group require --retry")
    rows, digest, draft = catalog(path)
    if path == CATALOG:
        require(check_catalog() == digest, "catalog changed during selection")
    size = len(rows)
    require(not (options.closeout and options.retry), "choose --closeout or --retry")
    pin = options.patch_sha256
    if pin is None and options.action in ("prepare", "plan"):
        pin = json.loads((ROOT / "integration-manifest.json").read_text())["patch_fingerprint"]
    if pin is None:
        pin = snapshot.MATRIX_PATCH
    require(re.fullmatch("[0-9a-f]{64}", pin), "expected full lowercase package SHA-256")
    retry = None
    source_group = None
    excluded = []
    if options.retry:
        import matrix_merge
        previous, records = matrix_merge.retry_group(options)
        source_group = previous["group"]
        options.profile = previous["profile"]
        options.ammo = previous["ammo"]
        require(previous["catalog_sha256"] == digest, "retry catalog changed")
        require(not options.applicable, "retry uses actual results, not static applicability")
        retry = {(r["id"], r["scenario"]) for r in records if retry_matches(r, options.retry_only)}
    options.profile = options.profile or "full17"
    options.ammo = options.ammo or "on"
    if options.closeout:
        retry, excluded = closeout.cases(rows, options.profile, options.closeout)
    if retry and (closeout.POWER["id"], "power") in retry:
        require(all(r["id"] != closeout.POWER["id"] for r in rows), "reserved diagnostic ID")
        rows.append(closeout.POWER)
    omitted = Counter()
    selected = choose(rows, options, retry, omitted=omitted)
    require(options.action != "run" or not draft, "draft catalog: offline only")
    return dict(profile=options.profile, ammo=options.ammo, catalog_sha256=digest, draft=draft, catalog_size=size,
                requested_patch=pin, closeout=options.closeout, profile_excluded=excluded,
                closeout_source_sha256=closeout.SOURCE_SHA if options.closeout else None,
                active_only=options.active, applicable_only=options.applicable, omitted=omitted, retry_group=source_group,
                retry_only=options.retry_only, applicability=Counter(r["applicability"] for r in selected),
                selected_counts={k: Counter(r[k] for r in selected) for k in ("pack", "kind", "status", "scenario")},
                filters={k: values(getattr(options, k)) for k in (*FILTERS, "scenario") if getattr(options, k)},
                retry_from=options.retry.name if options.retry else None,
                batch_policy="exclusive-world", batch_size=options.batch_size, batches=selected[-1]["batch"],
                selection=selected,
                selection_sha256=sha256(tsv(selected)).hexdigest())


def retry_matches(row, scope):
    if scope == "failed":
        return "FAIL" in (row["baseline"], row["patched"])
    if scope == "blocked":
        return any(row[s] in ("BLOCKED", "SKIP") for s in results.SIDES)
    if scope in ("regression", "review", "incomplete"):
        return row["delta"] == scope.upper()
    return row["retry"]


def main(argv, run):
    options = parser().parse_args(argv)
    if options.action == "merge":
        import matrix_merge
        return matrix_merge.main(options)
    if options.action == "analyze":
        report, records = results.replay(options.directory, allow_fixture=True)
        print(results.render(report, records, options.format), end="")
        return int(report["result"] != "PASS")
    if options.action in ("list", "plan"):
        plan = selection(options)
        if options.action == "list":
            for row in plan["selection"]:
                print("\t".join(str(row[k]) for k in ("batch", *COLUMNS, "status", "label", "applicability")))
        else:
            profile_folders(options.profile)
            plan["packages"] = profile_ids(options.profile)
            plan["live_authorization"] = "offline plan only; run requires separate release"
            print(json.dumps(plan, ensure_ascii=False, indent=2))
        return 0
    os.umask(0o077)
    fd = guard.lock()
    try:
        return run(fd, "matrix-" + options.action, options)
    finally:
        os.close(fd)


def probe_sources():
    return [BRIDGE, ENTRY, *sorted(WEAPONS.glob("Probe*.cs"))]


# End the offline mount check in an isolated Python interpreter. The sandbox
# command contains only the verifier, the selected row hash and package IDs.
CHECK_INPUTS = """
import hashlib, os, sys
from pathlib import Path
import xml.etree.ElementTree as ET
rows = Path(os.environ["UFHI_MATRIX_ROWS"])
assert str(rows) == "/matrix.tsv" and hashlib.sha256(rows.read_bytes()).hexdigest() == sys.argv[1]
actual = [node.text for node in ET.parse("/work/save/Config/ModsConfig.xml").findall("activeMods/li")]
assert actual == sys.argv[3:] and os.environ["HOME"] == "/work"
settings = Path("/work/save/Config/Mod_mod2_Controller.xml")
if sys.argv[2] == "off":
    assert ET.parse(settings).findtext("ModSettings/enableAmmoSystem") == "false"
else:
    assert not settings.exists()
mounted = {p.name: ET.parse(p / "About/About.xml").findtext("packageId").strip().lower()
           for p in Path("/game/Mods").iterdir()}
assert sorted(mounted.values()) == sorted([actual[0], *actual[7:]])
assert mounted["mod4"] == actual[-2 if "rimdev.ufhi.ce17" in actual else -1]
print("verified isolated inputs", len(actual))
"""


def check_mounts(fd, temp, out, path, deps, patch, probe, report):
    checks = report["offline_mounts"] = {}
    for side in results.SIDES:
        patched = side == "patched"
        packages = report["packages"] if patched else report["packages"][:-1]
        mods = [*deps, *([patch] if patched else []), probe]
        record = checks[side] = dict(expected_packages=[*packages, PROBE])
        with TemporaryDirectory(dir=temp) as directory:
            cmd = live.mounted_inputs(fd, Path(directory), side, mods, report["version"],
                                      report["ammo"] == "on", record, path)
            cmd.extend(["/usr/bin/python3", "-I", "-B", "-c", CHECK_INPUTS, snapshot.digest(path),
                        report["ammo"], *record["expected_packages"]])
            guard.supervise(fd, cmd, out / (side + "-inputs.log"), 10, record)


def execute(fd, temp, out, options, report):
    if options.action == "selftest":
        import matrix_test
        matrix_test.test(fd, temp, out, report)
        return
    report.update(selection(options))
    profile = options.profile
    folders = profile_folders(profile)
    report.update(packages=profile_ids(profile), workshop={k: WORKSHOP[k] for k in profile_ids(profile) if k in WORKSHOP},
                  version=(live.GAME / "Version.txt").read_text().strip(), controller_pid=os.getpid())
    require(report["version"].startswith("1.7."), "wrong game version")
    sources = probe_sources()
    require(ENTRY.is_file(), "missing WeaponMatrixProbe.cs")
    extra = [CATALOG, WEAPONS / "catalog.md", WEAPONS / "catalog.py", *sources]
    for src in extra:
        report["qa_sha256"][str(src.relative_to(QA))] = snapshot.digest(src)
    frozen = temp / "frozen"
    deps = snapshot.freeze(frozen, folders, report, out, extra=extra)
    require(sources == probe_sources(), "matrix probe source set changed")
    require(snapshot.digest(frozen / "qa/weapons/catalog.json") == report["catalog_sha256"],
            "catalog changed during selection")
    dependencies = {folder.name: dep for folder, dep in zip(folders, deps)}
    report["frozen_catalog_sha256"] = check_catalog(frozen / "qa/weapons", frozen / "mod", dependencies)
    require(report["frozen_catalog_sha256"] == report["catalog_sha256"], "stale frozen catalog")
    report["matrix_audit"] = 2
    verify_order(profile, deps, frozen / "mod")
    binaries = [live.GAME / "RimWorld", live.GAME / "Version.txt", *live.GAME.glob("*.dll")]
    report["game_inputs"] = {p.name: snapshot.digest(p) for p in binaries}
    probe = live.build(fd, temp / "compile", out, True, report, frozen, deps,
                       sources=[QA / "LoadAudit.cs", *sources])
    probe_hashes = snapshot.inventory(probe)
    require(all(report["inputs"][src.name] == report["probe_sources"][str(src.relative_to(ROOT))]
                for src in [QA / "LoadAudit.cs", QA / "targets.txt", *sources]), "probe input drift")
    print("FROZEN", report["snapshot"]["copy"], out, flush=True)
    report["stages"] = {}
    selected = report["selection"]
    partitions = {n: list(group) for n, group in groupby(selected, key=lambda row: row["batch"])}
    for number, rows in partitions.items():
        batch = out / f"batch-{number:04d}"
        batch.mkdir()
        path = batch / "rows.tsv"
        path.write_bytes(tsv(rows))
        path.chmod(0o400)
        report["stages"][batch.name] = dict(rows_sha256=sha256(tsv(rows)).hexdigest(), count=len(rows))
        require(snapshot.digest(path) == report["stages"][batch.name]["rows_sha256"], "batch TSV mismatch")

    if options.action == "prepare":
        check_mounts(fd, temp, out, out / "batch-0001/rows.tsv", deps, frozen / "mod", probe, report)
    stages = report["stages"].items() if options.action == "run" else ()
    for number, (folder, batch_record) in enumerate(stages, 1):
        batch = out / folder
        rows = partitions[number]
        path = batch / "rows.tsv"

        def verify():
            guard.idle(fd)
            require(snapshot.fingerprint(snapshot.inventory(frozen)) == report["snapshot"]["copy"], "frozen drift")
            require(snapshot.inventory(probe) == probe_hashes, "probe drift")
            require(snapshot.digest(path) == batch_record["rows_sha256"], "batch TSV changed")
            require({p.name: snapshot.digest(p) for p in binaries} == report["game_inputs"], "game changed")
            guard.idle(fd)

        def launch(side):
            live.authorize("matrix")
            require(shutil.disk_usage(out).free > 2 * guard.GAME_FILE + 4 * guard.MAX_FILE,
                    "insufficient space for paired matrix logs and temporary files")
            patched = side == "patched"
            packages = report["packages"] if patched else report["packages"][:-1]
            mods = [*deps, *([frozen / "mod"] if patched else []), probe]
            rec = batch_record[side] = dict(matrix_batch=number, expected_packages=[*packages, PROBE],
                                           profile=profile, patched=patched, ammo=report["ammo"],
                                           expected=[[r["id"], r["scenario"]] for r in rows])
            verify()
            rec["verified_before"] = True
            print(batch.name, side, "preflight idle", flush=True)
            try:
                live.stage(fd, temp, batch, side, mods, report["version"], "matrix", rec, "matrix",
                           matrix_rows=path)
            except Exception as exc:
                rec["failure"] = str(exc)
                raise
            finally:
                rec["work_removed"] = not any(temp.glob(side + "*"))
                rec["children"] = guard.children(os.getpid())
                verify()
                rec["verified_after"] = True
            require(rec["work_removed"] and not rec["children"], side + " cleanup")
            rec["verified"] = True
            require(results.verified_stage(rec, rec["expected"]), side + " missing stage evidence")
            print(batch.name, side, "reaped", rec["game_pid"], rec["counts"], flush=True)

        try:
            guard.serial(fd, launch)
        finally:
            if all("error_lines" in batch_record.get(k, {}) for k in results.SIDES):
                results.compare(batch_record)
            results.compact(batch_record)
        results.check_delta(batch_record)
    guard.idle(fd)
    require(snapshot.fingerprint(snapshot.inventory(frozen)) == report["snapshot"]["copy"], "snapshot drift")
    require(snapshot.inventory(probe) == probe_hashes, "probe drift")
