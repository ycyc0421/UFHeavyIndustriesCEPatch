"""Strict wire protocol, paired accounting and read-only reanalysis of matrix runs."""
from collections import Counter
import csv
from hashlib import sha256
from io import StringIO
import json
import re
import signal

from evidence import CE, UF, GPU, QA, check_hooks, require
from snapshot import digest, fingerprint

SIDES = ("baseline", "patched")
TAG = "UFHI_MATRIX_RESULT"
LEVEL = re.compile(r"^(?:\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d+\s+)?"
                   r"(INFO|WARN|WARNING|ERROR|FATAL)\s+(?:\[[^]]+\] )?(.*)$")
GRAPHIC = re.compile(r"Error in ParallelForEach\(\): System\.Exception: [\w.-]+"
                     r"(?:\.lifeStages\[\d+\]\.bodyGraphicData|\.graphicData)$")
MISSING_CLASS = re.compile(
    r"(?:Exception loading [^:]*: (?:System\.(?:Argument)?Exception: )?)?"
    r"(?:Could not find (?:a type named|type named|class)|Could not resolve type) "
    r"""['"]?UFLIFB\.CompProperties_BuildingDrawExtraFourRot['"]?"""
    r"(?:(?: from node | while resolving node ).*|\.?)")
EXCEPTION = re.compile(r"\b[\w.]*Exception\b")
ANSI = re.compile(r"\x1b\[[\d;]*m")
CONSOLE_ERROR = re.compile(r"^(?:\d\d:\d\d:\d\d\s+)?(ERROR|FATAL)\s+(.*)$")
FIELDS = ("batch", "id", "pack", "kind", "defName", "ownerPack", "owner", "mode", "family", "scenario", "status", "label")


def classify(text, profile):
    if text.startswith(GPU) and text[len(GPU):].strip() and not EXCEPTION.search(text):
        return "gpu"
    if GRAPHIC.fullmatch(text):
        return "graphics"
    if profile == "full17" and MISSING_CLASS.fullmatch(text):
        return "ufpc_generator"
    return "unexpected"


def trial_stack(lines, line_no):
    trial = False
    for frame in lines[line_no:line_no + 128]:
        if LEVEL.match(frame):
            break
        if frame.strip().startswith("at UFHIWeaponQA.Trial.Cleanup("):
            return False
        if frame.strip().startswith("at UFHIWeaponQA.Trial."):
            trial = True
    return trial


def bounds_origin(text):
    """Require the CE frame. A similar exception message alone is insufficient."""
    if "CombatExtended.BoundsInjector.BoundMap(" not in text:
        return ""
    if re.search(r"Exception ticking Fragment_(Small|Large)\d+", text):
        return "fragment"
    if "TryIssueJobPackage" in text:
        return "job"
    return "collision" if "CheckCellForCollision" in text else "other"


def special_proof(scenario, evidence, detail):
    """Reject incomplete positive wire results for the dedicated diagnostics."""
    if scenario == "power":
        return (evidence == "generator-fueled-output" and "generatorSpawn=True" in detail
                and "spentShell=True" in detail and "output=0/250000 powerOn=True" in detail
                and re.search(r"\bdrawInstance=\S+/[^\s,]+(?: |$)", detail) is not None)
    if scenario == "bare":
        return (evidence == "bare-ground-fire" and "sweepSteps=60 " in detail
                and re.search(r"\bgroundFires=[1-9]\d*\b", detail) is not None)
    if scenario in ("emp2", "emp3"):
        return (evidence == "emp-stun" and "emp=True/True" in detail and "primary=1 " in detail
                and re.search(r"\bempTicks=[1-9]\d*\b", detail) is not None)
    if scenario == "exposed":
        parts = detail.split(" | ")
        return len(parts) == 3 and all(
            part.startswith(f"run{i+1}=PASS/exposed-target-damage ") and
            f"control={i} exposed=True contacts=0" in part and "debits=0 " in part and
            re.search(r"\btargetDamage=(?:[1-9]\d*(?:\.\d+)?|0\.0*[1-9]\d*)\b", part)
            for i, part in enumerate(parts))
    return True


