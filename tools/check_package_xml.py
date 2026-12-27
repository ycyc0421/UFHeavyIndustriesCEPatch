"""Offline composition of the XPath and patch operations used by this package."""
import argparse
from collections import defaultdict
from copy import deepcopy
from functools import lru_cache
from itertools import product
import re
import subprocess
import xml.etree.ElementTree as ET

from package_profiles import (DRAGOON, EXPANSIONS, MOD, ROOT, UFPC, UFLI, profile_options,
                              require, validate_profiles)

UFHI = ROOT / "upstream/UFHI/1.7"
CE = ROOT / "upstream/CombatExtended"
AMMO_SET = "CombatExtended.AmmoSetDef"
MOE = "fxz.moelotlzombie.update"
POWER_PATCH = MOD / "Patches/Compatibility/UFPC_Power.xml"
LIGHT = "CompProperties_BuildingDrawExtraFourRot"
ORIGINAL = "UFLIFB." + LIGHT
FALLBACK = "SRA." + LIGHT
MARKERS = ("UFLI_Stonegambel", "UFLI_HiTechResearchBench")
ANOMALY = "ludeon.rimworld.anomaly"


def enabled(node, packages):
    if packages is None:
        # Catalog and coverage callers already supply their own filtered inputs.
        return True
    for field, predicate in (("MayRequire", all), ("MayRequireAnyOf", any)):
        if field in node.attrib:
            ids = [name.strip().lower() for name in node.get(field).split(",")]
            require(all(ids), f"invalid {field} on {node.tag}")
            if not predicate(name in packages for name in ids):
                return False
    return True


def definitions(folder):
    require(folder.is_dir(), f"missing Def directory: {folder}")
    for xml in sorted(folder.rglob("*.xml")):
        root = ET.parse(xml).getroot()
        require(root.tag == "Defs", f"{xml}: expected Defs")
        yield from root


@lru_cache(maxsize=512)
def xpath_matches(document, xpath):
    # The same guards recur across profiles. Cache only immutable XML and indices.
    query = f"(/{xpath})/@integrationIndex"
    result = subprocess.run(["xmllint", "--nonet", "--xpath", query, "-"], input=document,
                            capture_output=True, timeout=10)
    if result.returncode == 11 and b"XPath set is empty" in result.stderr:
        return ()
    require(result.returncode == 0, f"{xpath}: {result.stderr.decode().strip()}")
    indices = tuple(map(int, re.findall(rb'integrationIndex="(\d+)"', result.stdout)))
    require(indices, f"unreadable XPath result: {xpath}")
    return indices


def guarded_targets(defs, xpath, node):
    # The package addresses one named Def per OR arm. Include the named sibling
    # templates used by the shoulder launcher, with their current patch state.
    tree = ET.Element("Defs")
    tree.append(node)
    siblings = re.findall(r'\.\./([\w.]+)\[@Name="([^"]+)"\]', xpath)
    require(xpath.count("../") == len(siblings), f"unsupported sibling reference: {xpath}")
    for tag, name in set(siblings):
        sibling = defs.get((tag, "@Name", name))
        if sibling is not None and sibling is not node:
            tree.append(sibling)
    indexed = deepcopy(tree)
    for index, child in enumerate(indexed.iter()):
        child.set("integrationIndex", str(index))
    nodes = list(tree.iter())
    return [nodes[i] for i in xpath_matches(ET.tostring(indexed, encoding="utf-8"), xpath)]


