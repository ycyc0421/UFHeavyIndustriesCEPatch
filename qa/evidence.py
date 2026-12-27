from collections import Counter
from pathlib import Path
import re
import xml.etree.ElementTree as ET

QA = Path(__file__).resolve().parent
ROOT = QA.parent
FAMILY = ("Gun_KTPLASMAAC", "Gun_KTPLASMACANNON", "KT_BIO_CATGIRL_Grenadelauncher",
          "Gun_KTRAILAUTOGUN", "Gun_KTRAILGUN", "KT_BIO_CATGIRL_Railgun",
          "Gun_KTMEGARAILCANNON", "Gun_ElectromagneticCannon",
          "KT_Plasma_Pistol", "KT_Plasmagun", "KT_Splitter_Gun", "KT_HPLASMA",
          "KT_HPLASMA_Grenade", "KT_SealRailgun")
LOAD_SOURCES = [QA / "Coverage.cs", QA / "LoadAudit.cs", ROOT / "tools/Probe.cs"]
MAP_SOURCES = [QA / "EquipmentProbe.cs", QA / "ToolProbe.cs", QA / "GearProbe.cs",
               QA / "CombatProbe.cs", QA / "DeflectorProbe.cs", QA / "WalkerFieldProbe.cs",
               QA / "ShieldProbe.cs", QA / "PayloadProbe.cs", QA / "DomeProbe.cs", QA / "ArmsProbe.cs",
               ROOT / "tools/MapProbe.cs", ROOT / "tools/FamilyProbe.cs"]
TARGETS = [line.split() for line in (QA / "targets.txt").read_text().splitlines()]
GPU = "Combat Extended :: AsyncGPUReadback failed for "
CE = "Combat Extended :: Checking VGE2"
UF = "UF Heavy Industries Complete"
LASERS = {"KT_Pistol": (60, 3, 20, 26), "KT_SMG": (90, 5, 20, 32),
          "KT_HSMG": (75, 3, 22, 34), "KT_AR": (90, 3, 37, 55)}
RELOAD = {**{name: row[0] for name, row in LASERS.items()},
          "KT_Plasma_Pistol": 12, "KT_Plasmagun": 24, "KT_Splitter_Gun": 4,
          "KT_HPLASMA": 90, "KT_HPLASMA_Grenade": 6, "KT_SealRailgun": 6}
MECHS = {"KT_GALO": 2, "KT_Drone_GALO": 2, "KT_Drone_Ghost": 3, "KT_BIO_CATGIRL_fabricor": 0,
         "KT_BIO_CATGIRL_logistics": 0, "KT_AG_TANK": 1, "KT_Main_battlewalker": 1}
MIXED = {"KT_AG_TANK_Turret": 1, "KT_AG_TANK_turret_AAGUN": 1, "KT_AG_TANK_turret_Rocket": 1,
         "KT_Main_battlewalker_main_gun": 1, "KT_Battle_walker_main_autogun": 1,
         "KT_Battle_walker_main_gatling_gun": 1, "KT_Drone_Ghost_gun": 1, "KT_BIO_CATGIRL_Machinegun": 1,
         "KT_BIO_CATGIRL_Grenadelauncher": 2, "KT_BIO_CATGIRL_Railgun": 2, "KT_SPEAR": 2,
         "KTLaserArraygun": 1, "KT_101Rifle": 1}
PACKS = ("TurbojetBackpack", "TurbojetBackpack_Armed", "TurbojetBackpack_kindseal")
ROLES = ("primary", "secondary", "friendly", "outside")
CASES = ("equipment", "tools", "personal", "melee", "observers", "heavy", "shoulder", "turret", "field", "split",
         "walkers", "overload", "tactical", "domeHooks", "defense", "airAT", "airSplit", "ground", "settings",
         "walkerField")
RAIL = "KT_Bullet_BIO_CATGIRL_Railgun"
# Same catalogue as the existing comparator, read as text without importing the generator.
CATALOGUE = ROOT / "tools/native_arms.py"
NATIVE = dict(re.findall(r"^    Gun\('([^']+)', '([^']+)'", CATALOGUE.read_text(), re.M))


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