def behavior_proof(ident, scenario, evidence, detail, patched):
    from matrix import SWORD
    from closeout import LANCE

    def number(field, text=detail):
        match = re.search(rf"\b{field}=(\d+)\b", text)
        return int(match[1]) if match else -1

    if scenario == "detached":
        return (patched and ident == LANCE and evidence == "controlled-sra-fire"
                and "controlledFire=True" in detail and "detachedEligible=True" in detail
                and number("removedId") > 0 and number("guardEntries") == 2
                and all(number(k) == 1 for k in ("guardLegal", "guardForwarded", "guardRejected",
                                                "refusedControl", "attachedPawns", "fireStarts", "attachCalls"))
                and all(number(k) == 0 for k in ("hits", "attempts", "groundCalls", "detachedCalls", "nullMap"))
                and 1 <= number("legalRolls") <= 12 and 1 <= number("detachedRolls") <= 12
                and number("fireChecks") == number("legalRolls") + number("detachedRolls"))
    if scenario == "heavyemp":
        return ("target=Mech_Apocriton " in detail and "needEmp=True" in detail and "emp=True/True" in detail
                and evidence.startswith("emp-stun") and number("empTicks") > 0
                and re.search(r"\btargetDamage=(?:[1-9]\d*(?:\.\d+)?|0\.0*[1-9]\d*)\b", detail) is not None)
    if ident == LANCE and scenario == "fragile":
        runs = detail.split(" | ")
        if len(runs) != 3 or "beamMissing=none" not in detail:
            return False
        for i, run in enumerate(runs, 1):
            if (not run.startswith(f"run{i}=PASS/") or number("sweepSteps", run) != 60
                    or number("nullMap", run) != 0 or number("pawnFollowUps", run) < 1):
                return False
            if patched and (number("guardLegal", run) != number("guardForwarded", run)
                            or number("guardEntries", run) != number("guardLegal", run) + number("guardRejected", run)
                            or number("detachedCalls", run) != 0):
                return False
        return (any(number("attachedPawns", r) > 0 and re.search(r"\battachedFire=\d+/\d+@\d+", r)
                    and (not patched or number("guardForwarded", r) > 0)
                    for r in runs) and (not patched or any(number("guardRejected", r) >= number("rejectedPawns", r) > 0
                                                         and re.search(r"\brejectedAt=\d+@\d+", r)
                                                         for r in runs)))
    if ident == "dragoon.gear.KTMD_Apparel_ShoulderCannon.verb1" and scenario == "basic":
        orders = re.findall(r"\border(\d+)=(\d+)-(\d+)/(\d+)>(\d+)/(\d+)/(\d+)/(\d+)/([\d.]+)(?= |$)", detail)
        if (evidence != "four-orders-dry-reload" or "burstXml=2 burstLive=1" not in detail
                or "shoulderJobs=4 dryRejected=True reloaded=4 readyAgain=True" not in detail
                or "charges=4/0 " not in detail or "reloadParts=4 consumed=True" not in detail
                or len(orders) != 4 or any(number(key) != 4 for key in
                    ("attempts", "success", "primary", "launches", "blasts", "blastStarts", "debits203"))):
            return False
        previous = 0
        for i, (index, start, end, before, after, *_, damage) in enumerate(orders, 1):
            if (int(index) != i or not previous <= int(start) < int(end)
                    or (int(before), int(after)) != (5-i, 4-i)
                    or not re.fullmatch(r"\d+(?:\.\d+)?", damage) or float(damage) <= 0):
                return False
            previous = int(end)
        jobs = {number("job" + str(i)) for i in range(1, 5)}
        return len(jobs) == 4 and -1 not in jobs and all(len({o[column] for o in orders}) == 4 for column in (5, 6, 7))
    if ident == SWORD and scenario in ("basic", "deflect", "riposte"):
        if (number("directCuts") != 1 or not 0 < number("directTick") < number("sectorTick")
                or number("sectorVictims") < 1 or number("blastStarts") != 1 or "settlements=1/2 " not in detail):
            return False
        if scenario == "deflect":
            return (evidence == "sweep-direct-sector-34" and number("direct34") > 0 and number("sector34") > 0
                    and detail.count("/KTMD_ENERGYSword/") >= 2 and detail.count("/Blunt/34/34/False") >= 2)
        if number("positive") < 2:
            return False
        if scenario == "riposte":
            return (evidence == "controlled-ce-riposte" and number("counterSelected") == 1
                    and "selectedCounter=Exosuit.Verb_MeleeSweep " in detail and number("attempts") == 0)
        return evidence == "sweep-direct-sector" and number("attempts") == number("success") == 1
    return True


