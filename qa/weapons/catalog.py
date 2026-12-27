"""Generate selectable RimWorld 1.7 weapon cases from installed XML. Python 3.10+."""
import argparse
from collections import Counter, defaultdict
from copy import deepcopy
from hashlib import sha256
import json
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT / "tools"))
from check_package_xml import Composition

WORKSHOP = Path.home() / ".local/share/Steam/steamapps/workshop/content/294100"
PACKS = {"ufhi": "3555662938", "ufpc": "3698316804", "dragoon": "3569644276"}
GAME = ROOT / "game"
LOCAL = ROOT / "mod"


def text(node, key):
    return (node.findtext(key) or "").strip()


def values(node, path):
    return [e.text.strip() for e in node.findall(path) if e.text and e.text.strip()]


def typename(node):
    return node.get("Class") or text(node, "compClass")


def key(node):
    return text(node, "defName")


OFFICIAL = ("Core", "Royalty", "Ideology", "Biotech", "Anomaly", "Odyssey")
LIBRARIES = ("2009463077", "3565275325", "2890901044", "3498575851", "3352894993",
             "3819799478", "3377130226")
BY_ITEM = {item: pack for pack, item in PACKS.items()}
DMS = "3377130226"
ODYSSEY = "ludeon.rimworld.odyssey"
STATUSES = ("active", "optional", "inactive")
KINDS = ("ranged", "melee", "mech", "turret", "gear", "ability", "strike")
WALKER_SUITE = "20261226T180230Z-suite-6lhaqr_1"
WALKER_KINDS = ("KT_Main_battlewalker", "KT_Main_battlewalker_PawnKind_main_autogun",
                "KT_Main_battlewalker_PawnKind_main_gatling")
WALKER_MODES = {"KT_FlyOver_AX_Attack": ("cast", "cast2"), "KT_doommissile": ("cast",)}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def split_ids(raw):
    return {s.strip().lower() for s in raw.split(",") if s.strip()}


def requires(node):
    return split_ids(node.get("MayRequire", ""))


def folders(base, active):
    config = base / "LoadFolders.xml"
    if not config.exists():
        return ["", "1.7"]
    result = []
    for item in ET.parse(config).findall("v1.7/li"):
        any_of = split_ids(item.get("IfModActive", ""))
        every = split_ids(item.get("IfModActiveAll", ""))
        if (any_of and not any_of.intersection(active)) or not every.issubset(active):
            continue
        if active.intersection(split_ids(item.get("IfModNotActive", ""))):
            continue
        result.append(item.text.strip("/"))
    return result


def merge(base, child):
    """Merge XML fields, appending list entries unless the child resets that field."""
    if child.get("Inherit", "").lower() == "false" or not len(child):
        return deepcopy(child)
    out = deepcopy(base)
    out.attrib.update(child.attrib)
    seen = set()
    for item in child:
        prev = out.find(item.tag)
        if prev is None or item.tag == "li" or item.tag in seen:
            out.append(deepcopy(item))
        else:
            out.insert(list(out).index(prev), merge(prev, item))
            out.remove(prev)
        seen.add(item.tag)
    return out


def composed(nodes, patches, generic, inactive=()):
    # Keep the optional MoeLotl Def in the inventory so its conditional patch can be inspected.
    xml = Composition(deepcopy(nodes), generic, set(inactive))
    for path, ops in patches:
        owner = path.parent.name if path.parent.name != "Patches" else "NativeArms"
        for op in ops:
            xml.apply(op, owner)
    return xml


def supply_map(xml):
    result = {}
    for (tag, field, name), node in xml.defs.items():
        if field == "defName" and tag == "CombatExtended.AmmoSetDef":
            result[name] = [a.tag for a in node.findall("ammoTypes/*")]
    return result


def fields(node, names):
    """Keep Def names as strings and expose numeric XML literals as JSON numbers."""
    result = {}
    for name in names.split():
        value = text(node, name)
        if not value:
            continue
        if re.fullmatch(r"-?\d+", value):
            value = int(value)
        elif re.fullmatch(r"-?\d*\.\d+", value):
            value = float(value)
        elif value.lower() in ("true", "false"):
            value = value.lower() == "true"
        result[name] = value
    return result


def product_xml(base):
    return {str(p.relative_to(base)): sha256(p.read_bytes()).hexdigest()
            for p in sorted(base.rglob("*.xml"))}