# Require one registration for each original, patch kind and exact patch method.
REQUIRED_HOOKS = {
    "UFHICE.NativeArms": [
        ("prefix", "Verse.Verb_Shoot.TryCastShot", "Fire.Prefix"),
        ("postfix", "Verse.Verb_Shoot.TryCastShot", "Fire.Postfix"),
        ("transpiler", "SRA.DamageWorker_AddInjury_NoDamageFactor.ApplyDamageToPart", "GuidedArmor.Transpiler"),
    ],
    "UFHI.Arms": [
        ("prefix", "SRA.Verb_ShootWithOffset.TryCastShot", "Magazine.Prefix"),
        ("postfix", "SRA.Verb_ShootWithOffset.TryCastShot", "Magazine.Postfix"),
        ("prefix", "CombatExtended.ArmorUtilityCE.GetAfterArmorDamage", "Armor.Prefix"),
    ],
    "UFHI.Gear": [
        ("prefix", "SRA.Verb_MeleeAttackDamage_AOE.GetNonMissChance", "Verb_MeleeAreaCE+AreaChances.HitChance"),
        ("prefix", "SRA.Verb_MeleeAttackDamage_AOE.GetDodgeChance", "Verb_MeleeAreaCE+AreaChances.DodgeChance"),
        ("prefix", "CombatExtended.ArmorUtilityCE.ApplyParryDamage", "ShieldParry.Prefix"),
        ("prefix", "TurbojetBackpack.PawnFlyer_Turbojet.ApplyToolDamage", "JetToolDamage.Prefix"),
    ],
    "UFHI.Shields": [
        ("prefix", "SRA.HediffComp_SRABarrier.AbsorbDamage", "Startup.AllowBarrier"),
        ("prefix", "TurbojetBackpack.CompTurbojetShield.PostPreApplyDamage", "Startup.AllowTurbojet"),
        ("prefix", "CombatExtended.ProjectileCE.CanCollideWith", "ReturnFlight.AllowCollision"),
        ("postfix", "CombatExtended.ProjectileCE.ExposeData", "ReturnFlight.ExposeReturn"),
    ],
    "UFHI.Turrets": [
        ("postfix", "SRA.Building_TurretGunHasSpeed.SpawnSetup", "ReloadBridge.Spawned"),
        ("prefix", "CombatExtended.Compatibility.TurretRegistry.GetAmmo", "ReloadBridge.GetAmmo"),
        ("postfix", "Verse.Verb_LaunchProjectile.Available", "NativeShot.Available"),
        ("prefix", "SRA.Verb_ShootWithOffset.TryCastShot", "NativeShot.BeforeCastShot"),
        ("postfix", "SRA.Verb_ShootWithOffset.TryCastShot", "NativeShot.Fired"),
        ("postfix", "SRA.Verb_ShootWithOffset.GetRemoteArtilleryFuelComp", "NativeShot.RemoteFuel"),
        ("postfix", "CombatExtended.StatWorker_AmmoConsumedPerShotCount.GetExplanationUnfinalized", "NativeShot.ShotgunCost"),
    ],
}


PROFILE_HOOKS = {
    "rimdev.ufhi.ce17": [
        ("UFHI.Turrets", "SRA.Verb_SRAShootBeam.TryApplyBeamFire", "NativeImpacts.BeamFire", "Verse.Thing"),
    ],
    "kindseal.ufpc": [
        ("UFHI.Gear", "SRA.DamageWorker_AddInjury_NoDamageFactor.ApplyDamageToPart", "AreaArmor.Transpiler",
         "Verse.DamageInfo,Verse.Pawn,Verse.DamageWorker+DamageResult"),
    ],
    "kindseal.mobiledragoon": [
        ("UFHI.Gear", "Exosuit.Verb_MeleeSweep.DoSweep", "DragoonSweep.TagSector",
         "Verse.LocalTargetInfo,Verse.DamageWorker+DamageResult&"),
        ("UFHI.Gear", "CombatExtended.ArmorUtilityCE.GetDeflectDamageInfo", "DragoonSweep.SweepDeflection",
         "Verse.DamageInfo,Verse.BodyPartRecord,System.Single&,System.Single&,System.Boolean"),
        ("UFHI.Gear", "CombatExtended.Verb_MeleeAttackCE.DoParry", "DragoonSweep.Riposte",
         "Verse.Pawn,Verse.Thing,System.Boolean,System.Boolean"),
    ],
}


def check_hooks(record, patched, *, legacy=False):
    actual = Counter()
    signatures = {}
    for line in record["markers"]:
        if not line.startswith("QA hook "):
            continue
        _, _, owner, assembly, kind, original, via, *signature = line.split()
        require(owner == "rimdev.ufhi.ce17." + assembly.split(".")[-1].lower(), "wrong owner " + line)
        if original.endswith(".TryCastShot") and signature:
            require(signature == ["args=()"], "wrong shot overload " + line)
        key = assembly, kind, original, via.removeprefix("via=")
        actual[key] += 1
        signatures[key] = signature
    if not patched:
        require(not actual, "product hooks in baseline")
        return
    counts = record["required_hooks"] = {}
    if not legacy:
        packages = record.get("packages", record.get("expected_packages", ()))
        for package, targets in PROFILE_HOOKS.items():
            for assembly, original, method, args in targets:
                key = assembly, "transpiler", original, assembly + "." + method
                registrations = sum(n for k, n in actual.items() if k[-1] == key[-1])
                if package != "rimdev.ufhi.ce17" and package not in packages:
                    require(not registrations, "unexpected optional hook " + method)
                    continue
                counts[" ".join(key)] = actual[key]
                require(registrations == actual[key] and signatures.get(key) == [f"args=({args})"],
                        "missing or wrong Harmony target/signature " + method)
    for assembly, expectations in REQUIRED_HOOKS.items():
        for kind, original, patch_method in expectations:
            key = (assembly, kind, original, assembly + "." + patch_method)
            counts[" ".join(key)] = actual[key]
    issues = {k: n for k, n in counts.items() if n != 1}
    require(not issues, f"missing or duplicate Harmony targets: {issues}")


