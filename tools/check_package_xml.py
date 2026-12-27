"""Offline composition of the XPath and patch operations used by this package."""
from collections import defaultdict
from copy import deepcopy
from itertools import product
from pathlib import Path
import re
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
MOD = ROOT / "mod"
UFHI = ROOT / "upstream/UFHI/1.7"
CE = ROOT / "upstream/CombatExtended"
AMMO_SET = "CombatExtended.AmmoSetDef"
MOE = "fxz.moelotlzombie.update"


def require(condition, message):
    if not condition:
        raise ValueError(message)


def definitions(folder):
    for xml in sorted(folder.rglob("*.xml")):
        root = ET.parse(xml).getroot()
        require(root.tag == "Defs", f"{xml}: expected Defs")
        yield from root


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
        if tail == "[not(comps)]":
            if node.find("comps") is not None:
                continue
            targets = [node]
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
        require(conditional or targets, f"missing target: {name}{tail}")
        for target in targets:
            # @Name and defName can address the same concrete Def.
            yield (tag, node.findtext("defName") or name), node, target


def child_key(node):
    if node.tag != "li":
        return node.tag
    return "li:" + (node.get("Class") or node.findtext("compClass") or (node.text or "").strip())


class Composition:
    def __init__(self, nodes, generic, inactive):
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
        if kind.endswith("Conditional"):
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


def check_xml():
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

    overlaps = defaultdict(set)
    errors = set()
    for dlc, moe, generic in product((False, True), repeat=3):
        nodes = core + extra + (odyssey if dlc else [])
        inactive = {(n.tag, n.findtext("defName")) for n in nodes if not moe and n.get("MayRequire") == MOE}
        active = (deepcopy(n) for n in nodes if moe or n.get("MayRequire") != MOE)
        merged = Composition(active, generic, inactive)
        for file, patch in patches.items():
            owner = file.parent.name if file.parent.name != "Patches" else "NativeArms"
            for index, op in enumerate(patch, 1):
                try:
                    merged.apply(op, owner)
                except (ValueError, SyntaxError, KeyError) as exc:
                    raise ValueError(f"{file.relative_to(MOD)} #{index}: {exc}") from exc
        for (_, name), fields in merged.writes.items():
            owners = sorted(set(fields.values()))
            if len(owners) > 1:
                overlaps[" + ".join(owners)].add(name)
        count = merged.ammo(supplies)
        print(f"Odyssey={dlc} MoeLotl={moe} genericAmmo={generic}: "
              f"{len(merged.writes)} patched defs, {count} ammo sets")
        errors.update(merged.shoulder())
    for owners, names in sorted(overlaps.items()):
        print(f"{owners} ({len(names)} shared, disjoint writes):", ", ".join(sorted(names)))
    require(not errors, "\n".join(sorted(errors)))
    print("KT_Powerarmor: both static launchers retain native explosive classes and falloff")


if __name__ == "__main__":
    try:
        check_xml()
    except (ValueError, KeyError, ET.ParseError) as exc:
        raise SystemExit(f"package XML failed: {exc}") from exc