def select(defs, xpath, conditional, inactive):
    """Require each active OR arm to resolve, except for conditional predicates."""
    match = re.fullmatch(r'Defs/([\w.]+)\[([^\]]+)\](.*)', xpath)
    require(match, f"unsupported XPath: {xpath}")
    tag, terms, tail = match.groups()
    names, _, test = terms.partition(" and ")
    for term in names.split(" or "):
        key = re.fullmatch(r'(defName|@Name)="([^"]+)"', term)
        require(key, f"unsupported Def filter: {term}")
        field, name = key.groups()
        if (tag, name) in inactive and " or " in names:
            continue
        node = defs.get((tag, field, name))
        if node is None or (test and node.find(f".[{test}]") is None):
            require(conditional, f"missing Def or failed predicate: {name} in {xpath}")
            continue
        if tail.startswith("[") or "not(" in tail or "number(" in tail:
            targets = guarded_targets(defs, xpath, node)
        elif "self::" in tail:
            fields = re.fullmatch(r'/(\w+)/\*\[(self::\w+(?: or self::\w+)*)\]', tail)
            require(fields, f"unsupported self axis: {tail}")
            tags = set(re.findall(r"self::(\w+)", fields[2]))
            targets = [n for n in node.findall(fields[1] + "/*") if n.tag in tags]
        elif tail.startswith("/tools/li[capacities/"):
            capacity = re.fullmatch(r'/tools/li\[capacities/li="([^"]+)"\]', tail)
            require(capacity, f"unsupported capacity: {tail}")
            targets = [tool for tool in node.findall("tools/li")
                       if capacity[1] in [li.text for li in tool.findall("capacities/li")]]
        else:
            targets = node.findall("." + tail) if tail else [node]
        require(conditional or targets or tail == "[not(comps)]", f"missing target: {name}{tail}")
        for target in targets:
            # @Name and defName can address the same concrete Def.
            yield (tag, node.findtext("defName") or name), node, target


def child_key(node):
    if node.tag != "li":
        return node.tag
    return "li:" + (node.get("Class") or node.findtext("compClass") or (node.text or "").strip())


