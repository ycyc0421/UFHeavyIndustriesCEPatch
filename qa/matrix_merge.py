"""Read-only replay and whole-pair aggregation. Never combine sides across launches."""
from collections import Counter, defaultdict
from datetime import datetime, timezone
import json
from pathlib import Path
import sys
from tempfile import mkdtemp

from evidence import QA, require
import matrix_results as results
from snapshot import digest, fingerprint


RUNS = QA / "runs"
IDENTITY = ("profile", "ammo", "version", "catalog_sha256", "patch_fingerprint",
            "environment_sha256", "probe_sha256")


def sources(paths):
    """Expand the historical role index or our saved list of raw inputs once."""
    seen = set()
    for path in paths:
        path = path.resolve(strict=True)
        if path.name == "runs.txt":
            path = path.parent
        require(path.parent == RUNS and path.is_dir(), "expected a campaign or run under qa/runs")
        index = path / "runs.txt"
        if index.exists():
            entries = [line.split() for line in index.read_text().splitlines() if line.strip()]
            require(entries and all(len(entry) == 2 for entry in entries), "invalid runs.txt")
            if (path / "summary.json").is_file():
                previous = json.loads((path / "summary.json").read_text())
                require(previous["mode"] == "matrix-merge" and entries ==
                        [[r["role"], r["run"]] for r in previous["sources"]], "modified source index")
                for r in previous["sources"]:
                    require(Path(r["run"]).name == r["run"] and
                            digest(RUNS / r["run"] / "summary.json") == r["summary_sha256"], "source changed")
        else:
            entries = [("main", path.name)]
        for role, name in entries:
            raw = (RUNS / name).resolve(strict=True)
            require(raw.parent == RUNS and raw.name == name and raw not in seen, "invalid or duplicate source " + name)
            seen.add(raw)
            yield role, raw


def select_pair(entries):
    # Keep a reproduced failure visible even when another attempt passed.
    # Prefer the primary campaign over a smoke subset for equivalent evidence.
    def priority(row):
        return (row["delta"] == "INCOMPLETE",
                "FAIL" not in (row["baseline"], row["patched"]), row["role"] != "main")

    chosen = min(entries, key=priority)
    chosen["selected"] = True
    observations = {(r["baseline"], r["patched"], r["delta"]) for r in entries if r["delta"] != "INCOMPLETE"}
    chosen["conflict"] = len(observations) > 1
    if chosen["conflict"] and not chosen["retry"]:
        chosen.update(delta="REVIEW", review_fields="repeat_status", retry=True)
    return chosen


def aggregate(paths):
    groups = {}
    attempts = []
    runs = []
    for role, path in sources(paths):
        summary_hash = digest(path / "summary.json")
        report, rows = results.replay(path)
        require(digest(path / "summary.json") == summary_hash, "source changed during replay")
        identity = {key: report.get(key, "") for key in IDENTITY}
        if not identity["probe_sha256"]:
            identity["unbuilt_run"] = path.name
        group = fingerprint(identity)
        buckets = groups.setdefault(group, (dict(identity, group=group), defaultdict(list)))[1]
        runs.append(dict(group=group, role=role, run=path.name, result=report["result"],
                         selection=report["selection_sha256"], requested=len(rows), started=report["started"],
                         summary_sha256=summary_hash, failure=report.get("failure", ""),
                         issues=[issue for batch in report.get("stages", {}).values()
                                 for side in results.SIDES for issue in batch.get(side, {}).get("issues", [])]))
        for row in rows:
            key = row["id"], row["scenario"]
            attempt = dict(group=group, role=role, run=path.name, run_mode=report["mode"],
                           selected=False, conflict=False, source_result=report["result"],
                           **{k: identity[k] for k in IDENTITY}, **row)
            for side in results.SIDES:
                log = row[side+"_log"]
                if log:
                    attempt[side+"_log"] = f"../{path.name}/{log}"
            if buckets[key]:
                prior = buckets[key][0]
                require(all(prior[k] == row[k] for k in ("pack", "kind", "defName", "ownerPack",
                        "owner", "mode", "family", "catalog_status")), "identity drift " + row["id"])
            buckets[key].append(attempt)
            attempts.append(attempt)

    from matrix import CATALOG, catalog
    catalog_rows, current_catalog, _ = catalog() if CATALOG.is_file() else ([], None, None)
    chosen = []
    summaries = []
    definitions = []
    for group, (info, buckets) in groups.items():
        records = [select_pair(entries) for entries in buckets.values()]
        results.summarize(info, records)
        info["regressions"] = [dict(id=r["id"], scenario=r["scenario"], log=r["patched_log"],
                                    line=r["patched_line"]) for r in records if r["delta"] == "REGRESSION"]
        info.update(cases=len(records), ids=len({r["id"] for r in records}),
                    attempts=sum(len(entries) for entries in buckets.values()),
                    scenarios=Counter(r["scenario"] for r in records),
                    conflicts=sum(r["conflict"] for r in records))
        if info["catalog_sha256"] == current_catalog:
            active = {r["id"] for r in catalog_rows if r["status"] == "active" and
                      (info["profile"] == "full17" or r["pack"] == r.get("ownerPack", r["pack"]) == "ufhi")}
            requested = {r["id"] for r in records if r["scenario"] == "basic"}
            info.update(active_ids=len(active), active_basic_requested=len(active & requested),
                        unselected_basic=sorted(active - requested))
        by_def = defaultdict(list)
        for row in records:
            by_def[row["defName"]].append(row)
        for name, subset in sorted(by_def.items()):
            item = dict(group=group, defName=name, cases=len(subset))
            for side in results.SIDES:
                counts = Counter(r[side] for r in subset)
                for status in ("PASS", "FAIL", "BLOCKED", "SKIP", "N/A", "MISSING"):
                    item[side+"_"+status] = counts[status]
            item["incomplete"] = sum(r["delta"] == "INCOMPLETE" for r in subset)
            item["both_pass"] = sum(r["baseline"] == r["patched"] == "PASS" and r["delta"] != "INCOMPLETE"
                                    for r in subset)
            item["retry"] = sum(r["retry"] for r in subset)
            definitions.append(item)
        info["defs"] = len(by_def)
        info["both_full_defs"] = sum(d["both_pass"] == d["cases"] for d in definitions if d["group"] == group)
        chosen.extend(records)
        summaries.append(info)
    require(chosen and len(attempts) == sum(r["requested"] for r in runs), "no rows or aggregate mismatch")
    status = "PASS"
    if any(r["result"] != "PASS" for r in summaries + runs):
        status = "FINDINGS"
    if any(r["result"] == "INCOMPLETE" for r in summaries) or any(r["issues"] for r in runs):
        status = "INCOMPLETE"
    report = dict(mode="matrix-merge", result=status, groups=summaries, sources=runs,
                  cases=len(chosen), attempts=len(attempts))
    return report, {"csv": chosen, "attempts": attempts, "defs": definitions}