class Catalog:
    def __init__(self, workshop, local=LOCAL, dependencies=None):
        bases = {item: workshop / item for item in (*LIBRARIES, *PACKS.values())}
        bases.update(dependencies or {})
        bases.update({k: GAME / "Data" / k for k in OFFICIAL})
        bases["mod"] = local
        self.product = product_xml(local)
        about = {k: ET.parse(p / "About/About.xml").getroot() for k, p in bases.items()}
        self.active = {text(n, "packageId").lower() for n in about.values()}
        require(len(self.active) == 17 and "" not in self.active, "expected 17 different packages")
        for k, n in about.items():
            require(k == "Core" or "1.7" in values(n, "supportedVersions/li"), f"{k} lacks 1.7")
        self.locations = {item: folders(base, self.active) for item, base in bases.items()}
        self.source = {}
        self.parents = {}
        self.conditions = {}
        self.external = {}
        self.edits = []
        self.rows = []
        self.patch_notes = []
        self.input_count = Counter()
        local_nodes = []
        for item, base in bases.items():
            for sub in self.locations[item]:
                for f in sorted((base / sub / "Defs").rglob("*.xml")):
                    source = f"{item}/{f.relative_to(base)}"
                    for n in ET.parse(f).getroot():
                        name = key(n)
                        ident = n.tag, name
                        if item in BY_ITEM:
                            self.input_count[BY_ITEM[item]] += 1
                            if name:
                                require(ident not in self.source, f"duplicate {ident}")
                                self.source[ident] = source
                                self.conditions[ident] = requires(n)
                                if "Odyssey" in sub:
                                    self.conditions[ident].add(ODYSSEY)
                            local_nodes.append(n)
                        elif item == "mod":
                            local_nodes.append(n)
                        elif requires(n) <= self.active:
                            if n.get("Name"):
                                self.parents[n.tag, n.get("Name")] = n
                            if n.tag in ("AbilityDef", "ManeuverDef") or (
                                n.tag == "ThingDef" and (n.find("verbs") is not None or n.find("tools") is not None)
                            ):
                                self.external[ident] = (n, source)
        self.patch_inputs(bases, {text(n, "name") for n in about.values()})
        patches = [(f, ET.parse(f).getroot()) for f in sorted((local / "Patches").rglob("*.xml"))]
        self.patch_count = len(patches)
        disabled = {ident for ident, needs in self.conditions.items() if needs - self.active}
        enabled = [n for n in local_nodes if (n.tag, key(n)) not in disabled]
        for generic in (False, True):
            composed(enabled, patches, generic, disabled)
        self.generic = supply_map(composed(local_nodes, patches, True))
        xml = composed(local_nodes, patches, False)
        require(self.product == product_xml(local), "product XML changed during composition")
        self.supplies = supply_map(xml)
        self.ammo_sets = {name: xml.defs["CombatExtended.AmmoSetDef", "defName", name]
                          for name in self.supplies}
        self.patches = {k: sorted(set(v.values())) for k, v in xml.writes.items()}
        self.xml = {}
        for (tag, field, name), n in xml.defs.items():
            if field == "@Name":
                self.parents[tag, name] = n
            elif (tag, name) in self.source:
                self.xml[tag, name] = n
        self.ancestry = {}
        self.resolved = {}
        for ident, node in self.xml.items():
            parents = []
            self.resolved[ident] = self.resolve(node, parents)
            self.ancestry[ident] = parents
        self.things = self.table("ThingDef")
        self.pawns = self.table("PawnKindDef")
        self.abilities = self.table("AbilityDef")
        self.hediffs = self.table("HediffDef")
        self.strikes = self.table("UFHICHEOrbitalSupportLibrary.OrbitalStrikeDef")
        self.warheads = self.table("UFHICHEOrbitalSupportLibrary.OrbitalWarheadDef")

    def patch_inputs(self, bases, names):
        ce = bases["2890901044"] / "Patches/Core"
        moves = ET.parse(ce / "Maneuvers/Maneuvers.xml")
        self.ce_melee = moves.findtext("Operation/value/verbClass")
        require(self.ce_melee == "CombatExtended.Verb_MeleeAttackCE", "CE maneuvers changed")
        grenades = ET.parse(ce / "ThingDefs_Misc/Weapons_Grenades.xml")
        grenade = self.parents["ThingDef", "BaseGrenadeProjectile"]
        for op in grenades.getroot():
            target = text(op, "xpath")
            if target == 'Defs/ThingDef[@Name="BaseGrenadeProjectile"]/thingClass':
                grenade.find("thingClass").text = text(op, "value/thingClass")
            if target == 'Defs/ThingDef[@Name="BaseGrenadeProjectile"]/projectile':
                if text(op, "attribute") == "Class":
                    grenade.find("projectile").set("Class", text(op, "value"))
                elif typename(op) == "PatchOperationAdd":
                    grenade.find("projectile").extend(deepcopy(list(op.find("value"))))
        # These two replacements affect the PE-2 even though they target dependency parents.
        for sub in self.locations[DMS]:
            for f in sorted((bases[DMS] / sub / "Patches").rglob("*.xml")):
                for op in ET.parse(f).iter():
                    target = text(op, "xpath")
                    match = re.fullmatch(r'Defs/ThingDef\[@Name="(DMS_BaseDragoonWeapon|DMS_ModuleApparelCore)"\]/tools', target)
                    if not match:
                        continue
                    require(typename(op) == "PatchOperationReplace", f"review {target}")
                    parent = self.parents["ThingDef", match[1]]
                    parent.remove(parent.find("tools"))
                    parent.append(deepcopy(op.find("value/tools")))
                    self.edits.append(f"{DMS}/{f.relative_to(bases[DMS])} → {match[1]}")
        require(len(self.edits) == 2, "DMS 1.7 LoadFolders / CE tools changed")
        for item in BY_ITEM:
            for sub in self.locations[item]:
                for f in sorted((bases[item] / sub / "Patches").rglob("*.xml")):
                    for op in ET.parse(f).getroot():
                        gates = values(op, "mods/li")
                        if typename(op) == "PatchOperationFindMod" and not names.intersection(gates):
                            self.patch_notes.append(f"{f.name} / {', '.join(gates)}")
                        else:
                            # In this profile the only other upstream operations edit joy and storytelling.
                            require(text(op, "xpath").startswith(("Defs/StorytellerDef", "Defs/JoyGiverDef", "/Defs/StorytellerDef")),
                                    f"new upstream patch: {f.name}")

    def resolve(self, node, chain):
        parent = node.get("ParentName")
        if not parent:
            return node
        require(parent not in chain, f"inheritance loop {chain}")
        chain.append(parent)
        base = self.parents.get((node.tag, parent))
        if base is None:
            require(parent == "RKBasePawnKind" and "solaris.ratkinracemod" not in self.active,
                    f"unknown parent {node.tag} {parent} for {key(node)}")
            return node
        return merge(self.resolve(base, chain), node)

    def table(self, tag):
        return {k: node for (t, k), node in self.resolved.items() if t == tag}


    def emit(self, node, kind, mode, family, expected, owner=None, inactive="", target=""):
        ident = node.tag, key(node)
        carrier = (owner.tag, key(owner)) if owner is not None else ident
        origin = self.source[carrier]
        owner_pack = BY_ITEM[origin.split("/")[0]]
        source = self.source[ident] if ident in self.source else self.external[ident][1]
        pack = BY_ITEM.get(source.split("/")[0], owner_pack)
        needs = self.conditions.get(ident, set()) | self.conditions[carrier]
        if target:
            needs |= self.conditions[self.strikes[target].tag, target]
        missing = sorted(needs - self.active)
        name = key(node)
        host = key(owner) if owner is not None else ""
        uid = ".".join(s for s in (pack, kind, name, host, mode) if s)
        status = "inactive" if inactive else "optional" if missing else "active"
        row = dict(id=uid, pack=pack, kind=kind, defName=name, owner=host, mode=mode,
                   family=family, label=text(node, "label") or name, status=status,
                   source=source, defType=node.tag, ownerPack=owner_pack, expected=expected)
        if status != "active":
            row["fixture"] = "disabled"
        elif expected.get("binding") == "apparel" and kind == "melee":
            row["fixture"] = "apparelTools"
        elif len(expected.get("capacities", [])) > 1:
            row["fixture"] = "capacity"
        elif kind == "strike" or not re.fullmatch(r"verb\d+|tool\d+|alt\d+|cast|coaxial", mode):
            row["fixture"] = "special"
        else:
            row["fixture"] = "direct"
        if owner is not None:
            row.update(ownerType=owner.tag, ownerSource=origin)
        if needs:
            row["requires"] = sorted(needs)
        if missing:
            row["missing"] = missing
        if inactive:
            row["reason"] = inactive
        if self.ancestry.get(ident):
            row["parents"] = self.ancestry[ident]
        if ident in self.patches:
            row["patches"] = self.patches[ident]
        self.rows.append(row)

    def carriers(self):
        # Key by actual provider, not by a generic trade/weapon tag.
        self.forms = {}
        owners = defaultdict(dict)
        for name, h in self.hediffs.items():
            forms = values(h, "comps/li/linkedWeapons/li")
            for gun in forms:
                require(gun in self.things and gun not in self.forms, f"review switch {gun}")
                self.forms[gun] = dict(switchGroup=name, forms=forms)
        for name, n in self.things.items():
            for gun in values(n, "building/turretGunDef"):
                owners[gun][name] = ("turret", n, "building")
            for gun in values(n, "comps/li/weapon"):
                owners[gun][name] = ("mech", n, "module")
            for h in values(n, "comps/li/hediff"):
                if h in self.hediffs:
                    for gun in values(self.hediffs[h], "comps/li/turretDef"):
                        owners[gun][name] = ("gear", n, h)
        self.human = defaultdict(list)
        for name, pawn in self.pawns.items():
            race = self.things.get(text(pawn, "race"))
            tags = set(values(pawn, "weaponTags/li"))
            initial = {k for k, n in self.things.items() if tags.intersection(values(n, "weaponTags/li"))}
            if race is None:
                for gun in initial:
                    self.human[gun].append(name)
                continue
            for gun in values(race, "comps/li/turretDef"):
                owners[gun][name] = ("mech", pawn, "mounted")
            if race.find("tools/li") is not None:
                owners[key(race)][name] = ("mech", pawn, "body")
            linked = set()
            for h in values(pawn, "startingHediffs/li/def"):
                linked.update(values(self.hediffs[h], "comps/li/linkedWeapons/li"))
            for gun in sorted(initial | linked):
                path = "weaponTags" if gun in initial else "linkedWeapons"
                owners[gun][name] = ("mech", pawn, path)
        self.drop = defaultdict(set)
        for name, raid in self.table("UFPC.RaidDropConfigDef").items():
            for target in values(raid, ".//buildingDef") + values(raid, ".//pawnKindDef"):
                self.drop[target].add(name)
        for name, n in self.things.items():
            for pawn in values(n, "comps/li/units/li/pawnKindDef"):
                self.drop[pawn].add(name)
        for gun in owners:
            require(gun in self.things and (self.things[gun].findall("verbs/li") or
                    self.things[gun].findall("tools/li")), f"unresolved host weapon {gun}")
        return owners

    def context(self, n, owner, path):
        name = key(n)
        info = dict(binding=path, **self.forms.get(name, {}))
        host = owner if owner is not None else n
        if owner is not None and owner.tag == "PawnKindDef":
            info["race"] = text(owner, "race")
        if self.drop.get(key(host)):
            info["deployments"] = sorted(self.drop[key(host)])
        if name in self.human:
            info["pawnTagsMatch"] = sorted(self.human[name])
        module = text(host, "comps/li/ItemDef")
        if module:
            require(text(self.things[module], "comps/li/EquipedThingDef") == key(host),
                    f"one-way module {module}")
            info["module"] = module
        return info

    def feed(self, node):
        result = {}
        for comp in node.findall("comps/li"):
            ammo = text(comp, "ammoSet")
            if ammo:
                ammo_set = self.ammo_sets[ammo]
                result.update(ammoSet=ammo, ammo=self.supplies[ammo], genericAmmo=self.generic[ammo],
                              magazineClass=typename(comp),
                              ammoConsumedPerShot=int(text(ammo_set, "ammoConsumedPerShot") or 1),
                              isMortarAmmoSet=text(ammo_set, "isMortarAmmoSet").lower() == "true")
            result.update(fields(comp, "magazineSize reloadTime maxCharges ammoDef ammoCountPerCharge "
                                       "baseReloadTicks reloadTicks fuelCapacity fuelConsumptionRate"))
            fuels = values(comp, "fuelFilter/thingDefs/li")
            if fuels:
                result["fuels"] = fuels
            if typename(comp) == "UFHI.Turrets.CompTurretFeed":
                result["turretFeed"] = True
        return result

    def projectile(self, shot):
        if not shot:
            return {}
        result = {"projectile": shot}
        node = self.things.get(shot)
        if node is not None:
            result["projectileClass"] = text(node, "thingClass")
            result["projectileSource"] = self.source["ThingDef", shot]
            props = node.find("projectile")
            if props is not None:
                result["projectileProperties"] = typename(props) or "ProjectileProperties"
                result["impact"] = fields(props, "damageDef damageAmountBase armorPenetrationBase "
                                                 "armorPenetrationSharp armorPenetrationBlunt explosionRadius "
                                                 "explosionDamageFalloff pelletCount")
            children = node.findall(".//bulletLaunches/li")
            if children:
                result["submunitions"] = [fields(i, "projectileDef bulletCount") for i in children]
        return result

    def verb_rows(self, node, owner, kind, context):
        supply = self.feed(node)
        if kind == "turret":
            supply.update(self.feed(owner))
            supply["buildingClass"] = text(owner, "thingClass")
            for ext in owner.findall("modExtensions/li"):
                supply.update(fields(ext, "noautoattack smartPenetrationTargeting"))
        for i, v in enumerate(node.findall("verbs/li"), 1):
            info = dict(context, **supply, verb=text(v, "verbClass"))
            info.update(fields(v, "range minRange burstShotCount ticksBetweenBurstShots warmupTime "
                                  "additionalProjectilesPerShot consumeFuelPerShot ammoConsumptionMode "
                                  "beamDamageDef beamDamageAmount hitRadius pathHitRadius damageBeamPath "
                                  "beamChanceToAttachFire beamChanceToStartFire beamArmorPenetration"))
            family = info.get("switchGroup", info["verb"])
            primary = self.projectile(text(v, "defaultProjectile"))
            self.emit(node, kind, f"verb{i}", family, {**info, **primary}, owner)
            if owner is not None and any(typename(c) == "ECT.CompProperties_ManualAimMode"
                                         for c in owner.findall("comps/li")):
                self.emit(node, kind, "manual", family, dict(info, **primary, manualAim=True), owner)
            for slot, alt in enumerate(v.findall("alternativeProjectiles/li"), 1):
                require(i == 1, f"review selector {key(node)}")
                shot = self.projectile(text(alt, "projectile"))
                self.emit(node, kind, f"alt{slot}", family, dict(info, **shot, selector=slot), owner)
        for ext in node.findall("modExtensions/li[projectile]"):
            require(typename(ext).endswith("CoaxialWeapon"), f"review extension {key(node)}")
            info = dict(context, component=typename(ext), **self.projectile(text(ext, "projectile")))
            info.update(fields(ext, "ammoThingDef maxAmmo shotsPerAmmoItem reloadTicks range minRange "
                                    "burstShotCount ticksBetweenBurstShots cooldownTicks"))
            self.emit(node, kind, "coaxial", "coaxial", info, owner)

    def melee_rows(self, node, owner, context):
        for index, tool in enumerate(node.findall("tools/li"), 1):
            capacities = values(tool, "capacities/li")
            require(capacities, f"empty tool {key(node)}")
            for slot, capacity in enumerate(capacities):
                move, source = self.moves[capacity]
                verb = text(move, "verb/verbClass")
                if verb == "Verb_MeleeAttackDamage":
                    verb = self.ce_melee
                info = dict(context, toolIndex=index, capacities=capacities, capacity=capacity, maneuver=key(move),
                            maneuverSource=source, verb=verb, toolClass=typename(tool) or "Tool")
                info.update(fields(tool, "label power cooldownTime armorPenetration armorPenetrationSharp "
                                         "armorPenetrationBlunt chanceFactor linkedBodyPartsGroup"))
                info.update(fields(move.find("verb"), "meleeDamageDef"))
                if verb == "Exosuit.Verb_MeleeSweep":
                    sweep = node.find('comps/li[@Class="Exosuit.CompProperties_MeleeSweep"]')
                    require(sweep is not None, f"missing native sweep component {key(node)}")
                    info["sweep"] = fields(sweep, "damageDef damage armorPenetration radius angle")
                extra = tool.findall("extraMeleeDamages/li")
                if extra:
                    info["extraDamage"] = [fields(i, "def amount chance") for i in extra]
                mode = f"tool{index}" if slot == 0 else f"tool{index}.{capacity}"
                self.emit(node, "melee", mode, context.get("switchGroup", capacity), info, owner)

    def weapons(self):
        owners = self.carriers()
        moves = [pair for (tag, _), pair in self.external.items() if tag == "ManeuverDef"]
        moves.extend((n, self.source["ManeuverDef", k]) for k, n in self.table("ManeuverDef").items())
        self.moves = {}
        for n, path in moves:
            cap = text(n, "requiredCapacity")
            if cap:
                require(cap not in self.moves, f"multiple maneuvers for {cap}")
                self.moves[cap] = (n, path)
        for k, n in self.things.items():
            if n.find("tools/li") is None and n.find("verbs/li") is None:
                continue
            fallback = ("gear", None, "apparel") if n.find("apparel") is not None else ("ranged", None, "equipped")
            for kind, owner, path in owners[k].values() or [fallback]:
                context = self.context(n, owner, path)
                self.verb_rows(n, owner, kind, context)
                self.melee_rows(n, owner, context)

    def orbital(self, node, owner, name, details):
        strike = self.strikes[name]
        info = dict(details, strike=name, strikeSource=self.source[strike.tag, name])
        info.update(fields(strike, "workerClass kind shellCount worldRadius worldBiome cooldownTicks"))
        for head in values(strike, "warheads/li"):
            warhead = self.warheads[head]
            require("warhead" not in info, f"review multiple warheads for {name}")
            info["warhead"] = head
            info.update(fields(warhead, "damageDef damageAmount armorPenetration explosionRadius skyfallerDef"))
            info.update(self.projectile(text(warhead, "projectileDef")))
        self.emit(node, "strike", name, "orbital", info, owner, target=name)

    def ability_rows(self):
        grants = defaultdict(list)
        for node in (*self.hediffs.values(), *self.things.values(), *self.pawns.values()):
            for path in ("comps/li/abilityDef", "comps/li/abilityDefs/li", "abilities/li"):
                for name in values(node, path):
                    grants[name].append(node)
        abilities = dict(self.abilities)
        for name in sorted(grants.keys() - abilities.keys()):
            entry, _ = self.external["AbilityDef", name]
            abilities[name] = self.resolve(entry, [])
        for name, node in sorted(abilities.items()):
            for owner in grants[name] or [None]:
                reason = "" if owner is not None else "没有找到装备、植入或 PawnKind 授予"
                info = dict(verb=text(node, "verbProperties/verbClass"), **self.feed(node))
                if owner is not None and owner.tag == "ThingDef":
                    info.update(self.feed(owner))
                info.update(fields(node, "charges cooldownTicksRange cooldownPerCharge"))
                info.update(fields(node.find("verbProperties"), "range warmupTime"))
                info["components"] = [typename(c) for c in node.findall("comps/li")]
                # Keep grants from every abilities list. ArmsProbe.Walkers verified both
                # abilities on each kind. A single grant can drive multiple fire modes.
                if (owner is not None and owner.tag == "PawnKindDef"
                        and key(owner) in WALKER_KINDS and name in WALKER_MODES):
                    info["grantEvidence"] = dict(suite=WALKER_SUITE, scope="grantOnly",
                                                 kind=1, direct=1, granted=1)
                strikes = values(node, "modExtensions/li/strikes/li")
                fly = text(node, "comps/li/flyOverDef")
                if strikes:
                    for strike in strikes:
                        self.orbital(node, owner, strike, info)
                elif fly:
                    aircraft = self.things[fly]
                    payloads = [c for c in aircraft.findall("comps/li")
                                if text(c, "projectileDef") or text(c, "skyfallerDef")]
                    require(payloads, f"unresolved flyover {fly}")
                    for index, comp in enumerate(payloads, 1):
                        shot = self.projectile(text(comp, "projectileDef"))
                        slot = dict(info, flyOver=fly, mount=index, component=typename(comp), **shot)
                        slot["flyOverSource"] = self.source["ThingDef", fly]
                        slot.update(fields(comp, "skyfallerDef maxProjectiles maxStrafeProjectiles "
                                                 "minStrafeProjectiles shellsPerVolley"))
                        mode = "cast" if index == 1 else f"cast{index}"
                        self.emit(node, "ability", mode, "flyover", slot, owner, reason)
                else:
                    shot = text(node, "verbProperties/defaultProjectile") or text(node, "comps/li/projectileDef")
                    info.update(self.projectile(shot))
                    self.emit(node, "ability", "cast", name, info, owner, reason)

    def special_rows(self):
        for k, node in self.things.items():
            pulse = 0
            for comp in node.findall("comps/li"):
                cls = typename(comp)
                info = dict(component=cls)
                for strike in values(comp, "strikes/li"):
                    self.orbital(node, None, strike, info)
                if text(comp, "beamThingDef"):
                    info.update(fields(comp, "beamThingDef lavaThingDef cooldownTicks"))
                    self.emit(node, "strike", "beam", "orbitalBeam", info)
                elif text(comp, "payloadThingDef"):
                    payload = self.things[text(comp, "payloadThingDef")]
                    ext = payload.find("modExtensions/li[projectileDef]")
                    info.update(fields(comp, "worldObjectDef payloadThingDef"))
                    info.update(fields(ext, "explosionCount impactAreaRadius bombIntervalTicks"))
                    info.update(self.projectile(text(ext, "projectileDef")))
                    self.emit(node, "strike", "world", "globalBallistic", info)
                elif text(comp, "interceptorProjectileDef"):
                    info.update(self.projectile(text(comp, "interceptorProjectileDef")))
                    info.update(fields(comp, "burstCount checkInterval"))
                    self.emit(node, "gear", "intercept", "interceptor", info)
                elif cls.endswith(".CompProperties_PulseElectrode"):
                    pulse += 1
                    info.update(fields(comp, "damageDef damageAmount explosionRadius empDamageAmount "
                                             "armorPenetration turretOffset range cooldownTicks"))
                    self.emit(node, "turret", f"pulse{pulse}", "tesla", info)
                elif cls.endswith(".CompProperties_LaserADS"):
                    air = fields(comp, "defaultMinDamage cooldownTicks")
                    ground = fields(comp, "groundRange groundDamageAmount groundArmorPenetration "
                                          "groundDamageIntervalTicks groundIgniteSize")
                    self.emit(node, "turret", "intercept", "laserADS", dict(info, **air))
                    self.emit(node, "turret", "ground", "laserADS", dict(info, **ground))
                elif cls == "CompProperties_Explosive" and "TrapIEDBase" in self.ancestry["ThingDef", k]:
                    info.update(fields(comp, "explosiveDamageType explosiveRadius wickTicks"))
                    self.emit(node, "gear", "detonate", "ied", info)
            for ext in node.findall("modExtensions/li"):
                if typename(ext) == "DeflectorShields.DeflectorShieldControllerProperties":
                    info = fields(ext, "reflectionDamageMultiplier reflectionScatterRadius")
                    info.update(component=typename(ext), trigger="incomingProjectile")
                    self.emit(node, "gear", "reflect", "reflection", info)

    def build(self):
        self.rows.clear()
        self.weapons()
        self.ability_rows()
        self.special_rows()
        self.rows.sort(key=lambda r: (list(PACKS).index(r["pack"]), r["id"]))

    def shots(self, statuses):
        pending = {r["expected"]["projectile"] for r in self.rows
                   if r["status"] in statuses and "projectile" in r["expected"]}
        found = set()
        while pending:
            shot = pending.pop()
            if shot not in found:
                found.add(shot)
                require(shot in self.things and self.things[shot].find("projectile") is not None,
                        f"missing projectile {shot}")
                pending.update(values(self.things[shot], ".//projectileDef"))
        return found

    def validate(self):
        ids = set()
        modes = set()
        for r in self.rows:
            uid = r["id"]
            require(re.fullmatch(r"[\w.-]+", uid, re.ASCII) and uid not in ids, f"bad id {uid}")
            ids.add(uid)
            ident = tuple(r[k] for k in ("pack", "kind", "defName", "owner", "mode"))
            require(ident not in modes and r["family"] and r["expected"], f"bad mode {uid}")
            modes.add(ident)
        names = {r["defName"] for r in self.rows}
        hosts = {r["owner"] for r in self.rows}
        pairs = {(r["defName"], r["owner"]) for r in self.rows}
        verbs = {(r["defName"], r["mode"]) for r in self.rows}
        tools = {(r["defName"], r["expected"].get("toolIndex"), r["expected"].get("capacity"))
                 for r in self.rows if r["kind"] == "melee"}
        for k, n in self.things.items():
            if n.find("projectile") is not None:
                require(k not in names, f"projectile cannot be an entry: {k}")
            for i, v in enumerate(n.findall("verbs/li"), 1):
                require((k, f"verb{i}") in verbs, f"missing verb {k} {i}")
                for a in range(1, len(v.findall("alternativeProjectiles/li")) + 1):
                    require((k, f"alt{a}") in verbs, f"missing selector {k} {a}")
            for i, tool in enumerate(n.findall("tools/li"), 1):
                for cap in values(tool, "capacities/li"):
                    require((k, i, cap) in tools, f"missing tool {k} {i} {cap}")
            for gun in values(n, "building/turretGunDef") + values(n, "comps/li/weapon"):
                require((gun, k) in pairs, f"missing weapon {k} → {gun}")
            for gun in values(n, "comps/li/turretDef"):
                require((gun, k) in pairs, f"missing mount {k} → {gun}")
            if text(n, "equipmentType") == "Primary":
                require(k in names, f"unclassified primary {k}")
            if text(n, "comps/li/payloadThingDef"):
                require((k, "world") in verbs, f"missing world attack {k}")
        for (tag, k), n in self.resolved.items():
            for path in ("comps/li/abilityDef", "comps/li/abilityDefs/li", "abilities/li"):
                for ability in values(n, path):
                    require((ability, k) in pairs, f"missing grant {k} → {ability}")
            for strike in values(n, ".//strikes/li"):
                require((k, strike) in verbs, f"missing strike {k} → {strike}")
        require(self.forms.keys() <= names and self.abilities.keys() <= names, "missing form or ability")
        for pawn in WALKER_KINDS:
            for ability, expected_modes in WALKER_MODES.items():
                active_modes = {r["mode"] for r in self.rows if r["owner"] == pawn
                                and r["defName"] == ability and r["status"] == "active"}
                require(active_modes == set(expected_modes), f"review walker grant {pawn} → {ability}")
        require(self.strikes.keys() == {r["expected"]["strike"] for r in self.rows
                                        if "strike" in r["expected"]}, "strike inventory changed")
        projectiles = {k for k, n in self.things.items() if n.find("projectile") is not None}
        all_shots = self.shots(STATUSES)
        active = self.shots(["active"])
        unused = {
            "projectile": sorted(projectiles - all_shots),
            "maneuver": sorted(self.table("ManeuverDef").keys() - {r["expected"].get("maneuver") for r in self.rows}),
            "warhead": sorted(self.warheads.keys() - {r["expected"].get("warhead") for r in self.rows}),
        }
        require(unused == {"projectile": ["Bullet_KT_LMG"],
                           "maneuver": ["KT_Melee_AOE_III", "UFC_Melee_SA_AOE"],
                           "warhead": ["UFHICHE_HeavyHE"]}, f"review unmatched definitions {unused}")
        def group(kind):
            return {r["defName"] for r in self.rows if r["pack"] == "ufhi" and r["kind"] == kind}

        ufhi = {k for (t, k), f in self.source.items() if f.startswith(PACKS["ufhi"] + "/")}
        compared = {
            "手持远程": group("ranged"),
            "炮塔建筑": {r["owner"] for r in self.rows if r["kind"] == "turret" and r["owner"]},
            "炮塔与背包武器": {r["defName"] for r in self.rows
                              if r["expected"].get("binding") in ("building", "KT_JETPACK_TURRET")},
            "机械体": {text(p, "race") for k, p in self.pawns.items() if k in hosts},
            "PawnKindDef": self.pawns.keys() & hosts,
            "机械体武器": group("mech"),
            "近战": {k for k in group("melee") if self.things[k].find("verbs/li") is None
                   and self.things[k].find("race") is None},
            "AbilityDef": names & self.abilities.keys(),
            "OrbitalStrikeDef": self.strikes.keys(),
            "OrbitalWarheadDef": self.warheads.keys() - set(unused["warhead"]),
            "弹体": all_shots,
        }
        doc = (ROOT / "docs/coverage.md").read_text(encoding="utf-8")
        report = {}
        for title, covered in compared.items():
            section = doc.split("## " + title + "\n", 1)[1].split("\n## ", 1)[0]
            entries = re.findall(r"^\|[^|]*\|[^|]*\|\s*\x60([\w.]+)\x60\s*\|", section, re.M)
            known = set(entries)
            require(known and len(entries) == len(known), f"invalid coverage table {title}")
            actual = covered & ufhi
            missing = sorted(known - actual)
            unexpected = sorted(actual - known)
            allowed = {"弹体": ["Bullet_KT_LMG"], "OrbitalWarheadDef": ["UFHICHE_HeavyHE"]}
            require(missing == allowed.get(title, []) and not unexpected,
                    f"coverage drift {title}: missing={missing} extra={unexpected}")
            report[title] = dict(documented=len(known), linked=len(actual), unlinked=missing)
        return dict(coverage=report, unused=unused, projectiles=len(projectiles), activeShots=len(active),
                    nonActiveShots=sorted(all_shots - active), toolCapacities=len(tools))

    def generate(self):
        self.build()
        audit = self.validate()
        return {
            "schema": 1, "game": "1.7", "packages": sorted(self.active), "workshop": PACKS,
            "productXml": self.product,
            "folders": self.locations, "inputNodes": self.input_count, "patchFiles": self.patch_count,
            "dependencyEdits": self.edits, "disabledPatchBranches": self.patch_notes,
            "fields": {
                "pack": "实例 Def 所属包。前置提供的独立能力归授予方，原始路径见 source",
                "ownerPack": "载体所属包，省略载体时与 pack 相同",
                "fixture": "direct 基本模式候选，capacity 需按容量选择，apparelTools 需穿戴工具，special 需专项，disabled 未启用",
                "defType": "defName 所在 DefDatabase 类型",
                "ownerType": "owner 的 DefDatabase 类型。空 owner 表示直接实例化或没有授予者",
                "mode": "verb、alt、tool、cast 槽位从 1 开始，首个 cast 省略 1，副容量带容量名",
                "family": "同一切换组、Verb、近战容量或特殊机制",
                "source": "工坊 ID、官方 Data 子目录或 mod 起算的 XML 相对路径",
                "status": "active 可选择的入口，optional 缺条件，inactive 未找到授予来源",
                "expected.grantEvidence": "历史套件落图授予记录，按 PawnKindDef 和 AbilityDef 计数，同一能力的各槽共用。发射待验",
                "expected": "静态 XML 期望，ammo 与 genericAmmo 分别代表 CE 两种设置",
            },
            "counts": dict(total=len(self.rows), status=Counter(r["status"] for r in self.rows),
                           pack=Counter(r["pack"] for r in self.rows), kind=Counter(r["kind"] for r in self.rows),
                           fixture=Counter(r["fixture"] for r in self.rows)),
            "audit": audit, "rows": self.rows,
        }