def inspect(data, record, console, *, legacy=False):
    """Record every valid result before failing the stage, even for interrupted maps."""
    expected = {tuple(k) for k in record["expected"]}
    require(len(expected) == len(record["expected"]) > 0, "empty or duplicate request")
    markers = record["markers"] = []
    issues = record["issues"] = []
    events = record["events"] = []
    counts = record["diagnostics"] = Counter()
    first = record["first"] = {}
    errors = record["error_lines"] = Counter()
    warnings = record["warnings"] = Counter()
    seen = Counter()
    loaded = set()
    begin = f"QA matrix begin rows={len(expected)} patched={record['patched']} ammo={record.get('ammo', 'on') == 'on'}"
    end = f"QA matrix complete rows={len(expected)}"
    opened = False
    closed = False
    lines = data.splitlines()
    pending = []
    row_warnings = []
    action_errors = Counter()
    record["action_errors"] = []
    ordered = [tuple(key) for key in record["expected"]]
    for line_no, line in enumerate(lines, 1):
        match = LEVEL.match(line)
        if not match:
            # JobUtility writes its exception type on the next physical line
            # inside the same Verse error. Keep it attached to the failed action.
            if (pending and pending[-1]["line"] == line_no - 1
                    and pending[-1]["message"].startswith("JobDriver threw exception in toil ")
                    and re.match(r"^System\.\w+Exception: ", line)
                    and lines[line_no:line_no+1] and lines[line_no].startswith("[Ref ")):
                pending[-1]["exception"] = line
                continue
            if line.startswith(("Unhandled exception", "Fatal error.", "[Coroutine] System.", TAG)) or (
                    line and not line[0].isspace() and re.search(r"\b(?:FATAL|ERROR|System\.\w+Exception)\b", line)):
                issues.append(f"L{line_no} unframed log: {line[:200]}")
            continue
        level, text = match.groups()
        if level in ("ERROR", "FATAL"):
            category = "fatal" if level == "FATAL" else classify(text, record["profile"])
            if (category == "unexpected" and opened and not closed and not text.startswith("QA failed ")
                    and trial_stack(lines, line_no)):
                # Trial runs synchronously in TSV order. ErrorOnce and an earlier
                # firstError can leave no copy of this diagnostic in the result.
                entry = dict(line=line_no, message=text)
                stack = [text]
                for frame in lines[line_no:line_no + 128]:
                    if LEVEL.match(frame):
                        break
                    stack.append(frame)
                origin = bounds_origin("\n".join(stack))
                if origin:
                    entry["ce_bounds"] = origin
                pending.append(entry)
                category = "action_error"
            counts[category] += 1
            first.setdefault(category, line_no)
            if category not in ("gpu", "action_error"):
                errors[text] += 1
            if category in ("fatal", "unexpected"):
                issues.append(f"L{line_no} {category}: {text[:300]}")
        elif level in ("WARN", "WARNING"):
            warnings[text] += 1
            if opened and not closed and trial_stack(lines, line_no):
                row_warnings.append(dict(line=line_no, message=text))
            if ("[UFHI.Shields]" in text and "bridge unavailable" in text) or EXCEPTION.search(text):
                issues.append(f"L{line_no} {text}")
        if level != "INFO":
            continue
        loaded.update(k for k in (CE, UF) if k in text and not text.startswith(TAG))
        if text.startswith("QA "):
            markers.append(text)
        if text.startswith("QA matrix begin"):
            if opened or closed or text != begin:
                issues.append(f"L{line_no} wrong begin: {text}")
            opened = True
        elif text.startswith("QA matrix complete"):
            if not opened or closed or text != end:
                issues.append(f"L{line_no} wrong completion: {text}")
            closed = True
        elif text.startswith(TAG):
            parts = text.split("\t")
            if len(parts) != 6 or parts[0] != TAG or not opened or closed:
                issues.append(f"L{line_no} malformed or misplaced result")
                continue
            _, ident, scenario, status, evidence, detail = parts
            key = ident, scenario
            if len(events) >= len(ordered) or ordered[len(events)] != key:
                issues.append(f"L{line_no} unexpected result order {key}")
            seen[key] += 1
            if key not in expected or seen[key] != 1:
                issues.append(f"L{line_no} extra or duplicate {key}")
            if status not in ("PASS", "FAIL", "BLOCKED", "SKIP"):
                issues.append(f"L{line_no} invalid status {status}")
            if not evidence.strip() or not detail.strip() or (status == "PASS" and evidence.strip().lower() == "none"):
                issues.append(f"L{line_no} {status} without evidence or detail")
            if status == "PASS" and not special_proof(scenario, evidence, detail):
                issues.append(f"L{line_no} missing {scenario} proof")
            if status == "PASS" and not legacy and not behavior_proof(ident, scenario, evidence, detail, record["patched"]):
                issues.append(f"L{line_no} missing {ident}/{scenario} behavior proof")
            if evidence == "cleanup" or any(problem in detail for problem in ("observer setup:", "previous fixture cleanup failed",
                    "requires isolated QA", "lost isolated world", "invalid TSV row", "err=cleanup:",
                    "clock stopped or isolation lost", " cleanup=",
                    "world strike requires a new exclusive one-row world", "unexpected map ownership")):
                issues.append(f"L{line_no} broken fixture {detail[:160]}")
            settings = re.findall(r"\bammoOn=(\S+)", detail)
            if any(setting != str(record.get("ammo", "on") == "on") for setting in settings):
                issues.append(f"L{line_no} inconsistent row ammo")
            event = dict(id=ident, scenario=scenario, status=status, evidence=evidence, detail=detail, line=line_no)
            if row_warnings:
                event["action_warnings"] = row_warnings
                row_warnings = []
            if pending:
                action_errors.update(item["message"] for item in pending)
                record["action_errors"].append(dict(id=ident, scenario=scenario, errors=pending))
                event["action_errors"] = pending
                pending = []
            if (event.get("action_errors") or detail.startswith("runner=") or EXCEPTION.search(detail)
                    or re.search(r"\berrors=[1-9]\d*\b", detail)):
                event.update(raw_status=status, status="FAIL")
            if scenario == "power" and record["patched"] and counts["ufpc_generator"]:
                event.update(raw_status=status, status="FAIL", load_error="ufpc_generator")
            events.append(event)
        elif EXCEPTION.search(text) or text.startswith("QA failed "):
            issues.append(f"L{line_no} {text[:200]}")
    if pending:
        issues.append(f"L{pending[0]['line']} unmatched action error")
    if row_warnings:
        issues.append(f"L{row_warnings[0]['line']} unmatched trial warning")
    if not opened or not closed:
        issues.append("missing begin or completion")
    if loaded != {CE, UF}:
        issues.append("missing CE or UFHI startup")
    hooks = sum(m.startswith("QA hook ") for m in markers)
    if [m for m in markers if m.startswith("QA runtime ")] != [f"QA runtime complete hooks={hooks}"]:
        issues.append("missing or incorrect runtime audit")
    try:
        check_hooks(record, record["patched"], legacy=legacy)
    except ValueError as exc:
        issues.append(str(exc))
    for key in sorted(expected - set(seen)):
        issues.append("missing " + "/".join(key))
    if console.is_file():
        record["console_sha256"] = digest(console)
        console_counts = record["console_diagnostics"] = Counter()
        for n, raw in enumerate(console.read_text(errors="replace").splitlines(), 1):
            line = ANSI.sub("", raw)
            error = CONSOLE_ERROR.match(line)
            if error:
                category = "fatal" if error[1] == "FATAL" else classify(error[2], record["profile"])
                if category == "unexpected" and action_errors[error[2]]:
                    action_errors[error[2]] -= 1
                    category = "action_error"
                console_counts[category] += 1
                if category in ("fatal", "unexpected") or console_counts[category] > counts[category]:
                    issues.append(f"console L{n} {category}: {line[:200]}")
            elif line.startswith(("[Coroutine] System.", "Unhandled exception", "Fatal error.")):
                issues.append(f"console L{n}: {line[:200]}")
    else:
        issues.append("missing console")
    record["log_sha256"] = sha256(data.encode()).hexdigest()
    require(not issues, "matrix stage: " + " | ".join(issues[:4]))