def check_sources():
    """Only the UFHI source snapshot. No game data or player configuration."""
    definitions = {}
    for xml in (ROOT / "upstream/UFHI/1.7/Defs").rglob("*.xml"):
        for node in ET.parse(xml).getroot():
            name = node.findtext("defName")
            if name and node.tag in ("ThingDef", "AbilityDef"):
                definitions[node.tag, name] = node
    counts = Counter()
    require(NATIVE.keys() == set(LASERS) | set(FAMILY) | {"KT_Analnail"}, "native catalogue drift")
    for name, shot in NATIVE.items():
        require(definitions["ThingDef", name].findtext("verbs/li/defaultProjectile") == shot, name)
    for name in MECHS:
        require(("ThingDef", name) in definitions, name)
    for name, count in MIXED.items():
        require(len(definitions["ThingDef", name].findall("tools/li")) == count, name)
    require(len({r[1] for r in TARGETS}) == len(TARGETS), "duplicate QA target")
    for kind, name, *refs in TARGETS:
        counts[kind] += 1
        item = definitions["AbilityDef" if kind == "ability" else "ThingDef", name]
        if kind == "turret":
            gun = refs.pop(0)
            require(item.findtext("building/turretGunDef") == gun, name)
            item = definitions["ThingDef", gun]
        path = "verbProperties" if kind == "ability" else "verbs/li"
        if refs:
            actual = [v.findtext("defaultProjectile") for v in item.findall(path)]
            require(actual == refs, f"{name}: {actual} != {refs}")
            for shot in refs:
                require(("ThingDef", shot) in definitions, shot)
    return counts


def inspect_log(log, patched, map_test, report, ammo=True):
    lines = [s for s in log.splitlines() if re.match(r"^[0-9-]+ ", s)]
    errors = Counter(" ".join(s.split()[2:]) for s in lines
                     if GPU not in s and (" ERROR " in s or " FATAL " in s))
    markers = [m.group() for s in lines if (m := re.search(
        r"UFHI (?:active=|ammo=|check |resolved |map |native |probe error).*|QA [a-z]+.*", s))]
    report.update(errors=errors, gpu=log.count(GPU), markers=markers)
    report["other_exceptions"] = Counter(" ".join(s.split()[2:]) for s in lines
                                         if re.search(r"\w*Exception\b", s)
                                         and " ERROR " not in s and " FATAL " not in s)
    failures = report["probe_failures"] = []
    blocks = re.split(r"(?m)(?=^\d{4}-\d\d-\d\d )", log)
    for block in blocks:
        title = block.partition("\n")[0]
        if any(tag in title for tag in ("QA failed ", "UFHI probe error", "UFHI check failed")):
            failures.append(block.rstrip())
    if map_test:
        report["cases"] = {
            name: {"started": markers.count("QA case start " + name), "ok": markers.count("QA case ok " + name)}
            for name in CASES
        }
        report["tool_map_complete"] = markers.count("UFHI map complete")
        report["rail_armor"] = [fields(m) for m in markers if m.startswith(f"UFHI native {RAIL} ")]
        late_cases(report, patched, ammo)
    for token in (CE, UF):
        require(any(" INFO " in s and token in s for s in lines), f"missing {token}")
    require(not any(" FATAL " in s for s in lines), "fatal error")
    require(not any("[UFHI.Shields]" in s and "bridge unavailable" in s for s in lines),
            "shield bridge unavailable")
    require(not failures, "probe error: " + " | ".join(s.splitlines()[0] for s in failures))
    require([m for m in markers if m.startswith("UFHI active=")] == [f"UFHI active={patched}"],
            "wrong activation")
    require([m for m in markers if m.startswith("UFHI ammo=")] == [f"UFHI ammo={ammo}"],
            "wrong CE setting")
    require(markers.count("QA complete") == 1, "incomplete coverage probe")
    rows = [m.split()[2:4] for m in markers if m.startswith("QA row ")]
    require(rows == [[name, kind] for kind, name, *_ in TARGETS], "missing or duplicate row")
    checks = Counter(m for m in markers if m.startswith("UFHI check "))
    require(checks == Counter(f"UFHI check OK {name} -> {shot}" for name, shot in NATIVE.items()),
            "native weapon checks")
    resolved = [m.split()[2] for m in markers if m.startswith("UFHI resolved ")]
    require(Counter(resolved) == Counter([*NATIVE, *LASERS]), "incomplete weapon observations")
    if map_test:
        check_cases(report, patched, ammo)
        equipment = [m.split()[-1] for m in markers if m.startswith("QA equipment ")]
        require(equipment == [name for kind, name, *_ in TARGETS
                              if kind in {"gear", "turret", "special"}] + ["complete"],
                "incomplete equipment probe")
        turret_feeds = [s.split()[2] for s in markers if s.startswith("QA turret ")]
        require(turret_feeds == ["KTMACHINEGUN", "KTEMPMORTAR"], "turret feeds")
        events = [m.removeprefix("UFHI map ") for m in markers if m.startswith("UFHI map ")]
        require(events and events[0] == "start" and events[-1] == "complete"
                and events.count("start") == events.count("complete") == 1, "incomplete map run")
        require([s for s in events if s.endswith(" launch OK")] ==
                [f"{name} launch OK" for name in FAMILY], "special projectile test missing")
        require([s.split()[0] for s in events if " children=" in s] == list(FAMILY), "family detail")
        check_reload(markers, events, patched, ammo)
        for name, spec in LASERS.items():
            check_laser(name, spec, events, patched, ammo)
        check_shields(markers, patched)
        check_gear(markers, patched, report)
        require(not report["late_failures"], "late map checks " + str(report["late_failures"]))
        report["shield"] = "FIELD_BELT_COMPONENT_AND_SPLIT_RETURN"