class Composition:
    def __init__(self, nodes, generic, inactive, packages=None):
        self.packages = packages
        self.generic = generic
        self.inactive = inactive
        self.defs = {}
        self.writes = defaultdict(dict)
        self.parents = {}
        for node in nodes:
            for field, name in [("defName", node.findtext("defName")), ("@Name", node.get("Name"))]:
                if name:
                    key = (node.tag, field, name)
                    require(key not in self.defs, f"duplicate definition: {key}")
                    self.defs[key] = node
            self.index_children(node)

    def index_children(self, root):
        for parent in root.iter():
            for child in parent:
                self.parents[child] = parent

    def record(self, owner, key, root, target, suffix=()):
        path = suffix
        while target is not root:
            parent = self.parents[target]
            part = target.tag
            if part == "li":
                part += f"[{list(parent).index(target) + 1}]"
            path = (part,) + path
            target = parent
        for previous, module in self.writes[key].items():
            length = min(len(previous), len(path))
            if owner != module and previous[:length] == path[:length]:
                raise ValueError(f"overlap {key}: {module} {'/'.join(previous)} vs {owner} {'/'.join(path)}")
        self.writes[key][path] = owner

    def apply(self, op, owner):
        kind = op.get("Class", "")
        if kind == "PatchOperationSequence":
            for item in op.find("operations"):
                if enabled(item, self.packages):
                    self.apply(item, owner)
            return
        if kind == "CombatExtended.PatchOperationSettingsConditional":
            require(op.findtext("settingName") == "genericAmmo", "unknown CE setting")
            active = self.generic
        else:
            xpath = op.findtext("xpath")
            require(xpath, f"{owner}: missing XPath in {kind}")
            matches = list(select(self.defs, xpath, kind == "PatchOperationConditional", self.inactive))
            active = bool(matches)
        if kind in ("PatchOperationConditional", "CombatExtended.PatchOperationSettingsConditional"):
            branch = op.find("match" if active else "nomatch")
            if branch is not None:
                self.apply(branch, owner)
            return
        require(matches, f"{owner}: empty XPath: {xpath}")
        if kind == "PatchOperationTest":
            return
        value = op.find("value")
        for key, root, node in matches:
            if kind in ("PatchOperationAttributeAdd", "PatchOperationAttributeSet"):
                attr = op.findtext("attribute")
                self.record(owner, key, root, node, ("@" + attr,))
                require(kind.endswith("Set") or attr not in node.attrib, f"{key}: duplicate @{attr}")
                node.set(attr, value.text)
            elif kind in ("PatchOperationAdd", "PatchOperationAddModExtension"):
                if kind.endswith("ModExtension"):
                    if node.find("modExtensions") is None:
                        self.parents[ET.SubElement(node, "modExtensions")] = node
                    node = node.find("modExtensions")
                require(len(value), f"{xpath}: empty Add")
                for item in value:
                    field = child_key(item)
                    require(all(child_key(c) != field for c in node), f"{key}: duplicate Add {field}")
                    new = deepcopy(item)
                    node.append(new)
                    self.parents[new] = node
                    self.index_children(new)
                    self.record(owner, key, root, new)
            elif kind in ("PatchOperationRemove", "PatchOperationReplace"):
                self.record(owner, key, root, node)
                parent = self.parents[node]
                if kind.endswith("Replace"):
                    require(len(value) == 1 and node.tag == value[0].tag, f"{xpath}: unexpected Replace")
                    new = deepcopy(value[0])
                    parent.insert(list(parent).index(node), new)
                    self.parents[new] = parent
                    self.index_children(new)
                parent.remove(node)
            else:
                raise ValueError(f"{owner}: unsupported operation {kind}")

    def ammo(self, supplies):
        sets = {name: node for (tag, field, name), node in self.defs.items()
                if tag == AMMO_SET and field == "defName"}
        used = set()
        for (tag, field, gun), node in self.defs.items():
            if tag != "ThingDef" or field != "defName":
                continue
            users = node.findall("comps/li/ammoSet")
            if not users:
                continue
            require(len(users) == 1, f"{gun}: multiple ammo bindings")
            name = users[0].text
            require(name in sets, f"{gun}: unknown ammo set {name}")
            capacity = int(self.parents[users[0]].findtext("magazineSize", "0"))
            cost = int(sets[name].findtext("ammoConsumedPerShot", "1"))
            require(capacity > 0 and cost > 0 and capacity % cost == 0,
                    f"{gun}: magazine {capacity} incompatible with per-shot cost {cost}")
            links = sets[name].findall("ammoTypes/*")
            require(len(links) == 1 and links[0].tag in supplies, f"{name}: check CE ammo")
            shot = links[0].text
            require(shot == node.findtext("verbs/li/defaultProjectile") and
                    ("ThingDef", "defName", shot) in self.defs, f"{gun}: incompatible shot {shot}")
            used.add(name)
        require(sets.keys() == used, f"unused sets: {sets.keys() - used}")
        return len(sets)

    def shoulder(self):
        # CE patches the abstract Core parent before RimWorld resolves inheritance.
        patches = ET.parse(CE / "Patches/Core/ThingDefs_Misc/Weapons_Grenades.xml")
        base = 'Defs/ThingDef[@Name="BaseGrenadeProjectile"]'
        changes = {op.findtext("xpath"): op.find("value") for op in patches.getroot()
                   if op.get("Class") in ("PatchOperationReplace", "PatchOperationAdd")}
        inherited = changes[base + "/thingClass"].findtext("thingClass")
        falloff = changes[base + "/projectile"].findtext("explosionDamageFalloff")
        parent = self.defs["ThingDef", "@Name", "BaseIncendiaryProjectile_KTarmor"]
        require(parent.get("ParentName") == "BaseGrenadeProjectile", "review grenade inheritance")
        armor = self.defs["ThingDef", "defName", "KT_Powerarmor"]
        charge = armor.find('comps/li[@Class="CompProperties_ApparelReloadable"]')
        require(charge is not None and [charge.findtext(field) for field in
                ("maxCharges", "ammoDef", "ammoCountPerCharge", "baseReloadTicks")]
                == ["8", "Steel", "25", "30"], "KT_Powerarmor: review shared charge supply")
        verbs = armor.findall("verbs/li")
        require([v.findtext("defaultProjectile") for v in verbs] == ["Proj_120mm", "Proj_plasmabullet"],
                "KT_Powerarmor launch entries changed")
        errors = []
        for index, verb in enumerate(verbs, 1):
            shot = verb.findtext("defaultProjectile")
            node = self.defs["ThingDef", "defName", shot]
            require(node.get("ParentName") == parent.get("Name"), f"{shot}: review parent")
            actual = node.findtext("thingClass", parent.findtext("thingClass", inherited))
            decay = "projectile/explosionDamageFalloff"
            effective = node.findtext(decay, parent.findtext(decay, falloff))
            launcher = verb.findtext("verbClass")
            require(verb.findtext("hasStandardCommand", "").lower() == "true"
                    and verb.findtext("onlyManualCast", "").lower() == "true",
                    f"{shot}: expected manual apparel command")
            if launcher != "Verb_LaunchProjectileStatic" or actual not in (
                    "Projectile_Explosive", "Verse.Projectile_Explosive") or effective.lower() != "false":
                errors.append(f"KT_Powerarmor verbs/li[{index}] {launcher} -> {shot}: "
                              f"thingClass={actual}, explosionDamageFalloff={effective}; "
                              "expected native Verse.Projectile_Explosive and false")
        plasma = self.defs["ThingDef", "defName", "Proj_plasmabullet"].find("projectile")
        require(plasma.findtext("damageDef") == "KTBLUEBomb" and
                plasma.findtext("preExplosionSpawnSingleThingDef") == "KT_Shell_EMP_small",
                "Proj_plasmabullet: review native explosion and EMP spawn")
        if len(plasma.findall("stoppingPower")) != 1:
            errors.append("Proj_plasmabullet: expected one stoppingPower after patching")
        return errors