def compare(batch):
    before, after = (batch[k] for k in SIDES)
    old, new = (Counter(s["error_lines"]) for s in (before, after))
    warn_old, warn_new = (Counter(s["warnings"]) for s in (before, after))
    batch["delta"] = dict(added=new-old, removed=old-new, warnings_added=warn_new-warn_old,
                          warnings_removed=warn_old-warn_new,
                          ufpc_load=[s["diagnostics"].get("ufpc_generator", 0) for s in (before, after)],
                          gpu=after["diagnostics"].get("gpu", 0)-before["diagnostics"].get("gpu", 0))
    def actions(side):
        return Counter(f"{item['id']}/{item['scenario']} {error['message']}"
                       for item in side.get("action_errors", []) for error in item["errors"])

    old_actions, new_actions = actions(before), actions(after)
    batch["delta"].update(actions_added=new_actions-old_actions, actions_removed=old_actions-new_actions)


def check_delta(batch):
    delta = batch["delta"]
    require(not delta["added"] and delta["gpu"] <= 0, "matrix errors increased")


def compact(batch):
    # Full traces live in the paired logs. Avoid duplicating hundreds of
    # Harmony entries and graphics messages in every batch of summary.json.
    for name in SIDES:
        if name in batch:
            side = batch[name]
            side["warning_count"] = sum(side.pop("warnings", {}).values())
            for key in ("markers", "hook_targets", "error_lines"):
                side.pop(key, None)