def fields(line):
    return dict(token.split("=", 1) for token in line.split() if "=" in token)


WALKERS = ("KT_Main_battlewalker", "KT_Main_battlewalker_PawnKind_main_autogun",
           "KT_Main_battlewalker_PawnKind_main_gatling")
ABILITIES = ("KT_FlyOver_AX_Attack", "KT_doommissile")
PARENTS = {"Gun_KTPLASMACANNON": 4, "KT_Plasma_Pistol": 2, "KT_Plasmagun": 2}


def check_payload(rows, one, patched, ammo):
    parents = {}
    for gun in PARENTS:
        stage = one("parentemp Bullet_" + gun.removeprefix("Gun_"))
        require(stage["amount"] == "50" and int(stage["id"]) > 0, "parent EMP " + gun)
        parents[gun] = stage["id"]
    require(len(rows("parentemp")) == len(set(parents.values())) == 3, "parent EMP stages")
    parents["direct"] = "-1"
    children = rows("payload")
    require(Counter(m.split()[2] for m in children) == Counter({**PARENTS, "direct": 1}), "child provenance")
    packets = [fields(m) for m in children]
    ids = {p["id"] for p in packets}
    require(len(ids) == 9 and ids.isdisjoint(parents.values()) and all(int(p["id"]) > 0 and
            p["resolved"] == "1" and p["destroyed"] == "True" for p in packets), "child identity or impact")
    effects = ("stages", "blasts", "starts", "damage")
    sources = {gun: [] for gun in parents}
    for line, packet in zip(children, packets):
        gun = line.split()[2]
        require(packet["parent"] == parents[gun], "wrong child parent " + gun)
        events = [int(packet[key]) for key in effects]
        require(min(events) >= 0, "negative payload events")
        sources[gun].append(events)
    for events in sources.values():
        events.sort()
    direct = one("payload direct")
    belt = one("overload")
    before, after = map(float, belt["energy"].split("/"))
    charged, control = map(float, belt["positive"].split("/"))
    require(direct["id"] == belt["id"] and belt["contacts"] == "1" and belt["control"] == "True"
            and 0 < before and 0 <= after <= before and 0 <= control < charged, "overloader contact or EMP control")
    counts = {k: sum(int(p[k]) for p in packets) for k in effects}
    return dict(children=8, direct=1, **counts, fields=list(effects), by_source=sources,
                belt_loss=before-after, belt_depleted=after == 0,
                effect_observed=before > after or counts["starts"] > 0 or counts["damage"] > 0)


def check_perimeter(rows, one, patched, ammo):
    flights = [fields(line) for line in rows("perimeter")]
    require(len(flights) == len({r["id"] for r in flights}) == 70, "walker flight IDs")
    control = one("perimeter path=fmj")
    direct = one("perimeter path=direct")
    require(control["intercept"] == "1" and control["active"] == "True/True" and
            int(control["hp"].split("/")[1]) < 6400, "walker FMJ control")
    start, end = map(float, direct["segment"].split("/"))
    require(start > 6 > end and direct["hp"] == "6400/5760" and direct["emp"] == "30" and
            all(direct[k] == "1" for k in ("live", "inward", "intercept", "blocked", "break", "notify")),
            "walker native overloader crossing")
    mothers = {r["id"]: r for r in flights if r["role"] == "mother"}
    require(len({r["pawn"] for r in flights}) == 22 and len(mothers) == 20, "walker isolation")
    require(Counter(r["path"] for r in mothers.values()) == {"edge": 12, "verb": 2, "verbEdge": 6},
            "walker primary routes")
    children = [r for r in flights if r["role"] == "child"]
    require(Counter(r["parent"] for r in children) ==
            {key: PARENTS[r["gun"]] for key, r in mothers.items()}, "walker child counts")
    for r in children:
        mother = mothers[r["parent"]]
        require(all(r[k] == mother[k] for k in ("gun", "pawn", "path", "seed")), "walker child origin")
    for r in [direct, *children]:
        require(r["def"] == "KT_Bullet_shield_overloader" and r["destroyed"] == "True" and
                r["resolves"] == "1" and r["starts"] == r["requests"] == r["stages"] == "0",
                "walker child resolution")
    return flights