def expansion_defs(paths):
    result = []
    for key, folder in ((UFPC, "1.7/Defs"), (DRAGOON, "Defs"), (UFLI, "1.7/Defs")):
        if key in paths:
            nodes = list(definitions(paths[key] / folder))
            require(nodes, f"{key}: no definitions")
            result.extend(nodes)
    return result


def check_power(merged, original, patch):
    power = merged.defs["ThingDef", "defName", "UFC_Power"]
    expected = deepcopy(original)
    lights = expected.findall(f'comps/li[@Class="{ORIGINAL}"]')
    require(len(lights) == 1 and lights[0].find("graphicDataExtra") is not None,
            "UFC_Power: review original light component")
    native = UFLI in merged.packages
    for name in MARKERS:
        require((("ThingDef", "defName", name) in merged.defs) == native,
                f"UFLI provider marker mismatch: {name}")
    if not native:
        lights[0].set("Class", FALLBACK)
    require(ET.tostring(power) == ET.tostring(expected), "UFC_Power: unexpected light or other fields")
    # Reapply just this compatibility file. No additional change is allowed.
    for op in patch:
        merged.apply(op, "Compatibility")
    require(ET.tostring(power) == ET.tostring(expected), "UFC_Power: patch is not idempotent")


def check_targets(merged, extras, power_patch):
    def thing(name):
        return merged.defs["ThingDef", "defName", name]

    shields = ["KT_ATFieldGenerator"]
    if UFPC in merged.packages:
        shields.append("UFC_Shield_AT")
        original, = [d for d in extras if d.tag == "ThingDef" and d.findtext("defName") == "UFC_Power"]
        check_power(merged, original, power_patch)
        worker = merged.defs["DamageDef", "defName", "UFC_SA_cut"].findtext("workerClass")
        require(worker == "SRA.DamageWorker_AddInjury_NoDamageFactor", "UFPC: check melee injury worker")
        for name in ("UFC_Melee_AOE_III", "UFC_Melee_SA_AOE", "UFC_Melee_SA_AOE_BIG"):
            move = merged.defs["ManeuverDef", "defName", name]
            verb, = move.findall("verb")
            require(move.findtext("requiredCapacity") == name and verb.get("Class") == "CombatExtended.VerbPropertiesCE"
                    and [n.text for n in verb.findall("verbClass")] == ["UFHI.Gear.Verb_MeleeAreaCE"],
                    f"{name}: missing CE verb")
        axe = thing("UFC_Shotgunaxe_black").findall("tools/li")
        require(sorted((t.findtext("power"), t.findtext("armorPenetrationBlunt")) for t in axe)
                == [("220", "80"), ("350", "95")], "UFPC: check black axe tool selection by power")
    else:
        require(("ThingDef", "defName", "UFC_Power") not in merged.defs and
                ("DamageDef", "defName", "UFC_SA_cut") not in merged.defs, "unexpected UFPC input")
    for name in shields:
        require([n.text for n in thing(name).findall("thingClass")] ==
                ["IntegratedDeflectorShields.IntegratedGenerator"], f"{name}: ambiguous AT class")
    if DRAGOON in merged.packages:
        frame = thing("KT_Apparel_PE2_Core")
        bindings = [n.text for n in frame.findall("comps/li/compClass")
                    if n.text in ("CompEquippable", "Verse.CompEquippable", "UFHI.Gear.CompFrameMelee")]
        require(bindings == ["UFHI.Gear.CompFrameMelee"], "PE2: missing or duplicate melee component")
        sword = thing("KTMD_ENERGYSword")
        sweep, = sword.findall('comps/li[@Class="Exosuit.CompProperties_MeleeSweep"]')
        require(sweep.findtext("damageDef") == "Cut" and [n.text for n in sweep.findall("armorPenetration")] == ["55"]
                and [t.findtext("armorPenetrationBlunt") for t in sword.findall("tools/li")
                     if t.findtext("capacities/li") == "WG_HeavySweep"] == ["34"],
                "Dragoon: check native sweep and deflection penetration")
        shot = thing("Proj_203mm")
        require([n.text for n in shot.findall("thingClass")] == ["Projectile_Explosive"] and
                [n.text for n in shot.findall("projectile/explosionDamageFalloff")] == ["false"] and
                thing("KTMD_Apparel_ShoulderCannon").findtext(
                    'verbs/li[verbClass="Verb_LaunchProjectileStatic"]/defaultProjectile') == "Proj_203mm",
                "Dragoon: check shoulder launcher, native projectile and falloff")
    else:
        require(("ThingDef", "defName", "Proj_203mm") not in merged.defs, "unexpected Dragoon input")
    counts = {"UFC_": 0, "KTMD_": 0}
    for node in extras:
        name = node.findtext("defName", "")
        if node.tag != "ThingDef" or not name.startswith(("UFC_", "KTMD_")) or not node.findall("tools/li"):
            continue
        if not enabled(node, merged.packages):
            continue
        tools = deepcopy(thing(name).find("tools"))
        for tool in tools.findall("li"):
            require(tool.attrib.pop("Class", None) == "CombatExtended.ToolCE", f"{name}: missing ToolCE")
            for field in ("armorPenetrationSharp", "armorPenetrationBlunt"):
                values = tool.findall(field)
                require(len(values) == 1 and float(values[0].text) >= 0, f"{name}: check {field}")
                tool.remove(values[0])
        require(ET.tostring(tools) == ET.tostring(node.find("tools")), f"{name}: original tools changed")
        prefix = "UFC_" if name.startswith("UFC_") else "KTMD_"
        counts[prefix] += len(tools.findall("li"))
    ufpc_count = 40 if ANOMALY in merged.packages else 38
    expected = {"UFC_": ufpc_count if UFPC in merged.packages else 0,
                "KTMD_": 4 if DRAGOON in merged.packages else 0}
    require(counts == expected, f"review expansion tool coverage: {counts} vs {expected}")