def baseline_status(row, event):
    # Preserve the wire status separately. A genuine failed control or a
    # missing fixture must never become an expected baseline omission.
    if (row["scenario"] == "empty" and row["kind"] in ("ranged", "turret", "mech", "gear")
            and event["status"] in ("BLOCKED", "SKIP") and not event.get("action_errors")
            and re.match(r"^reason=bind:no ranged CE magazine for empty control(?: seed=|$)", event["detail"])
            and not re.search(r"\bmag=(?!-1/-1\b)", event["detail"])):
        return "N/A"
    return event["status"]


def outcome(left, right, verified, review=None):
    if not verified:
        return "INCOMPLETE"
    a, b = left["status"], right["status"]
    if a == "N/A" and b == "PASS":
        if (right["evidence"] == "dry-rejection" and not right.get("action_warnings")
                and not re.search(r"\bwarnings=[1-9]\d*\b", right["detail"])):
            return "PATCH_ONLY_PASS"
        return "REVIEW"
    if a == b == "PASS":
        if review is None:
            review = review_changes(left, right, changed_fields(left, right))
        if review:
            return "REVIEW"
        if (left["evidence"], left["detail"]) != (right["evidence"], right["detail"]):
            return "PASS_CHANGED"
        return "PASS"
    if a == b == "FAIL":
        return "BOTH_FAIL"
    if b == "FAIL":
        return "REGRESSION" if a == "PASS" else "PATCH_FAIL"
    if a == "FAIL" and b == "PASS":
        return "BASELINE_FAIL"
    if a == "PASS":
        return "LOST_COVERAGE"
    return "UNCOVERED"


def verified_stage(side, expected):
    return (side.get("verified") and side.get("expected") == expected and not side.get("issues")
            and not side.get("failure") and side.get("drained") and side.get("game_gone")
            and side.get("postcheck") == "idle" and side.get("work_removed") and side.get("children") == []
            and side.get("mount_check") and side.get("packages") == side.get("expected_packages")
            and side.get("game_pid") and side.get("returncode") in (0, -signal.SIGTERM)
            and not any(k in side for k in ("assertion", "runtime_assertion", "escalated"))
            and side.get("stop") == "markers" and side.get("verified_before") and side.get("verified_after"))


def changed_fields(left, right):
    """Keep all observations of a field, including multiple fragile repetitions."""
    def fields(event):
        data = {"status": event["status"], "evidence": event.get("evidence")}
        for field in ("action_errors", "action_warnings"):
            data[field] = [item["message"] for item in event.get(field, [])]
        for name, value in re.findall(r"(?:^| )(\w+)=(.*?)(?= \w+=|$)", event.get("detail", "")):
            data.setdefault("detail." + name, []).append(value)
        return data
    a, b = fields(left), fields(right)
    changed = sorted(k.removeprefix("detail.") for k in a.keys() | b.keys() if a.get(k) != b.get(k))
    if not changed and left.get("detail") != right.get("detail"):
        changed.append("detail")
    return ",".join(changed)


def review_changes(left, right, changed):
    """Only a pure map translation is automatically immaterial."""
    if left["status"] != "PASS" or right["status"] != "PASS" or not changed:
        return ""
    fields = set(changed.split(","))
    if fields & {"from", "to"}:
        def displacement(event):
            positions = re.findall(r"\bfrom=(-?\d+),(-?\d+) to=(-?\d+),(-?\d+)", event["detail"])
            return [(int(x2)-int(x1), int(y2)-int(y1)) for x1, y1, x2, y2 in positions]

        movement = displacement(left)
        if movement and movement == displacement(right):
            fields -= {"from", "to"}
    return ",".join(sorted(fields))