def check_walkers(rows, one, patched, ammo):
    grants = {}
    require(len(rows("walker")) == 6, "walker samples")
    for kind in WALKERS:
        grants[kind] = {}
        for ability in ABILITIES:
            d = one(f"walker {kind} ability={ability}")
            declared, direct, granted = (int(d[key]) for key in ("kind", "direct", "granted"))
            require(0 <= declared <= direct <= granted <= 1, "duplicate or lost ability " + kind + "/" + ability)
            grants[kind][ability] = dict(kind=declared, direct=direct, granted=granted)
    missing = [kind + "/" + name for kind, records in grants.items()
               for name, sample in records.items() if sample["granted"] == 0]
    return dict(grants=grants, missing=missing, both_granted=not missing)


def check_tactical(rows, one, patched, ammo):
    if not patched:
        require(rows("tactical") == ["QA tactical baseline magazine=False"], "unexpected baseline magazine")
        return "no CE magazine"
    d = one("tactical KT_101Rifle")
    require(d["ammo"] == str(ammo) and d["manager"] == d["reload"] == "1" and d["accepted"] == "False"
            and d["shots"] == d["atCast"] == "0" and d["job"] == "True" and 0 < int(d["ticks"]) < 2000
            and d["loaded"] == "8" and d["supply"] == "False" and d["stock"] == ("8/0" if ammo else "0/0"),
            "tactical reload")
    return d


def check_scale(rows, one, patched, ammo):
    sequence = ("initial", "changed", "repeated", "restored")
    require([m.split()[2] for m in rows("scale")] == list(sequence), "settings order")
    samples = [one("scale " + step) for step in sequence]
    initial, changed, repeated, restored = samples
    require(initial == restored and changed == repeated, "multiplier drift")
    require([s["primary"] for s in samples] == ["200", "400", "400", "200"], "settings control")
    if patched:
        for d, expected in ((initial, [400, 155, 155, 85]), (changed, [800, 77.5, 77.5, 42.5])):
            require([float(d[k]) for k in ("damage", "ap", "sharp", "blunt")] == expected, "tracker scaling")
    else:
        require(all(float(d["damage"]) == 400 and float(d["ap"]) == 2 for d in samples)
                and all(initial[key] == changed[key] for key in ("damage", "ap", "sharp", "blunt")),
                "native tracker alternate")
    return samples


def check_dome(rows, one, patched, ammo):
    samples = {}
    # CE 81 mm airburst is a zero-damage smoke carrier. Price the two fragment loads independently.
    raw = {"fuse": 23 * 34 + 38 * 12, "he": 156 + 16 * 34 + 25 * 12}
    require(len(rows("dome")) == (4 if patched else 2), "missing dome events")
    for shield in ("at", "split"):
        for kind in (raw if patched else ("fuse",)):
            label = f"{shield} type={kind}"
            d = one("dome " + label)
            before, after = map(float, d["energy"].split("/"))
            require(d["center"] == d["destroyed"] == "True" and d["returns"] == "0"
                    and float(d["height"]) == (8 if kind == "fuse" else 2)
                    and int(d["fuses"]) == int(kind == "fuse") and before > 0 and after > 0, "dome input " + label)
            require(int(d["hits"]) == int(d["absorb"]) == int(patched)
                    and int(d["raw"]) == before - after == (raw[kind] if patched else 0), "dome energy " + label)
            actual = [int(d[k]) for k in ("impact", "blasts", "throws", "large", "small")]
            require(actual == ([0] * 5 if patched else [1, 1, 1, 23, 38]), "dome payload " + label)
            require(d["launched"] == ("0/0" if patched else "3/4"), "first fragment launches " + label)
            samples[label] = d
    require(len(set(d["id"] for d in samples.values())) == len(samples), "reused dome projectile")
    return samples


def check_ground(rows, one, patched, ammo):
    require(len(rows("ground")) == 2, "ground samples")
    samples = {}
    for enabled in (True, False):
        d = one(f"ground enabled={enabled}")
        blocked = patched and enabled
        before, after = map(float, d["energy"].split("/"))
        require(d["impact"] == d["blasts"] == "1" and d["destroyed"] == "True"
                and d["absorb"] == d["returns"] == "0", "ground impact path")
        require(int(d["hits"]) == int(d["suppressed"]) == int(blocked) and int(d["started"]) == int(not blocked)
                and int(d["raw"]) == before - after == (156 if blocked else 0) and after > 0, "ground suppression")
        actual = [int(d[k]) for k in ("throws", "large", "small")]
        require(actual == ([0, 0, 0] if blocked else [1, 16, 25])
                and d["launched"] == ("0/0" if blocked else "2/3"), "ground paired fragments")
        samples[str(enabled)] = d
    require(samples["True"]["id"] != samples["False"]["id"], "reused ground shell")
    return samples