def markdown(data):
    rows = data["rows"]
    audit = data["audit"]
    lines = [
        "# 联合系列武器矩阵 · RimWorld 1.7",
        "",
        "由 `catalog.py` 根据本机 17 项组合的安装目录生成。`catalog.json` 的 `rows` 是完整入口，"
        "这里按载体和机制汇总。包名、加载目录、XML 来源、父链与条件均可在 JSON 中回查。",
        "",
        "## 生成和选择",
        "",
        "在仓库根执行。默认重新生成 JSON 和本页。`--check` 只读比较整份产物，"
        "遇到重复 ID、未覆盖的入口、对账差异或产物过期时返回非零。`--workshop` 可指定 Steam 的 294100 目录。",
        "",
        "```sh",
        "python3 -B qa/weapons/catalog.py",
        "python3 -B qa/weapons/catalog.py --check",
        "python3 -B qa/weapons/catalog.py --pack ufpc --kind ranged --ids",
        "python3 -B qa/weapons/catalog.py --owner-pack ufpc --fixture direct --batch-size 12",
        "python3 -B qa/weapons/catalog.py --def-name KT_TurretGun_Tachyon_Lances",
        "python3 -B qa/weapons/catalog.py --family UFC_GrenadeLauncher_hediff --batch-size 5",
        "python3 -B qa/weapons/catalog.py --status optional --status inactive --ids",
        "```",
        "",
        "选择参数只向标准输出写入结果。默认选择 active。相同字段重复取并集，不同字段取交集。"
        "`--ids` 每行一个稳定 ID，`--batch-size N` 每行一个最多 N 条的 JSON 批次，"
        "其他筛选输出一个含 rows 的对象。`--status all` 包含全部状态。空选择返回非零。",
        "",
        "## 入口统计",
        "",
        "| 入口包 | ranged | melee | mech | turret | gear | ability | strike | active | optional | inactive | 总数 |",
        "|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|",
    ]
    for pack in (*PACKS, "合计"):
        subset = [r for r in rows if pack == "合计" or r["pack"] == pack]
        counts = Counter(r[k] for r in subset for k in ("status", "kind"))
        keys = (*KINDS, *STATUSES)
        lines.append("| " + " | ".join([pack, *(str(counts[k]) for k in keys), str(len(subset))]) + " |")
    lines += [
        "",
        "每行对应一个 Def、载体和动作槽。炮塔按炮枪和建筑配对，机体按 PawnKind 区分，"
        "装备、植入和模块沿实际授予关系展开。人类通用持枪者只记标签匹配。"
        "切换组的各形态使用各自 Def。同一架次的不同火力槽按 cast、cast2 等分别观察，可由一次施放触发。",
        "",
        f"active 表示可选择的入口。按探针绑定方式，{data['counts']['fixture']['direct']} 行为 direct 基本模式候选，"
        f"{data['counts']['fixture']['capacity']} 行需按容量选择，"
        f"{data['counts']['fixture']['apparelTools']} 行需从穿戴物取近战工具，"
        f"{data['counts']['fixture']['special']} 行需专项。执行器还需要支持对应模式和场景。飞越副槽、"
        "手动瞄准、特斯拉、近防、返射、地雷、轨道和跨图等要核实实际触发条件。"
        "弹仓按本地补丁写入值列出，未模拟 CE 运行时自动适配、模组数值设置、实际施放和命中。",
        "",
        "## 对账",
        "",
        "枚举 XML、继承和补丁后，按 Def 名集合与 `docs/coverage.md` 的本体分表双向比较。"
        "关联计数包含条件和闲置入口。扩展单独从 XML 枚举。",
        "",
        "| 本体分表 | 关联 / 文档 | 无入口引用 |",
        "|---|---:|---|",
    ]
    for section, item in audit["coverage"].items():
        lines.append(f"| {section} | {item['linked']} / {item['documented']} | {', '.join(item['unlinked']) or '—'} |")
    lines += [
        "",
        f"三包共有 {audit['projectiles']} 个弹体，沿 active 入口和子弹链可达 {audit['activeShots']} 个。"
        "弹体、弹头、落体和被动损毁爆炸仅作为效果记账。LMG 和 HMG 都发 `Bullet_KT_HMG`。"
        "`UFHICHE_HeavyHE` 及其专用落体没有 Strike 引用。"
        "`KT_Melee_AOE_III`、`UFC_Melee_SA_AOE` 没有工具使用。",
        "",
        "## 步行机技能授予与发射范围",
        "",
        f"RimWorld 1.7.5041 rev1065，套件 [`{WALKER_SUITE}`](../runs/{WALKER_SUITE}/review.md#L82)。"
        "基线加载 UFHI、CE 及其前置、官方内容和探针，补丁侧另加 rimdev.ufhi.ce17。"
        "这次授予核验覆盖本体组合。日志链接依赖本机 qa/runs/。",
        "",
        "三种 PawnKind 各自同时获得 `KT_FlyOver_AX_Attack` 和 `KT_doommissile`。"
        "四份日志均为每种每技能 `kind=1 direct=1 granted=1`，合计 3 × 2 × 4 = 24/24。"
        "[ArmsProbe.Walkers](../ArmsProbe.cs#L109) 落图后检查种类声明、直接技能、可读技能和归属。"
        "两段 abilities 都提供有效授予。",
        "",
        "| PawnKindDef | map 基线 | map 补丁 | map-off 基线 | map-off 补丁 |",
        "|---|---|---|---|---|",
        "| `KT_Main_battlewalker` | 34832 / 34847 | 39056 / 39071 | 34462 / 34477 | 38883 / 38898 |",
        "| `KT_Main_battlewalker_PawnKind_main_autogun` | 34862 / 34877 | 39086 / 39101 | 34492 / 34507 | 38913 / 38928 |",
        "| `KT_Main_battlewalker_PawnKind_main_gatling` | 34892 / 34907 | 39116 / 39131 | 34522 / 34537 | 38943 / 38958 |",
        "",
        "表内为各目录 baseline.log 与 patched.log 的行号，依次为 AX / 末日导弹。map 开实物弹，map-off 关闭。"
        "AX 每次授予共用两个火力槽，`cast` 对应 GroundStrafing 的 `KT_Bullet_FlyOver_AX`，"
        "`cast2` 对应 SectorSurveillance 的 `KT_Bullet_FlyOver_AX_rocket`。"
        "六个 AX 槽和三条末日导弹入口均为 active。施放、各槽实际发射、命中和 AI 使用仍待验证。"
        "轻型植入、5000KG 和派系呼叫器分别单列。",
        "",
        "## 条件与闲置入口",
        "",
        "- `KT_MoeLotl_Gatling` 需要 `fxz.moelotlzombie.update`，`UFC_Mugirl_Charge` 需要 "
        "`HAR.MugirlRace`。Ratkin 选装种类共用现有枪械。Odyssey 和 Anomaly 在组合中启用。",
        "- 唯一 inactive 为 `KT_AGT_AP`。有能力和弹体定义，未找到授予入口。"
        "`KT_AG_TANK` 授予的是 Biotech 的 `SmokepopMech`。",
        "- Galo、猫娘挂炮和恐吓各有派系复用入口。pack 按实例 Def 归本体，ownerPack 按载体归派系。无人机站、派系空投见 deployments。"
        "`KT_TurretGun_Tachyon_Lances` 以扫射路径、目标销毁后附火为重点。",
        "- 龙骑兵按模块物品 → 穿戴件 → Exosuit.CompModuleWeapon.Weapon 追踪五件右臂，"
        "另列 PE-2 核心工具与肩炮。DMS 在 1.7 加载 1.6/CE 两处父工具替换。"
        "能源剑的 WG_HeavySweep 来自 Exosuit。25MMAC 有横扫组件，实际容量由工具决定。"
        "机械臂背包没有独立武器授予。",
        "",
        "## 取证范围",
        "",
        f"17 个包按 About 和 LoadFolders 确定候选。三包原始 Def 节点数为 {dict(data['inputNodes'])}。"
        f"处理本地 {data['patchFiles']} 份 Patch 的两种 genericAmmo 分支和可选定义开关。"
        "核对上游 FindMod 条件及 CE 近战、手雷父项和 DMS 工具替换。"
        "字段未给值时保留缺省。补丁归属为直接 XML 写入。",
        "",
        "程序集复核点包括 `Verse.Tool.Maneuvers`、`Verse.VerbTracker`、"
        "`Verse.DirectXmlToObject` 与 `Exosuit.CompModuleWeapon.Weapon`。脚本复跑读取本地 XML 和覆盖表。",
        "",
        "## 形态与载体索引",
        "",
        "| 切换 Hediff | 形态 |",
        "|---|---|",
    ]
    groups = {e["switchGroup"]: e["forms"] for e in (r["expected"] for r in rows) if "switchGroup" in e}
    for name, forms in sorted(groups.items()):
        lines.append(f"| {name} | {'、'.join(forms)} |")
    lines += ["", "| 包 | 实例 Def | 载体 | 模式 | 状态 |", "|---|---|---|---|---|"]
    index = defaultdict(list)
    for row in rows:
        index[row["pack"], row["defName"], row["owner"], row["status"]].append(row["mode"])
    for (pack, name, owner, status), modes in sorted(index.items()):
        lines.append(f"| {pack} | `{name}` | {owner or '—'} | {', '.join(modes)} | {status} |")
    return "\n".join(lines) + "\n"