def retry_group(options):
    report, tables = aggregate([options.retry])
    groups = [g for g in report["groups"] if (not options.group or g["group"].startswith(options.group))
              and (not options.profile or options.profile == g["profile"])
              and (not options.ammo or options.ammo == g["ammo"])]
    require(len(groups) == 1, "retry requires exactly one matching group, choose --group from matrix merge")
    group = groups[0]
    return group, [row for row in tables["csv"] if row["group"] == group["group"]]


def markdown(report):
    lines = ["# 武器矩阵离线汇总", "", f"**{report['result']}** · {len(report['sources'])} 个源目录，"
             f"{report['attempts']} 条请求，分组去重后 {report['cases']} 条。", "",
             "同一组按 ID 和场景取完整配对，失败优先，保留所有重复和未启动请求。跨组禁止拼接。",
             "双方通过计入观察交集，REVIEW 另需复查。缺证与基线不适用分开统计。", ""]
    for info in report["groups"]:
        lines.extend([f"## {info['group'][:16]} · {info['profile']} · CE {info['ammo']} · {info['result']}", "",
                      f"游戏 {info['version']}，整包 {info['patch_fingerprint']}，探针 {info['probe_sha256']}。",
                      f"{info['cases']} 个用例，{dict(info['scenarios'])}。双方通过 {info['both_pass']}，"
                      f"Def 全部双侧通过 {info['both_full_defs']}/{info['defs']}。"
                      f"待复查 {info['review']}，未覆盖 {info['uncovered']}，重复状态差异 {info['conflicts']}。", ""])
        if "active_ids" in info:
            lines.extend([f"该组合 active 的 basic 选择 {info['active_basic_requested']}/{info['active_ids']}。", ""])
        for side in results.SIDES:
            lines.append(f"- {side} " + " / ".join(f"{k} {v}" for k, v in info["by_side"][side].items()))
        lines.extend(["", " · ".join(f"{k} {v}" for k, v in info["outcomes"].items()), ""])
        for issue in info["regressions"]:
            lines.append(f"- 新增失败 [{issue['id']} {issue['scenario']}]({issue['log']}#L{issue['line']})")
        lines.append("")
    lines.extend(["## 运行来源", ""])
    for run in report["sources"]:
        lines.append(f"- {run['group'][:16]} {run['role']} [{run['run']}](../{run['run']}/summary.json) "
                     f"{run['requested']} 条 · {run['result']}")
        for issue in [run["failure"], *run["issues"]]:
            if issue:
                lines.append("  - " + issue[:500])
    return "\n".join(lines) + "\n"


def main(options):
    report, tables = aggregate(options.directories)
    md = markdown(report)
    if options.save:
        require(not RUNS.is_symlink(), "unsafe output directory")
        prefix = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ-matrix-merge-")
        out = Path(mkdtemp(prefix=prefix, dir=RUNS))
        for key, name in (("csv", "results"), ("attempts", "attempts"), ("defs", "defs")):
            (out / (name+".csv")).write_text(results.csv_text(tables[key]), encoding="utf-8")
        links = "[逐项](results.csv) · [全部请求](attempts.csv) · [按 Def](defs.csv) · [运行索引](summary.json)"
        (out / "review.md").write_text(md + "\n" + links + "\n", encoding="utf-8")
        (out / "summary.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n")
        (out / "runs.txt").write_text("".join(f"{r['role']} {r['run']}\n" for r in report["sources"]))
        print(out, file=sys.stderr)
    print(md if options.format == "md" else results.csv_text(tables[options.format]), end="")
    return int(report["result"] != "PASS")