def check_defense(rows, one, patched, ammo):
    incoming = one("incoming")
    outgoing = one("defense")
    n = str(int(patched))
    require(incoming["locked"] == incoming["engaged"] == str(patched)
            and incoming["shots"] == incoming["aimed"] == incoming["flying"] == n
            and incoming["own"] == "0" and incoming["id"] == outgoing["id"], "defense acquisition")
    before, after = map(float, outgoing["energy"].split("/"))
    require(outgoing["hits"] == outgoing["returns"] == n and int(outgoing["raw"]) == 1000 * int(patched)
            and before - after == 1000 * int(patched) and after > 0, "return hit")
    require(outgoing["ours"] == str(patched) and outgoing["theirs"] == outgoing["tracked"] == "False"
            and outgoing["launched"] == "0/0", "return faction or tracking")
    require(all(outgoing[k] == "True" for k in ("released", "clear", "alive", "friendly"))
            and all(outgoing[k] == "0" for k in ("additional", "intercepts", "impact", "blasts", "throws")),
            "friendly defense intercepted return")
    return dict(incoming=incoming, outgoing=outgoing)


def late_cases(report, patched, ammo):
    def rows(tag):
        return [m for m in report["markers"] if m.startswith("QA " + tag + " ")]

    def one(tag):
        matches = rows(tag)
        require(len(matches) == 1, "expected one " + tag)
        return fields(matches[0])

    results = report["late_cases"] = {}
    failures = report["late_failures"] = {}
    for check in (check_payload, check_walkers, check_tactical, check_scale, check_dome, check_ground,
                  check_defense, check_perimeter):
        name = check.__name__.removeprefix("check_")
        try:
            results[name] = check(rows, one, patched, ammo)
        except (KeyError, ValueError, IndexError) as exc:
            failures[name] = str(exc)


def check_cases(report, patched, ammo):
    markers = report["markers"]
    for name, status in report["cases"].items():
        require(status == {"started": 1, "ok": 1}, "missing or duplicate QA case " + name)
    require(markers.count("QA cases complete") == 1, "unfinished case groups")

    def one(prefix):
        rows = [m for m in markers if m.startswith(prefix)]
        require(len(rows) == 1, "expected one " + prefix)
        return fields(rows[0])

    field = one("QA field KTShieldGeneratorBullets ")
    require(field["fmj"] == field["total"] == "1" and int(field["beamLoss"]) > 0
            and field["active"] == "True", "ground field differential")
    split = one("QA split Bullet_556x45mmNATO_FMJ ")
    start, end = map(float, split["z"].split("/"))
    require(split["hits"] == split["plans"] == split["returns"] == str(int(patched))
            and split["reverse"] == str(patched) and (end < start) == patched, "split shield redirect")
    cannon = one("QA cannon KTMACHINEGUN ")
    shot = one("QA launch Bullet_KTMACHINEGUN ")
    require(cannon["shots"] == "1" and shot["source"] == "Gun_KTMACHINEGUN"
            and cannon["paid"] == shot["paid"] == str(int(patched)), "turret launch")
    armor = one("QA worn KT_HeavyShield ")
    if not patched:
        require(not report["rail_armor"] and one("QA shoulder baseline ")["launch"] == "skipped",
                "unexpected baseline armor or shoulder launch")
        return
    require(cannon["left"] == "1" and cannon["useAmmo"] == str(ammo) and not cannon["fuel"]
            and markers.count("QA cannon empty blocked") == 1, "turret consumption")
    require(armor["before"] == armor["worn"] and markers.count("QA plate removed") == 1, "SH-12 pawn stats")
    require([m for m in markers if m.startswith("QA nested ")] == [
        "QA nested Bullet count=1 ratings=110", "QA nested Blunt count=0 ratings="], "SH-12 secondary layer")
    for damage, rating in (("Bullet", 60), ("Blunt", 110)):
        layer = one(f"QA plate {damage} ")
        require(float(layer["stat"]) == rating and layer["layers"] == "1"
                and list(map(float, layer["ratings"].split("/"))) == [rating, float(layer["natural"])]
                and 0 < float(layer["out"]) < 40, "SH-12 CE layers " + damage)
    plasma = one("QA launch Proj_plasmabullet ")
    require(plasma["type"] == "Verse.Projectile_Explosive" and plasma["source"] == "KT_Powerarmor"
            and plasma["used"] == "1" and markers.count("QA shoulder plasma charges=8/7 used=1 launches=1") == 1,
            "PA-22 plasma charge")
    rail = one(f"UFHI native {RAIL} ")
    require(int(rail["CE"]) == int(rail["parts"]) > 0 and rail["vanilla"] == "0"
            and float(rail["bluntAP"]) == 160, "catgirl guided rail armor")