def account(report):
    """Left join from the frozen request, never from the set of observed results."""
    grouped = {}
    for row in report["selection"]:
        grouped.setdefault(row["batch"], []).append(row)
    records = []
    for number, rows in grouped.items():
        folder = f"batch-{number:04d}"
        batch = report.get("stages", {}).get(folder, {})
        expected = [[r["id"], r["scenario"]] for r in rows]
        valid = ("delta" in batch and not batch["delta"]["added"] and batch["delta"]["gpu"] <= 0
                 and batch.get("count") == len(rows))
        indexed = {}
        for name in SIDES:
            side = batch.get(name, {})
            events = side.get("events", [])
            indexed[name] = {(e["id"], e["scenario"]): e for e in events}
            valid = valid and verified_stage(side, expected) and len(indexed[name]) == len(events) == len(rows)
            valid = valid and side.get("patched") == (name == "patched") and side.get("profile") == report["profile"]
        for row in rows:
            record = {k: row.get(k, "") for k in FIELDS}
            record["ownerPack"] = record["ownerPack"] or row["pack"]
            record["applicability"] = row.get("applicability", "historical")
            record["catalog_status"] = record.pop("status")
            key = row["id"], row["scenario"]
            pair = []
            for name in SIDES:
                event = indexed[name].get(key, {"status": "MISSING"})
                status = baseline_status(row, event) if name == "baseline" else event["status"]
                pair.append(dict(event, status=status))
                record[name] = status
                record[name+"_raw"] = event.get("raw_status", event["status"])
                record[name+"_actions"] = json.dumps(event.get("action_errors", []), ensure_ascii=False)
                record[name+"_warnings"] = json.dumps(event.get("action_warnings", []), ensure_ascii=False)
                record[name+"_evidence"] = event.get("evidence", "")
                record[name+"_detail"] = event.get("detail", "")
                missing = re.search(r"\bbeamMissing=(\S+)", record[name+"_detail"])
                record[name+"_beam_missing"] = missing[1] if missing else ""
                origins = {item["ce_bounds"] for item in event.get("action_errors", []) if "ce_bounds" in item}
                if not origins and bounds_origin(record[name+"_detail"]):
                    origins.add(bounds_origin(record[name+"_detail"]))
                record[name+"_ce_bounds"] = ",".join(sorted(origins))
                record[name+"_ufpc_load_errors"] = (batch[name]["diagnostics"].get("ufpc_generator", 0)
                    if "diagnostics" in batch.get(name, {}) else "")
                record[name+"_log"] = f"{folder}/{name}.log" if name in batch else ""
                record[name+"_line"] = event.get("line", "")
                record[name+"_exit"] = batch.get(name, {}).get("returncode", "")
            record["changed_fields"] = changed_fields(*pair)
            review = review_changes(*pair, record["changed_fields"])
            if row["scenario"] == "power" and batch.get("delta", {}).get("ufpc_load") != [1, 0]:
                review = (review + ",ufpc_load").lstrip(",")
            record["delta"] = outcome(*pair, valid and all(e["status"] != "MISSING" for e in pair), review)
            record["review_fields"] = review or ("empty evidence/warnings" if record["delta"] == "REVIEW" else "")
            record["retry"] = record["delta"] not in ("PASS", "PASS_CHANGED", "PATCH_ONLY_PASS")
            records.append(record)
    clean = report.get("clean") and report.get("post_cleanup") == {"conflicts": [], "children": []}
    summarize(report, records, clean and not report.get("failure"))
    return records


def summarize(report, records, clean=True):
    counts = report["outcomes"] = Counter(r["delta"] for r in records)
    report["uncovered"] = sum(any(r[s] in ("BLOCKED", "SKIP", "MISSING") for s in SIDES)
                              or r["delta"] == "INCOMPLETE" for r in records)
    report["failures"] = sum(any(r[s] == "FAIL" for s in SIDES) for r in records)
    report["review"] = counts["REVIEW"]
    report["not_applicable"] = sum(r["baseline"] == "N/A" for r in records)
    report["both_pass"] = sum(r["baseline"] == r["patched"] == "PASS" and r["delta"] != "INCOMPLETE"
                              for r in records)
    report["by_side"] = {name: Counter(r[name] for r in records) for name in SIDES}
    if not records or not clean or counts["INCOMPLETE"]:
        report["result"] = "INCOMPLETE"
    elif any(r["retry"] for r in records):
        report["result"] = "FINDINGS"
    else:
        report["result"] = "PASS"


def csv_text(records):
    stream = StringIO()
    fields = list(records[0])
    header = ["weapon_mode" if key == "mode" else key for key in fields]
    require(len(header) == len(set(header)), "duplicate CSV fields")
    writer = csv.writer(stream)
    writer.writerow(header)
    for row in records:
        require(row.keys() == records[0].keys(), "inconsistent CSV fields")
        writer.writerow(row[key] for key in fields)
    return stream.getvalue()