def render(data):
    return json.dumps(data, ensure_ascii=False, indent=2) + "\n"


def outputs(data):
    return {"catalog.json": render(data), "catalog.md": markdown(data)}


def check(data, folder=HERE):
    for name, content in outputs(data).items():
        path = folder / name
        require(path.is_file() and path.read_bytes() == content.encode(),
                f"stale {name}, regenerate with qa/weapons/catalog.py")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--workshop", type=Path, default=WORKSHOP)
    parser.add_argument("--check", action="store_true", help="compare generated files in memory")
    output = parser.add_mutually_exclusive_group()
    output.add_argument("--ids", action="store_true")
    output.add_argument("--batch-size", type=int)
    filters = {"pack": PACKS, "owner-pack": PACKS, "kind": KINDS,
               "fixture": ("direct", "capacity", "apparelTools", "special", "disabled"),
               "status": (*STATUSES, "all"), "id": None, "def-name": None, "owner": None, "mode": None,
               "family": None}
    for field, choices in filters.items():
        parser.add_argument("--" + field, action="append", choices=choices)
    args = parser.parse_args()
    if args.batch_size is not None and args.batch_size < 1:
        parser.error("batch size must be positive")
    selected = {}
    for field in filters:
        options = getattr(args, field.replace("-", "_"))
        if options:
            key = {"def-name": "defName", "owner-pack": "ownerPack"}.get(field, field)
            selected[key] = options
    data = Catalog(args.workshop.expanduser()).generate()
    if args.ids or args.batch_size or selected:
        if args.check:
            parser.error("--check requires the complete catalog")
        selected.setdefault("status", ["all"] if "disabled" in selected.get("fixture", []) else ["active"])
        if "all" in selected["status"]:
            del selected["status"]
        rows = [r for r in data["rows"] if all(r[k] in options for k, options in selected.items())]
        if not rows:
            parser.error("no matching rows")
        if args.ids:
            for row in rows:
                print(row["id"])
        elif args.batch_size:
            for i in range(0, len(rows), args.batch_size):
                print(json.dumps({"rows": rows[i:i + args.batch_size]}, ensure_ascii=False))
        else:
            sys.stdout.write(render({"rows": rows}))
        return
    if args.check:
        try:
            check(data)
        except ValueError as error:
            parser.error(str(error))
    else:
        for name, content in outputs(data).items():
            (HERE / name).write_text(content, encoding="utf-8")
    print(json.dumps(data["counts"], ensure_ascii=False))


if __name__ == "__main__":
    main()