def check_reload(markers, events, patched, ammo):
    empty = [m for m in markers if m.startswith("QA empty ")]
    reloads = [s for s in events if " reload " in s]
    require([s.split()[0] for s in reloads] == (list(RELOAD) if patched else []), "reload coverage")
    expected = []
    for line in reloads:
        name = line.split()[0]
        capacity = RELOAD[name]
        data = fields(line)
        require(data["useAmmo"] == str(ammo) and 0 < int(data["driverTicks"]) < 2000
                and int(data["loaded"]) == capacity, name + " reload")
        prefix = f"QA empty {name} rounds=0 useAmmo={ammo} supply="
        if ammo:
            expected.append(prefix + "0 reload=False")
        expected.append(prefix + f"{capacity if ammo else 0} reload=True")
        if name in LASERS:
            # Same simulated game tick as CheckReload. CE deduplicates by _lastReloadJobTick.
            expected.append(prefix + "0 reload=False")
    require(empty == expected, "empty trigger, physical supply or reload state")


def check_laser(name, spec, events, patched, ammo):
    capacity, count, original, reach = spec
    prefix = "Bullet_" + name + " "
    shots = [s[len(prefix):] for s in events if s.startswith(prefix)]
    steps = [s.split()[0] for s in shots if not s.startswith(("layer=", "entry ", "range=", "CE body "))]
    expected = ["hit", "miss", "field", "control", "burst"]
    if patched:
        expected.append("burst")
        require(events.count(f"{name} magazine OK useAmmo={ammo}") == 1, name + " magazine")
        require([s.split()[0] for s in shots if s.startswith("layer=")] ==
                [f"layer={r}" for r in (0, 20, 28, 60, 80, 100, 125)], name + " armor")
    require(steps == expected + ["belt", "energy", "area=bypass"], name + " incomplete sequence")
    require([s for s in shots if s.startswith("range=")] ==
            [f"range={reach if patched else original} boundary OK"], name + " range")
    require("control intercepted=1 hpLoss=0" in shots and "area=bypass belt=bypass" in shots,
            name + " area control")
    for scenario in ("hit", "miss", "field", "belt"):
        line = next(s for s in shots if s.startswith(scenario + " "))
        trace = "LIMBE" if scenario == "miss" else "LIHDBE"
        require(re.fullmatch(fr"{scenario} {trace} overlays=1 destroyed=True dealt=\S+ damaged={scenario != 'miss'}",
                             line), name + " " + scenario)
    entries = [fields(s) for s in shots if s.startswith("entry ")]
    require(len(entries) >= 3 and all(d["weapon"] == name and float(d["damage"]) > 0 for d in entries),
            name + " damage entries")
    require(any(re.fullmatch(r"CE body part=\S+ in=\S+ out=\S+", s) for s in shots), name + " CE body")
    energy = fields(next(s for s in shots if s.startswith("energy ")))
    require(float(energy["charged"]) > float(energy["afterControl"]) > 0 and
            energy["afterControl"] == energy["afterBeam"], name + " belt control")
    for index, line in enumerate(s for s in shots if s.startswith("burst ")):
        start, length = (capacity, count) if index == 0 else (2, 2)
        rounds = ",".join(str(start - i - 1) for i in range(length)) if patched else ""
        require(re.fullmatch(fr"burst (?:LIHDBE|LIMBE){{{length}}} overlays={length} rounds={rounds}", line),
                name + " shot count or per-shot ammo")


def check_shields(markers, patched):
    shields = [m for m in markers if m.startswith("QA shield ")]
    expected = []
    for name in (*MECHS, "KT_Backpack", *PACKS):
        expected.extend([(name, "Bullet", "40"), (name, "KT_Beamflashlight", "40")])
        if name in PACKS:
            expected.append((name, "Bullet", "0"))
    require(len(shields) == len(expected) + 1 and shields[-1] == "QA shield complete", "shield coverage")
    for line, (name, damage, amount) in zip(shields, expected):
        data = fields(line)
        require(line.split()[2:4] == [name, damage] and data["input"] == amount, "shield input")
        before, after = map(float, data["energy"].split("/"))
        bypass = patched and (damage == "KT_Beamflashlight" or amount == "0")
        require(before > 0 and (after == before if bypass or amount == "0" else 0 <= after < before),
                name + " shield energy")
        if name not in PACKS:
            require(float(data["left"]) == (40 if bypass else 0), "SRA remainder")
        else:
            require(data["absorbed"] == str(not bypass), name + " absorption")