def render(report, records, fmt):
    if fmt == "csv":
        common = {k: report.get(k, "") for k in ("version", "profile", "patch_fingerprint", "catalog_sha256",
                                                 "probe_sha256", "selection_sha256", "result")}
        common.update(run_mode=report["mode"], ammo=report.get("ammo", "on"))
        return csv_text([common | row for row in records])
    title = "武器矩阵对照" if report["mode"] == "matrix-run" else "离线模拟 · 合成武器矩阵对照"
    text = ["# " + title, "", f"**{report['result']}** · {report.get('version','?')} · {report['profile']} · {report['started']}",
            "", f"整包 `{report.get('patch_fingerprint','未冻结')}`，清单 `{report['catalog_sha256']}`。",
            f"CE 实物弹药 {report.get('ammo', 'on')}，探针 {report.get('probe_sha256', '模拟')}。",
            f"基线不适用 {report['not_applicable']}，双方通过 {report['both_pass']}，待复查 {report['review']}。",
            f"场景 {', '.join(dict.fromkeys(r['scenario'] for r in records))}，"
            f"选择指纹 `{report['selection_sha256']}`。",
            f"目录 {report['catalog_size']} 行，选中 {len(set(r['id'] for r in records))} 个 ID、{len(records)} 个场景组合，"
            f"每批最多 {report['batch_size']} 项。失败 {report['failures']}，未覆盖或证据不完整 {report['uncovered']}。",
            "", " · ".join(f"{k} {v}" for k,v in report["outcomes"].items()),
            "", "[逐项选择、证据和差分](results.csv) · [指纹和运行记录](summary.json)", ""]
    if report.get("failure"):
        text.extend(["执行中止 " + report["failure"][:500], ""])
    text += ["| 批次 | 阶段 | PASS / FAIL / BLOCKED / SKIP | GPU / 图形 / UFPC / 动作错误 / 其它错误 / 致命 | 警告 | 证据 |",
             "| --- | --- | --- | --- | --- | --- |"]
    notes = []
    for folder, batch in report.get("stages", {}).items():
        for name in SIDES:
            side = batch.get(name)
            if not side:
                text.append(f"| {folder} | {name} | 未执行 | — | — | — |")
                continue
            status = Counter(e["status"] for e in side.get("events", []))
            counts = "/".join(str(status[k]) for k in ("PASS","FAIL","BLOCKED","SKIP"))
            diag = "/".join(str(side.get("diagnostics", {}).get(k,0)) for k in
                            ("gpu","graphics","ufpc_generator","action_error","unexpected","fatal"))
            log = f"{folder}/{name}.log"
            warnings = side.get("warning_count", sum(side.get("warnings", {}).values()))
            text.append(f"| {folder} | {name} exit={side.get('returncode', '?')} | {counts} | {diag} | {warnings} | "
                        f"[日志]({log}) · [控制台]({folder}/{name}.console) |")
            for category, line in side.get("first", {}).items():
                notes.append(f"- {folder} {name} [{category} 首行]({log}#L{line})")
            for issue in side.get("issues", [])[:4]:
                notes.append(f"- {folder} {name} {issue}")
            for action in side.get("action_errors", []):
                for error in action["errors"]:
                    tag = " CE Bounds/" + error["ce_bounds"] if "ce_bounds" in error else ""
                    notes.append(f"- {folder} {name} {action['id']} {action['scenario']} "
                                 f"[L{error['line']}]({log}#L{error['line']}){tag} {error['message']}")
        if "delta" in batch:
            delta = batch["delta"]
            if "ufpc_load" in delta and report["profile"] == "full17":
                old, new = delta["ufpc_load"]
                notes.append(f"- {folder} UFPC 发电机缺类 {old} → {new}。")
            notes.append(f"- {folder} 错误 +{sum(delta['added'].values())} / −{sum(delta['removed'].values())}"
                         f"，动作错误 +{sum(delta['actions_added'].values())} / −{sum(delta['actions_removed'].values())}"
                         f"，GPU {delta['gpu']:+d}，警告 +{sum(delta['warnings_added'].values())} / −{sum(delta['warnings_removed'].values())}。")
    text += ["", "UFPC 单列项仅匹配完整组合的 UFLIFB.CompProperties_BuildingDrawExtraFourRot 缺类型。"
             "PASS_CHANGED 仅含地图平移。REVIEW 表示观察结果变化需要复查。", "", *notes, "", "## 失败、未覆盖与待复查", ""]
    for row in records:
        for side in SIDES:
            missing = row.get(side+"_beam_missing")
            if missing and missing != "none":
                text.append(f"- {row['id']} {side} 附火未覆盖 {missing}")
    unresolved = sorted((r for r in records if r["retry"]),
                        key=lambda r: (r["delta"] != "REGRESSION", "FAIL" not in (r["baseline"], r["patched"])))
    for r in unresolved[:40]:
        text.append(f"- 批 {r['batch']} `{r['id']}` {r['scenario']} · {r['baseline']} → {r['patched']} · "
                    f"{r['delta']} {r['review_fields']}")
    if len(unresolved) > 40:
        text.append(f"- 另 {len(unresolved)-40} 项见 CSV。")
    if not unresolved:
        text.append("无。")
    return "\n".join(text) + "\n"


def write(out, report):
    records = account(report)
    for filename, fmt in (("results.csv", "csv"), ("review.md", "md")):
        tmp = out / (filename + ".tmp")
        tmp.write_text(render(report, records, fmt), encoding="utf-8")
        tmp.replace(out / filename)