def xml_profiles(profiles):
    # Single-expansion controls use the same installed inputs. These are XML
    # subsets, separate from the package orders validated for actual QA.
    yield from profiles.items()
    if "full17" in profiles:
        paths = profiles["full17"]
        yield "XML Dragoon only", {k: v for k, v in paths.items() if k != UFPC}
        for paths in profiles.values():
            if UFPC in paths:
                yield f"XML UFPC only (UFLI={UFLI in paths})", {
                    k: v for k, v in paths.items() if k not in EXPANSIONS or k == UFPC}


def check_reapplication(merged, patches):
    # Replay only the gated expansion operations on already patched nodes.
    # An identical second write is also a failure of the missing-field guards.
    nodes = {n for (tag, field, name), n in merged.defs.items()
             if name.startswith(("UFC_", "KTMD_")) or name in (
                 "KT_Apparel_PE2_Core", "Proj_203mm", "BaseIncendiaryProjectile_KTarmor")}
    replay = Composition(deepcopy(list(nodes)), merged.generic, merged.inactive, merged.packages)
    for file in ("Gear/UFPC.xml", "Gear/Dragoon.xml", "Arms/Projectiles.xml"):
        for op in patches[MOD / "Patches" / file]:
            if op.find("operations/li[@MayRequire]") is not None:
                replay.apply(op, file)
    require(not replay.writes, f"optional XML reapplication changed {list(replay.writes)}")


