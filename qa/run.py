#!/usr/bin/env python3
"""Single entry point. With no arguments only inspect the process list."""
import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import sys
from tempfile import TemporaryDirectory, mkdtemp

sys.dont_write_bytecode = True
import guard
from evidence import QA, CATALOGUE, MECHS, MIXED, NATIVE, check_sources, require
import live


def utc():
    return datetime.now(timezone.utc).isoformat()


def save(folder, report):
    tmp = folder / "summary.tmp"
    tmp.write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n")
    tmp.replace(folder / "summary.json")


def run(fd, mode, options=None):
    guard.setup()
    guard.idle(fd)
    if mode == "check":
        return 0
    if mode in (*live.SEQUENCE, "suite"):
        live.authorize(mode)
    if mode == "matrix-run":
        live.authorize("matrix")
    runs = QA / "runs"
    runs.mkdir(exist_ok=True)
    if runs.is_symlink():
        raise ValueError("unsafe output directory")
    out = Path(mkdtemp(prefix=datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ-") + mode + "-",
                       dir=runs))
    report = dict(mode=mode, started=utc(), lock=str(guard.LOCK), result="FAILED",
                  cpu=sorted(os.sched_getaffinity(0)), rss_limit_bytes=guard.MAX_RSS,
                  file_limit_bytes=guard.MAX_FILE)
    try:
        report["qa_sha256"] = {p.name: live.digest(p) for p in sorted(QA.iterdir())
                               if p.suffix in (".py", ".cs", ".txt")}
        report["catalogue_sha256"] = live.digest(CATALOGUE)
        report["source_targets"] = check_sources()
        report["source_checks"] = dict(native_links=NATIVE, mech_races=list(MECHS), mixed_tool_counts=MIXED)
        with TemporaryDirectory(dir=out, prefix="work-") as directory:
            temp = Path(directory)
            if options is not None:
                import matrix
                matrix.execute(fd, temp, out, options, report)
            elif mode == "prepare":
                import offline
                offline.prepare(fd, temp, out, report)
            elif mode == "selftest":
                import offline
                offline.test(fd, temp, report)
            else:
                live.execute(fd, temp, out, mode, report)
        guard.idle(fd)
        if mode in ("selftest", "prepare"):
            require(live.digest(CATALOGUE) == report["catalogue_sha256"], "native catalogue changed")
        report["post_cleanup"] = dict(conflicts=guard.conflicts(), children=guard.children(os.getpid()))
        require(not any(report["post_cleanup"].values()), "post-cleanup process conflict")
        if mode == "selftest":
            offline.duplicate(fd, out)
            report["checks"].append("locked after work removal")
        guard.check_cancel()
        report["result"] = {"prepare": "COMPILED_OFFLINE", "selftest": "OFFLINE_OK",
                            "matrix-prepare": "COMPILED_OFFLINE", "matrix-selftest": "OFFLINE_OK",
                            "matrix-run": "PAIRED"}.get(mode, "AUTOMATED_CHECKS_OK_REVIEW_DELTAS")
    except Exception as exc:
        report["failure"] = f"{type(exc).__name__}: {exc}"
        raise
    finally:
        report["finished"] = utc()
        report["clean"] = not any(out.glob("work-*"))
        if mode == "matrix-run" and "selection" in report:
            import matrix_results
            try:
                matrix_results.write(out, report)
            except Exception as exc:
                report.update(result="FAILED", report_error=str(exc))
                save(out, report)
                raise
        for name, phase in report.get("phases", {}).items():
            phase["clean"] = report["clean"]
            save(out / name, phase)
        save(out, report)
        print(report["result"], out / "summary.json", flush=True)
    return int(report["result"] in ("FAILED", "INCOMPLETE", "FINDINGS"))


def main():
    if sys.argv[1:2] == ["matrix"]:
        import matrix
        return matrix.main(sys.argv[2:], run)
    parser = argparse.ArgumentParser(description=__doc__)
    parser.epilog = "Weapon selection and offline analysis: qa/run.py matrix --help"
    parser.add_argument("mode", choices=("status", "check", "selftest", "prepare", *live.SEQUENCE, "suite"),
                        default="status", nargs="?", help="all live modes are locked pending release")
    mode = parser.parse_args().mode
    if mode == "status":
        hits = guard.conflicts()
        print(json.dumps({"processes": hits}))
        return 75 if hits else 0
    os.umask(0o077)
    fd = guard.lock()
    try:
        return run(fd, mode)
    finally:
        os.close(fd)


if __name__ == "__main__":
    try:
        sys.exit(main())
    except guard.Busy as exc:
        print(exc, file=sys.stderr)
        sys.exit(75)
    except Exception as exc:
        print(f"{type(exc).__name__}: {exc}", file=sys.stderr)
        sys.exit(1)