def replay(directory, *, allow_fixture=False):
    """Reparse raw logs, distrust missing or changed files and retain pending keys."""
    directory = directory.resolve(strict=True)
    require(directory.parent == QA / "runs", "expected a qa/runs matrix directory")
    report = json.loads((directory / "summary.json").read_text())
    if allow_fixture and report["mode"] == "matrix-selftest":
        directory = directory / "simulation"
        report = json.loads((directory / "summary.json").read_text())
        require(report["mode"] == "synthetic", "wrong simulation")
        return reconcile(directory, report)
    require(report["mode"] == "matrix-run", "need a matrix run, not an offline fixture")
    if report.get("stages"):
        snapshot = json.loads((directory / "snapshot.json").read_text())
        require(all(report["snapshot"][key] == fingerprint(snapshot) for key in ("before", "copy", "after")),
                "snapshot digest mismatch")
        require(snapshot["qa/weapons/catalog.json"] == report["catalog_sha256"]
                and digest(directory / "integration-manifest.json") == report["manifest_sha256"]
                == snapshot["integration-manifest.json"], "manifest or catalog changed")
        patch = {name[4:]: value for name, value in snapshot.items() if name.startswith("mod/")}
        manifest = json.loads((directory / "integration-manifest.json").read_text())
        require(fingerprint(patch) == report["patch_fingerprint"] == manifest["patch_fingerprint"]
                == report.get("requested_patch", report["patch_fingerprint"])
                and patch == report["patch"] == manifest["patch"],
                "package mismatch")
        report["environment_sha256"] = fingerprint(dict(game=report["game_inputs"], dependencies={
            name: value for name, value in snapshot.items() if name.startswith("dep")}))
    return reconcile(directory, report)


def reconcile(directory, report):
    from matrix import assignment, tsv, profile_ids, PROBE
    selected = report["selection"]
    ammo = report.setdefault("ammo", "on")
    require(ammo in ("on", "off"), "invalid ammo setting")
    require(selected and sha256(tsv(selected)).hexdigest() == report["selection_sha256"], "selection mismatch")
    require(len({(r["id"],r["scenario"]) for r in selected}) == len(selected), "duplicate selection")
    require(report["profile"] in ("full17", "core11") and report["packages"] == profile_ids(report["profile"]),
            "profile order mismatch")
    policy = report.get("batch_policy", "fixed")
    require(policy in ("fixed", "exclusive-world") and 1 <= report["batch_size"] <= 50, "invalid batch policy")
    planned = assignment(selected, report["batch_size"], exclusive=policy == "exclusive-world")
    for row, number in zip(selected, planned):
        require(row["batch"] == number, "invalid batch membership")
    numbers = sorted({r["batch"] for r in selected})
    require(set(report.get("stages", {})) <= {f"batch-{n:04d}" for n in numbers}, "unexpected batch")
    for number in numbers:
        folder = f"batch-{number:04d}"
        batch = report.get("stages", {}).get(folder, {})
        batch.pop("delta", None)
        rows = [r for r in selected if r["batch"] == number]
        path = directory / folder
        for name in SIDES:
            if name not in batch:
                continue
            side = batch[name]
            previous = side.get("log_sha256"), side.get("console_sha256")
            side.update(events=[], issues=[], diagnostics={}, first={}, action_errors=[])
            side.pop("warning_count", None)
            try:
                require(side.get("ammo", "on") == ammo, "ammo mismatch")
                raw = (path / "rows.tsv").read_bytes()
                require(raw == tsv(rows) and batch["rows_sha256"] == sha256(raw).hexdigest(), "wrong rows.tsv")
                log = (path / (name + ".log")).read_bytes().decode("utf-8")
                inspect(log, side, path / (name + ".console"), legacy="matrix_audit" not in report)
                require(previous == (side["log_sha256"], side["console_sha256"]), "log digest mismatch")
                if report["mode"] == "matrix-run":
                    probe = side["assemblies"]["Check"]
                    require(probe["matched"] and probe["sha256"] == report["probe_sha256"], "probe mismatch")
                packages = report["packages"] if name == "patched" else report["packages"][:-1]
                require(side["packages"] == [*packages, PROBE] and
                        [m for m in side["markers"] if m.startswith("QA packages ")] ==
                        ["QA packages " + ",".join(side["packages"])], "runtime package mismatch")
            except (OSError, ValueError, KeyError) as exc:
                side["verified"] = False
                side["issues"].append(str(exc)[:250])
        if all("error_lines" in batch.get(k,{}) for k in SIDES):
            compare(batch)
            try:
                check_delta(batch)
            except ValueError as exc:
                batch["patched"]["issues"].append(str(exc))
        compact(batch)
    return report, account(report)