def check_xml(profile="both", with_ufli=False):
    profiles = validate_profiles(profile, with_ufli)
    core = list(definitions(UFHI / "Defs"))
    odyssey = list(definitions(UFHI / "Odyssey/Defs"))
    extra = list(definitions(MOD / "Defs"))
    supplies = {n.findtext("defName") for n in definitions(CE / "Defs/Ammo")
                if n.get("Class") == "CombatExtended.AmmoDef"}
    patches = {}
    for file in sorted((MOD / "Patches").rglob("*.xml")):
        patch = ET.parse(file).getroot()
        require(patch.tag == "Patch" and len(patch) > 0, f"empty or invalid patch: {file}")
        patches[file] = patch
    for file in ("Gear/Dragoon.xml", "Gear/UFPC.xml", "Compatibility/UFPC_Power.xml"):
        require(MOD / "Patches" / file in patches, f"missing optional compatibility patch: {file}")
    for file, deps in ((POWER_PATCH, {UFPC, "dizhuan.sralib"}),
                       (MOD / "Patches/Gear/UFPC.xml", {UFPC}),
                       (MOD / "Patches/Gear/Dragoon.xml",
                        {DRAGOON, "aoba.deadmanswitch.mobiledragoon", "aoba.exosuit.framework"}),
                       (MOD / "Patches/Arms/Projectiles.xml", {DRAGOON}),
                       (MOD / "Patches/Shields/ATField.xml", {UFPC, "kindseal.lol"})):
        gates = patches[file].findall("Operation/operations/li[@MayRequire]")
        require(len(gates) == 1 and set(gates[0].get("MayRequire").lower().split(",")) == deps,
                f"{file.name}: review optional package guard")

    overlaps = defaultdict(set)
    errors = set()
    for name, paths in xml_profiles(profiles):
        extensions = expansion_defs(paths)
        light = "absent"
        if UFPC in paths:
            light = "native" if UFLI in paths else "SRA"
        print(f"{name}: {len(paths)} packages, {len(extensions)} expansion definitions, UFPC light={light}")
        check_variants(paths, core + extra + extensions, odyssey, extensions, patches, supplies, overlaps, errors)
    for owners, names in sorted(overlaps.items()):
        print(f"{owners} ({len(names)} shared, disjoint writes):", ", ".join(sorted(names)))
    require(not errors, "\n".join(sorted(errors)))
    print("KT_Powerarmor: both static launchers retain native explosive classes and falloff")


def check_variants(paths, base, odyssey, extensions, patches, supplies, overlaps, errors):
    anomaly_options = (False, True) if UFPC in paths else (True,)
    switches = (False, True)
    for anomaly, dlc, moe, generic in product(anomaly_options, switches, switches, switches):
        nodes = base + (odyssey if dlc else [])
        packages = set(paths)
        if not anomaly:
            packages.remove(ANOMALY)
        if not dlc:
            packages.remove("ludeon.rimworld.odyssey")
        if moe:
            packages.add(MOE)
        inactive = {(n.tag, n.findtext("defName")) for n in nodes if not enabled(n, packages)}
        active = (deepcopy(n) for n in nodes if enabled(n, packages))
        merged = Composition(active, generic, inactive, packages)
        for file, patch in patches.items():
            owner = file.parent.name if file.parent.name != "Patches" else "NativeArms"
            for index, op in enumerate(patch, 1):
                try:
                    merged.apply(op, owner)
                except (ValueError, SyntaxError, KeyError) as exc:
                    raise ValueError(f"{file.relative_to(MOD)} #{index}: {exc}") from exc
        check_targets(merged, extensions, patches[POWER_PATCH])
        if dlc and moe and generic and extensions:
            check_reapplication(merged, patches)
        for (_, name), fields in merged.writes.items():
            owners = sorted(set(fields.values()))
            if len(owners) > 1:
                overlaps[" + ".join(owners)].add(name)
        count = merged.ammo(supplies)
        require(count == 46 + int(moe), f"unexpected ammunition set count: {count}")
        print(f"Anomaly={anomaly} Odyssey={dlc} MoeLotl={moe} genericAmmo={generic}: "
              f"{len(merged.writes)} patched defs, {count} ammo sets")
        errors.update(merged.shoulder())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    profile_options(parser)
    args = parser.parse_args()
    try:
        check_xml(args.profile, args.with_ufli)
    except (OSError, ValueError, KeyError, ET.ParseError) as exc:
        raise SystemExit(f"package XML failed: {exc}") from exc