def check_gear(markers, patched, report):
    def rows(tag):
        return [m for m in markers if m.startswith("QA " + tag + " ")]

    require(rows("gear") == ["QA gear complete"], "missing gear")
    require([m.split()[2] for m in rows("mech")] == list(MECHS), "mech instances")
    require([m.split()[2] for m in rows("mixed")] == list(MIXED), "mixed instances")
    tool_counts = [*MECHS.items(), *MIXED.items(), ("KT_ChainSword", 1), ("KT_ChainSword_AOE", 2),
                   ("KT_ChainSword", 1)]
    require([(m.split()[2], int(fields(m)["count"])) for m in rows("tools")] == tool_counts, "tool counts")
    require(rows("switch") == [
        "QA switch KT_ChainSword to=KT_ChainSword_AOE quality=Normal destroyed=True",
        "QA switch KT_ChainSword_AOE to=KT_ChainSword quality=Normal destroyed=True"], "switch evidence")
    swings = [f"QA swing area selections=1 effects=1 restores={2 if patched else 0}"]
    if patched:
        swings.extend(["QA swing single selections=0 effects=0 restores=0",
                       "QA swing hybrid selections=0 effects=0 restores=0"])
    require(rows("hybrid") == (["QA hybrid KT_101Rifle before=2 after=2 shot=KT_Bullet_101Rifle"]
                               if patched else []), "hybrid ammo")
    require(rows("swing") == swings, "swing count or context")
    hits = rows("hit")
    modes = ("area", "single", "hybrid") if patched else ("area",)
    require([m.split()[2:4] for m in hits] == [[mode, role] for mode in modes for role in ROLES], "target rows")
    natural = 0
    skipped = []
    damage = Counter()
    results = Counter()
    for line in hits:
        mode, role = line.split()[2:4]
        data = fields(line)
        area = mode == "area"
        wanted = int(role == "primary" or area and role == "secondary")
        ce = wanted if patched else 0
        weapon = {"area": "KT_ChainSword_AOE", "single": "KT_ChainSword", "hybrid": "KT_101Rifle"}[mode]
        if wanted:
            results[role, weapon] += 1
            damage[role, weapon, "Cut"] += 1
            if mode == "single":
                damage[role, weapon, "Stun"] += 1
        emp = int(data["emp"])
        if area and wanted and data["dead"] == "True" and emp == 0:
            skipped.append(role)
        else:
            require(emp == (0 if mode == "hybrid" else wanted), "missing or duplicate EMP")
        if emp:
            damage[role, weapon, "EMP"] += emp
        require(data["context"] == "True" and int(data["selected"]) == int(area and role == "secondary")
                and int(data["rolls"]) == int(data["logs"]) == (wanted if area else 0)
                and int(data["ce"]) == int(data["conversions"]) == ce and int(data["cuts"]) == wanted
                and int(data["stun"]) == (wanted if mode == "single" else 0), "gear hit " + line)
        natural += int(data["natural"])
    require(Counter((m.split()[2], fields(m)["weapon"], m.split()[3]) for m in rows("damage")) == damage,
            "melee damage entries disagree with counts")
    require(Counter((m.split()[2], fields(m)["weapon"]) for m in rows("result")) == results,
            "melee primary results")
    require(len(rows("natural")) == natural, "natural deflection count")
    conversions = rows("deflect")
    require(Counter((m.split()[2], fields(m)["weapon"]) for m in conversions) == (results if patched else Counter()),
            "missing or duplicate controlled deflection")
    for line in [*conversions, *rows("natural")]:
        data = fields(line)
        require(data["type"] == "Blunt" and float(data["expected"]) > 0
                and abs(float(data["actual"]) - float(data["expected"])) < 0.001, "deflection AP")
    report.update(natural_deflections=natural, controlled_deflections=len(conversions),
                  emp_unobserved_after_death=skipped)


def compare(before, after, report):
    def records(run):
        return Counter(m for m in run["markers"] if m.startswith(("QA row ", "UFHI resolved ")))

    added = Counter(after["errors"]) - Counter(before["errors"])
    removed = Counter(before["errors"]) - Counter(after["errors"])
    report.update(added=added, removed=removed, gpu_delta=after["gpu"] - before["gpu"],
                  added_exceptions=Counter(after.get("other_exceptions", {})) -
                                   Counter(before.get("other_exceptions", {})),
                  new_rows=records(after) - records(before),
                  old_rows=records(before) - records(after))
    def paths(run):
        fields = ("verb=", "timing=", "projectile=", "damage=", "gun=", "layer=", "part=", "field=")
        results = {}
        for line in run["markers"]:
            if line.startswith("QA row "):
                # Arms restores the native class for both PA-22 static verbs.
                path = re.sub(r"(projectile=Proj_(?:120mm|plasmabullet)/)CombatExtended\.ProjectileCE_Explosive ",
                              r"\1Verse.Projectile_Explosive ", line)
                results[line.split()[2]] = [t for t in path.split() if t.startswith(fields)]
        return results

    if "late_cases" in before:
        for name in ("payload", "walkers"):
            left = before["late_cases"].get(name)
            right = after.get("late_cases", {}).get(name)
            report[name] = dict(baseline=left, patched=right, matched=left is not None and left == right)
    require(not added and not report["added_exceptions"] and report["gpu_delta"] <= 0, "load errors increased")
    if "late_cases" in before:
        require(report["payload"]["matched"], "overload baseline differential")
        require(report["walkers"]["matched"], "walker ability differential")
    require(paths(before) == paths(after), "attack path, timing or apparel coverage changed")
