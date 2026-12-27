"""Offline audit of the current UFHI, CE and package. Writes Markdown to stdout."""
from collections import Counter, defaultdict
from copy import deepcopy
from hashlib import sha256
from itertools import product
from pathlib import Path
import re
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
sys.dont_write_bytecode = True
sys.path.insert(0, str(ROOT / "tools"))
from check_package_xml import AMMO_SET, CE, MOD, MOE, UFHI as UPSTREAM, Composition, definitions, require

CE_SRC = ROOT / "upstream/CE-source/Source/CombatExtended"
CONNECTED, NATIVE, OPTIONAL, OUTSIDE, GAP = STATES = ("接入", "原生", "可选", "外围", "未处理")
SUPPORT = "支援、弹药与其他战斗关联物"
DEFLECTORS = {"KT_ATFieldGenerator", "DeflectorShieldController"}
OVERLOADER = "KT_Bullet_shield_overloader"
PLASMA_PARENTS = {"Bullet_KT_Plasma_Pistol": 2, "Bullet_KT_Plasmagun": 2, "Bullet_KTPLASMACANNON": 4}
BARRIERS = {
    "KT_Backpack_Hediff", "KT_battlewalker_Hediff", "KT_AG_TANK_Hediff",
    "KT_BCG_Hediff", "KT_Galo_Hediff", "KT_drone_Hediff",
}
PACKS = {"TurbojetBackpack", "TurbojetBackpack_Armed", "TurbojetBackpack_kindseal"}
OTHER_FILES = {
    "KT_Beautifulshit.xml", "KT_Holographic.xml", "KT_Power.xml",
    "KT_Production.xml", "KT_ResearchCasket.xml", "KT_Book.xml",
}
TAGS = {
    "DamageDef", "HediffDef", "PawnKindDef", "AbilityDef", "ToolCapacityDef",
    "ManeuverDef", "WorldObjectDef", "ApparelLayerDef", "StatDef",
    "UFHICHEOrbitalSupportLibrary.OrbitalStrikeDef",
    "UFHICHEOrbitalSupportLibrary.OrbitalWarheadDef",
}


def read_defs():
    folders = ET.parse(UPSTREAM.parent / "LoadFolders.xml").findall("v1.7/li")
    require({x.text: x.get("IfModActive") for x in folders} ==
            {"1.7": None, "/": None, "1.7/Odyssey": "Ludeon.RimWorld.Odyssey"}, "review load folders")
    require(not list((UPSTREAM.parent / "Defs").rglob("*.xml")), "review unversioned Defs")
    files = sorted([*UPSTREAM.glob("Defs/**/*.xml"), *UPSTREAM.glob("Odyssey/Defs/**/*.xml")])
    sources = {}
    named = {}
    for path in files:
        document = ET.parse(path).getroot()
        require(document.tag == "Defs", path)
        for node in document:
            sources[node] = path.relative_to(UPSTREAM)
            if node.get("Abstract", "").lower() != "true":
                key = node.tag, node.findtext("defName")
                require(key[1] and key not in named, (path, key))
                named[key] = node
    return files, sources, named


def group(node, path):
    if node.tag in TAGS:
        return node.tag.split(".")[-1]
    if node.tag != "ThingDef":
        return None
    name = node.findtext("defName")
    parent = node.get("ParentName")
    if parent == "MoteBase" or path.name in OTHER_FILES or name in {"KTNutrientPaste", "KT_steel", "KT_cloth"}:
        return None
    if node.find("projectile") is not None:
        return "弹体"
    if node.find("apparel") is not None:
        return "服装与装备"
    if node.find("race") is not None:
        return "机械体"
    if node.find("building/turretGunDef") is not None:
        return "炮塔建筑"
    if node.find("verbs") is not None:
        if parent == "KT_Mecha_WeaponBase" or "ThingDefs_Races" in path.parts:
            return "机械体武器"
        if parent in {"BaseWeaponTurret", "BaseArtilleryWeapon"}:
            return "炮塔与背包武器"
        return "手持远程"
    if node.find("tools") is not None:
        return "近战"
    if "KT_Shields" in path.parts:
        return "护盾建筑"
    if parent in {"SkyfallerBase", "UFHICHE_ShellBase", "KT_Express_box_Impassable", "PawnFlyerBase"}:
        return "空降与移动"
    return "支援、弹药与其他战斗关联物"


# Historical ledger only. Freeze the old decisions independently of current patches.
OLD_FEEDS = set("""
KT100MMCANNON KT20MMACTurret KT57MMCANNON KTEMPMORTAR KTGRANTAUTOCANNON
KTMACHINEGUN KTMACHINEGUN_Missile KTMGX94D KTROCKETTurret KTSHOTGUN KT_Bunker
KT_FirefigherTurret KT_LARGEAUTOCANNON KT_LARGEAUTOCANNON_origin KT_Sniper_turret
""".split())
OLD_GUNS = {"Gun_" + n for n in OLD_FEEDS - {"KT20MMACTurret", "KTROCKETTurret", "KT_FirefigherTurret"}}
OLD_GUNS.update({"Gun_20MMAC", "Gun_KTROCKET", "Gun_KT_Firefigher", "KT_JETPACK_TURRET_GUN",
                 "KT_TurretGun_Tachyon_Lances"})
OLD_PARTIAL = {
    "弹体": set("""
        Bullet_KT_LMG Bullet_TripletTurbolasers Bullet_TripletTurbolasers_II KTLM_BULLET_Splinter
        KT_Bullet_Main_battlewalker_war_tramples KT_Bullet_TripletTurbolasers_EMP_bulletLaunches
        KT_Bullet_shield_overloader Proj_plasmabullet Projectile_InterceptorMissile
    """.split()),
    "OrbitalWarheadDef": {"UFHICHE_Area_gas_bullet", "UFHICHE_OrbitalBombardment",
                          "UFHICHE_OrbitalMissile", "UFHICHE_OrbitalMissile_Psychickiller"},
    "机械体武器": {"KT_Main_battlewalker_war_tramples"},
}
OLD_EXPLICIT = {
    "DamageDef": {"FreeElectronLaserFlame"}, "HediffDef": BARRIERS, SUPPORT: {"FreeElectronOrbitalLaserBeam"},
    "护盾建筑": DEFLECTORS, "炮塔建筑": OLD_FEEDS, "炮塔与背包武器": OLD_GUNS,
}
OLD_DIGEST = "9b2871b9d80895494569142956ed4fe58f5046aa17069f266b993df9d711a61d"


def previous(g, n):
    if g == "PawnKindDef":
        return "待核查" if n in {"KT_Drone_GALO", "KT_Drone_Ghost"} else "CE自动"
    if g == "护盾建筑" and n in {"KTShieldGeneratorBullets", "KTShieldGeneratorMortar"}:
        return "CE自动"
    if g in OLD_PARTIAL:
        return "待核查" if n in OLD_PARTIAL[g] else "显式"
    if g in {"服装与装备", "手持远程", "近战", "机械体", "ManeuverDef"} or n in OLD_EXPLICIT.get(g, ()):
        return "显式"
    return "待核查"


def compose(sources):
    extras = list(definitions(MOD / "Defs"))
    ammo = {x.findtext("defName") for x in definitions(CE / "Defs/Ammo")
            if x.get("Class") == "CombatExtended.AmmoDef"}
    patches = {p.relative_to(MOD / "Patches").as_posix(): ET.parse(p).getroot()
               for p in sorted((MOD / "Patches").rglob("*.xml"))}
    snapshots = {}
    counts = []
    for dlc, moe, others, generic in product((False, True), repeat=4):
        enabled = {"Ludeon.RimWorld.Odyssey": dlc, MOE: moe}
        nodes = extras + [x for x, path in sources.items() if dlc or "Odyssey" not in path.parts]
        inactive = {(x.tag, name(x)) for x in nodes if x.get("MayRequire") and
                    not all(enabled.get(dep, others) for dep in x.get("MayRequire").split(","))}
        active = (deepcopy(x) for x in nodes if (x.tag, name(x)) not in inactive)
        merged = Composition(active, generic, inactive)
        for file, patch in patches.items():
            require(patch.tag == "Patch" and len(patch), file)
            for op in patch:
                merged.apply(op, file)
        count = merged.ammo(ammo)
        errors = merged.shoulder()
        require(not errors, errors)
        check_overloader(merged)
        counts.append(count)
        if dlc and moe and others:
            snapshots[generic] = merged
    return snapshots[False], snapshots[True], counts


def check_overloader(merged):
    child = merged.defs["ThingDef", "defName", OVERLOADER]
    ext = "modExtensions/li[@Class='SRA.MultiExplosiveExtension']"
    payloads = child.findall(ext)
    props = child.find("projectile")
    require(not merged.writes.get(("ThingDef", OVERLOADER)) and props.get("Class") is None and
            child.findtext("thingClass") == "SRA.Projectile_MultiExplosive" and
            len(payloads) == 1 and len(payloads[0]) == 0 and
            [props.findtext(k) for k in ("damageDef", "damageAmountBase", "explosionRadius", "flyOverhead")]
            == ["EMP", "640", "1", "false"], OVERLOADER)
    for parent, count in PLASMA_PARENTS.items():
        shot = merged.defs["ThingDef", "defName", parent]
        launch, = shot.findall(ext + "/bulletLaunches/li")
        primary, emp = shot.findall(ext + "/multiexplosions/li")
        require(shot.find("projectile").get("Class") == "UFHICE.NativeArms.NativeShot" and
                primary.findtext("damageDef") == "KTBLUEBomb" and emp.findtext("damageDef") == "EMP" and
                emp.findtext("damageAmount") == "50" and emp.findtext("onlyAntiHostile") == "true" and
                [launch.findtext(k) for k in ("projectileDef", "bulletCount", "distanceRange/min", "distanceRange/max")]
                == [OVERLOADER, str(count), "1", "1"], parent)
    for host, expected in {
        "KT_Main_battlewalker": ("true", "false", "6400", "900"),
        "KTShieldGeneratorBullets": ("true", "false", "-1", "0"),
        "KTShieldGeneratorMortar": ("false", "true", "-1", "0"),
    }.items():
        interceptor, = merged.defs["ThingDef", "defName", host].findall(
            "comps/li[@Class='CompProperties_ProjectileInterceptor']")
        require((interceptor.findtext("interceptGroundProjectiles", "false"),
                 interceptor.findtext("interceptAirProjectiles", "false"),
                 interceptor.findtext("hitPoints", "-1"),
                 interceptor.findtext("disarmedByEmpForTicks", "0")) == expected, host)


def name(node):
    return node.findtext("defName") or node.get("Name")


def values(node, path):
    return [x.text.strip() for x in node.findall(path) if x.text and x.text.strip()]


def join(items):
    return "、".join(dict.fromkeys(items))


def classes(node):
    return [x.get("Class") or x.findtext("compClass", "") for x in node.findall("comps/li")]


def short(kind):
    return kind.split(".")[-1].replace("CompProperties_", "")


def pair(node, prefix):
    a, b = (node.findtext(prefix + suffix) for suffix in ("Sharp", "Blunt"))
    require((a is None) == (b is None), ET.tostring(node, encoding="unicode")[:160])
    return f"{a}/{b}" if a is not None else ""


def read_il(dll):
    return subprocess.check_output(["ilspycmd", "--disable-updatecheck", "-il", str(dll)], text=True)


# Check instructions inside the shipped method, not source comments or strings containing its name.
METHODS = {
    "UFHI.Arms": {
        "Splinter::Prefix": ("IsSplinter",),
        "Danger::Impact": ("Notify_BulletAt",),
        "JetImpact::Transpiler": ("LoadsField", "Is"),
        "BackpackScan::Collect": ("Airborne", "HostileLauncher", "Remove"),
        "BackpackScan::Hostile": ("HostileLauncher", "get_Faction"),
        "BackpackScan::Fire": ("Airborne", "Hostile", "FireAt"),
        "Magazine::Prefix": ("For", "TryPrepareShot"),
        "Magazine::Postfix": ("Notify_ShotFired",),
        "BeforeWarmup::Postfix": ("TryStartCastChecks",),
        "SraArmor::Apply": ("Round", "IsShipShell", "IsOrbitalBomb", "GetAfterArmorDamage"),
        "Danger::Report": ("IsSplinter", "Notify_DangerRadiusAt"),
        "Settings::ScaleTracker": ("ScalePenetration",),
        "BackpackTracking::Target": ("Airborne", "Hostile"),
        "BackpackTracking::Intercept": ("Airborne", "Hostile", "InterceptProjectile"),
    },
    "UFHICE.NativeArms": {
        "StartCast::Postfix": ("For", "Busy", "CanReloadOrSwitch", "TryStartCastChecks", "Reload"),
        "Feed::CanReloadOrSwitch": ("TryFindViableWeapon",),
        "Feed::Reload": ("Busy", "TryStartReload"),
        "Fire::Prefix": ("For", "TryPrepareShot"), "Fire::Postfix": ("Notify_ShotFired",),
        "GuidedArmor::Resolve": ("GetAfterArmorDamage",), "Danger::Report": ("Owns", "Notify_BulletAt"),
    },
    "UFHI.Turrets": {
        "SpecialArmor::Resolve": ("GetAfterArmorDamage",),
        "NativeImpacts::BulletImpact": ("Notify_BulletAt",),
        "TurretSettings::Sync": ("Remember", "TryGetValue"),
        "NativeShot::Fired": ("Notify_ShotFired", "Invoke"),
        "NativeShot::BeforeCastShot": ("Feed", "Invoke", "TryPrepareShot"),
        "NativeImpacts::ApplyBlast": ("IsTurretExplosion", "Notify_DangerRadiusAt"),
        "LaserAds::Candidate": ("get_Faction", "ResetTarget", "HostileTo"),
        "LaserAds::Intercept": ("InterceptProjectile",),
        "SpecialArmor::UseCE": ("For", "IsLance"),
        "TurretSettings::Remember": ("RememberStages",),
    },
    "UFHI.Gear": {
        "Verb_MeleeAreaCE::ApplyMeleeDamageToTarget": ("DamageInfosToApply", "ApplyHit"),
        "JetToolDamage::Prefix": ("get_ArmorPenetrationSharp", "get_ArmorPenetrationBlunt", "ApplyHit"),
        "ShieldParry::Prefix": ("get_Def", "get_Weapon"),
    },
    "UFHI.Shields": {
        "DeflectorBridge`5::Register": ("RegisterCheckForCollisionBetweenCallback", "RegisterImpactSomethingCallback"),
        "DeflectorBridge`5::ResolveHit": ("TryShieldDamage", "BeginHit", "Redirect", "Absorb"),
        "DeflectorBridge`5::TryShieldDamage": ("get_AllComps", "get_PropsCE", "GetDamageAmount"),
        "ExplosionBridge::BeforeStart": ("AllowsAreaCheck", "TryAdd", "Release", "Suppress", "Destroy"),
        "FragmentBurst::Defer": ("BlastType", "AllowsAreaCheck", "Eligible", "Throw"),
        "FragmentBurst::Release": ("Throw",),
        "ReturnFlight::ReturnedBy": ("TryGetValue", "get_Faction"),
        "ReturnFlight::Redirect": ("set_ExactPosition", "get_Faction"),
        "ReturnFlight::ExposeReturn": ("Look", "For"),
        "Startup::AllowTurbojet": ("BypassesPersonalShield",), "Startup::AllowBarrier": ("BypassesPersonalShield",),
    },
}


def check_return_link(stem, methods):
    if stem == "UFHI.Shields":
        query = methods["ReturnFlight::ReturnedBy"]
        require(re.search(r"public .*static\s+bool ReturnedBy \(\s+class \[CombatExtended\]CombatExtended\."
                          r"ProjectileCE shot,\s+class \['Assembly-CSharp'\]RimWorld.Faction observer", query),
                "review return query signature")
        for method in ("ReturnedBy", "Redirect", "ExposeReturn"):
            require("ReturnFlight::reflectorFactionId" in methods["ReturnFlight::" + method], method)
        require(not re.search(r"stfld .*ProjectileCE::(launcher|savedLauncherFaction|equipment|equipmentDef)\b",
                              methods["ReturnFlight::Redirect"]), "review return ownership")
        return
    consumers = {"UFHI.Arms": ("BackpackScan", ("Collect", "Hostile")),
                 "UFHI.Turrets": ("LaserAds", ("Candidate",))}
    if stem not in consumers:
        return
    cls, checks = consumers[stem]
    init = methods[cls + "::.cctor"]
    delegate = "System.Func`3<class [CombatExtended]CombatExtended.ProjectileCE, class ['Assembly-CSharp']RimWorld.Faction, bool>"
    require(all(token in init for token in ('ldstr "UFHI.Shields.ReturnFlight"', 'ldstr "ReturnedBy"',
                                            '::GetTypeInAnyAssembly(', '::GetMethod(', '::CreateDelegate<',
                                            delegate + " " + stem + "." + cls + "::ReturnedBy")), stem)
    for method in checks:
        body = methods[cls + "::" + method]
        require(cls + "::ReturnedBy" in body and delegate + "::Invoke(" in body, (stem, method))


def dll_snapshot():
    return {dll: sha256(dll.read_bytes()).hexdigest() for dll in sorted((MOD / "Assemblies").glob("*.dll"))}


def check_code():
    snapshot = dll_snapshot()
    require({dll.stem for dll in snapshot} == METHODS.keys(), "review package modules")
    # Reuse the independent Verse/SRA/UFHI shield IL checks, including the
    # distinction between the interceptor's EMP branch and an SRA explosion.
    subprocess.run([sys.executable, "-B", ROOT / "tools/check_lasers.py", "--il"],
                   cwd=ROOT, stdout=subprocess.DEVNULL, check=True)
    bases = {prop: "ProjectilePropertiesCE" for prop in PROPS}
    bases.update({"UFHICE.NativeArms.Magazine": "CompProperties_AmmoUser",
                  "UFHI.Gear.Verb_MeleeAreaCE": "Verb_MeleeAttackCE"})
    for stem, checks in METHODS.items():
        dll = MOD / "Assemblies" / (stem + ".dll")
        il = read_il(dll)
        for cls, base in bases.items():
            if cls.startswith(stem + "."):
                require(re.search(r"\.class [^\n]* " + re.escape(cls) +
                                  r"\s+extends \[CombatExtended\]CombatExtended\." + base + r"\b", il), cls)
        methods = {method: body for body, method in
                   re.findall(r"\.method\s+([\s\S]*?)// end of method (\S+)", il)}
        for method, calls in checks.items():
            body = methods[method]
            targets = set(re.findall(r"IL_\w+: call(?:virt)? .*?::(\w+)", body))
            require(set(calls) <= targets, (dll, method, set(calls) - targets))
        check_return_link(stem, methods)
    require(snapshot == dll_snapshot(), "module DLLs changed during coverage audit")
    for path, tokens in {
        "Compatibility/GunAutoPatcher.cs": ('thingDef.weaponTags?.Contains("Patched")',
                                             'tc != typeof(Bullet) && tc != typeof(Projectile_Explosive)'),
        "Compatibility/ApparelAutoPatcher.cs": ("!x.statBases.Any(x => x.stat == CE_StatDefOf.WornBulk)",),
        "Compatibility/RaceAutoPatchers/RaceAutoPatcher.cs": ("x.race.Animal &&",),
        "CombatExtended/Defs/AmmoSetDef.cs": ("bool isMortarAmmoSet = false",),
        "CombatExtended/AmmoUtility.cs": ("ammoSet != null && ammoSet.isMortarAmmoSet",),
        "Compatibility/PawnKindAutoPatcher.cs": ("!i.RaceProps.Animal", "t is CompProperties_Inventory",
                                                  "thin.modExtensions.Add(new LoadoutPropertiesExtension"),
        "CombatExtended/ModSettings/Settings.cs": ("enablePawnKindAutopatcher = true",
                                                   "enableWeaponAutopatcher = false", "enableApparelAutopatcher = false"),
        "CombatExtended/Projectiles/ProjectileCE.cs": ("!CheckIntercept(list[i]", "!interceptorComp.Props.interceptAirProjectiles",
                                                        "!interceptorComp.Props.interceptGroundProjectiles"),
        "CombatExtended/CollisionVertical.cs": ("collisionHeight = thing.def.fillPercent",),
        "Harmony/Harmony_CompExplosive.cs": ("nameof(CompExplosive.Detonate)", "nameof(GenExplosionCE.DoExplosion)"),
        "Harmony/Harmony_CompAbilityEffect_LaunchProjectile.cs": ("projectileClass.IsSubclassOf(typeof(ProjectileCE))",
                                                                  "projectileDef.projectile is ProjectilePropertiesCE"),
    }.items():
        code = re.sub(r"//[^\n]*|/\*.*?\*/", "", (CE_SRC / path).read_text(), flags=re.S)
        require(all(t in code for t in tokens), path)
    core = CE / "Patches/Core"
    pawn = ET.parse(core / "ThingDefs_Races/Races_Animal_Base.xml")
    require(any(op.findtext("xpath") == 'Defs/ThingDef[@Name="BasePawn"]/comps' and
                op.find("value/li[@Class='CombatExtended.CompProperties_Inventory']") is not None
                for op in pawn.iter()), "BasePawn inventory")
    bomb = ET.parse(core / "DamageDefs/Damages_LocalInjury.xml")
    require(any(op.findtext("xpath") == 'Defs/DamageDef[defName="Bomb"]/armorCategory' and
                op.findtext("value/armorCategory") == "Blunt" for op in bomb.iter()), "Bomb category")
    return join(f"`{dll.name}` {digest[:12]}" for dll, digest in snapshot.items())


# Only typed fields that launch, grant, equip or consume the target are edges.
SHOTS = {
    "verbs/li/defaultProjectile": "主", "verbProperties/defaultProjectile": "技能",
    "verbs/li/alternativeProjectiles/li/projectile": "替代",
    "modExtensions/li/projectile": "同轴", "modExtensions/li/projectileDef": "跨图",
    "modExtensions/li/bulletLaunches/li/projectileDef": "子弹",
    "comps/li/projectileDef": "组件", "comps/li/interceptorProjectileDef": "近防",
    "projectileDef": "弹头",
}
HITS = {
    "projectile/damageDef": "主", "modExtensions/li/multiexplosions/li/damageDef": "段",
    "modExtensions/li/MultiExplosive_Beams/li/damageDef": "束段", "verbs/li/beamDamageDef": "束",
    "projectile/extraDamages/li/def": "附", "verb/meleeDamageDef": "动作",
    "tools/li/extraMeleeDamages/li/def": "工具附", "damageDef": "直接",
    "skyfaller/explosionDamage": "落地", "comps/li/damageDef": "组件",
}
GRANTS = {"comps/li/abilityDef": "穿戴", "comps/li/abilityDefs/li": "植入", "abilities/li": "种类"}
EFFECTS = {
    "additionalHediffs/li/hediff": "附加", "startingHediffs/li/def": "初始", "comps/li/hediff": "装备",
    "addsHediff": "手术", "comps/li/boundHediffDef": "绑定", "comps/li/resurrectionHediffDef": "复活",
    "comps/li/deathCountdownHediffDef": "倒计时",
}
MOUNTS = {"building/turretGunDef": "塔", "comps/li/turretDef": "挂载", "comps/li/linkedWeapons/li": "切换"}
SPAWNS = {
    "projectile/preExplosionSpawnSingleThingDef": "爆前",
    "modExtensions/li/multiexplosions/li/preExplosionSpawnSingleThingDef": "段前",
    "modExtensions/li/multiexplosions/li/postExplosionSpawnThingDef": "段后",
    "comps/li/payloadThingDef": "载荷", "comps/li/worldObjectDef": "世界",
    "comps/li/skyfallerDef": "舰炮", "comps/li/flyOverDef": "召唤",
    "comps/li/beamThingDef": "光束", "comps/li/lavaThingDef": "熔融",
    "skyfallerDef": "落体", "skyfaller/spawnThing": "投送",
    "options/li/optionEffects/li/effects/li/skyfaller": "事件",
}
PROPS = {"UFHICE.NativeArms.NativeShot": "NativeArms", "UFHI.Arms.NativeRound": "Arms",
         "UFHI.Turrets.TurretProjectileProperties": "Turrets"}


def edges(node, fields):
    return [(role, target) for path, role in fields.items() for target in values(node, path)]


def incoming(nodes, fields):
    result = defaultdict(list)
    for node in nodes:
        for role, target in edges(node, fields):
            result[target].append(f"{role}·{name(node)}")
    return result


def outgoing(node, fields):
    return join(f"{role}→{target}" for role, target in edges(node, fields))


def stages(node):
    return node.findall("modExtensions/li/multiexplosions/li") + node.findall("modExtensions/li/MultiExplosive_Beams/li")


def tool_detail(tools):
    descriptions = []
    for tool in tools:
        ap = pair(tool, "armorPenetration")
        require(tool.get("Class") == "CombatExtended.ToolCE" and ap, ET.tostring(tool)[:150])
        descriptions.append("+".join(values(tool, "capacities/li")) + " " + ap)
    return "ToolCE " + "，".join(descriptions) if descriptions else ""


class Audit:
    def __init__(self, merged, generic, sources, named):
        self.xml = merged
        self.generic = generic
        self.sources = {}
        self.groups = defaultdict(dict)
        for key, original in named.items():
            node = merged.defs[key[0], "defName", key[1]]
            path = sources[original]
            self.sources[node] = path
            g = group(original, path)
            if g:
                require(key[1] not in self.groups[g], key)
                self.groups[g][key[1]] = node
        self.nodes = list(self.sources)
        self.things = {name(x): x for x in self.nodes if x.tag == "ThingDef"}
        self.shots = incoming(self.nodes, SHOTS)
        self.hits = incoming(self.nodes, HITS)
        self.grants = incoming(self.nodes, GRANTS)
        self.effects = incoming(self.nodes, EFFECTS)
        self.mounts = incoming(self.nodes, MOUNTS)
        self.spawn = incoming(self.nodes, SPAWNS)
        self.strikes = incoming(self.nodes, {"comps/li/strikes/li": "通信", "modExtensions/li/strikes/li": "能力"})
        self.warheads = incoming(self.nodes, {"warheads/li": "打击"})
        self.tools = incoming(self.nodes, {"tools/li/capacities/li": "工具"})
        self.gates = {name(x): x.get("MayRequire") for x in self.nodes if x.get("MayRequire")}
        self.candidates = defaultdict(list)
        self.identify_hosts()
        self.scaled = self.scaled_turret_rounds()
        self.validate_routes()
        self.removed = [name(x) for x in self.nodes if x.tag == "ThingDef" and
                        named[x.tag, name(x)].find(".//AdditionalQualityCarry") is not None
                        and x.find(".//AdditionalQualityCarry") is None]

    def lineage(self, node):
        result = [node]
        while node.get("ParentName"):
            node = self.xml.defs.get((node.tag, "@Name", node.get("ParentName")))
            if node is None:
                break
            require(node not in result, "parent cycle")
            result.append(node)
        return result

    def scalar(self, node, field):
        return next((x.findtext(field) for x in self.lineage(node) if x.find(field) is not None), None)

    def items(self, node, field):
        result = []
        for parent in reversed(self.lineage(node)):
            for container in parent.findall(field):
                if container.get("Inherit", "").lower() == "false":
                    result.clear()
                result.extend(container)
        return result

    def identify_hosts(self):
        for kind in self.groups["PawnKindDef"].values():
            tags = {x.text for x in self.items(kind, "weaponTags")}
            for weapon in self.things.values():
                if weapon.find("verbs") is None and weapon.find("tools") is None:
                    continue
                for tag in sorted(tags.intersection(values(weapon, "weaponTags/li"))):
                    self.candidates[name(kind)].append(name(weapon))
                    self.mounts[name(weapon)].append("候选·" + name(kind))
        for x in self.groups["炮塔建筑"].values():
            if x.get("MayRequire"):
                self.gates[x.findtext("building/turretGunDef")] = "宿主 " + x.get("MayRequire")
        for group_name in ("手持远程", "炮塔与背包武器"):
            for n, gun in self.groups[group_name].items():
                if n in self.gates:
                    for _, shot in edges(gun, SHOTS):
                        require(len(self.shots[shot]) == 1, shot)
                        self.gates[shot] = "宿主 " + self.gates[n].removeprefix("宿主 ")
        for n, x in self.groups["空降与移动"].items():
            item = x.findtext("skyfaller/spawnThing")
            if item in self.gates:
                self.gates[n] = "载荷 " + self.gates[item]
        for n, sources in self.hits.items():
            if len(sources) == 1:
                target = sources[0].split("·", 1)[1]
                if target in self.gates and target in self.groups["弹体"]:
                    self.gates[n] = self.gates[target]

    def validate_routes(self):
        # An AmmoLink is not a launcher. Start from equipped weapons, granted abilities
        # and spawned carriers, then follow the actual child list to a fixed point.
        pending = []
        for g in ("手持远程", "炮塔与背包武器", "机械体武器", "服装与装备", "AbilityDef", "OrbitalWarheadDef", SUPPORT):
            for n, node in self.groups[g].items():
                if g == "AbilityDef" and not self.grants.get(n):
                    continue
                if g == "OrbitalWarheadDef" and not self.warheads.get(n):
                    continue
                if g == SUPPORT and not self.spawn[n]:
                    continue
                for role, target in edges(node, SHOTS):
                    require(target in self.groups["弹体"], (g, n, target))
                    pending.append(target)
        reachable = set()
        while pending:
            n = pending.pop()
            if n in reachable:
                continue
            reachable.add(n)
            for launch in self.things[n].findall("modExtensions/li/bulletLaunches/li"):
                require(int(launch.findtext("bulletCount")) > 0, n)
                pending.append(launch.findtext("projectileDef"))
        missing = self.groups["弹体"].keys() - reachable
        require(missing == {"Bullet_KT_LMG", "Proj_KT_AGT_AP"}, missing)
        require(set(self.groups["AbilityDef"]) - self.grants.keys() == {"KT_AGT_AP"}, "grants changed")
        require(set(self.groups["OrbitalWarheadDef"]) - self.warheads.keys() == {"UFHICHE_HeavyHE"}, "strike links")
        require(values(self.groups["PawnKindDef"]["KT_AG_TANK"], "abilities/li") == ["SmokepopMech"], "AGT")
        walker = self.groups["PawnKindDef"]["KT_Main_battlewalker"]
        require([values(k, "li") for k in walker.findall("abilities")] ==
                [["KT_FlyOver_AX_Attack"], ["KT_doommissile"]], "walker abilities")
        for node in self.groups["弹体"].values():
            entity = node.findtext("thingClass", "Bullet")
            if node.get("ParentName") == "BaseIncendiaryProjectile_KTarmor":
                require(entity == "Projectile_Explosive" and node.findtext("projectile/explosionDamageFalloff")
                        == "false", name(node))
            if node.get("ParentName") == "BaseProjectileNeolithic":
                require(node.findtext("thingClass") == "Bullet", name(node))
            require(not entity.startswith("CombatExtended."), name(node))
        for g in ("手持远程", "炮塔与背包武器", "机械体武器"):
            for gun in self.groups[g].values():
                shot = gun.findtext("verbs/li/defaultProjectile")
                if not shot or "Patched" in values(gun, "weaponTags/li"):
                    continue
                entity = self.things[shot].findtext("thingClass", "Bullet")
                cast = gun.findtext("verbs/li/verbClass")
                require(entity not in {"Bullet", "Projectile_Explosive"} or cast not in {
                    "Verb_Shoot", "Verb_ShootOneUse", "Verb_LaunchProjectile", "Verb_LaunchProjectileStatic"
                }, f"recheck GunAutoPatcher: {name(gun)}")

    def scaled_turret_rounds(self):
        # TurretSettings.Sync follows default projectiles in the UFHI slider dictionary.
        pending = []
        for gun in self.groups["炮塔与背包武器"].values():
            if "KT_weapon" in values(gun, "weaponTags/li"):
                default = gun.findtext("verbs/li/defaultProjectile")
                if default and self.owner(default) == "Turrets":
                    pending.extend(target for _, target in edges(gun, SHOTS))
        seen = set()
        while pending:
            shot = pending.pop()
            if shot in seen or self.owner(shot) != "Turrets":
                continue
            seen.add(shot)
            pending.extend(target for _, target in edges(self.things[shot], SHOTS))
        return seen

    def owner(self, shot):
        return PROPS.get(self.groups["弹体"][shot].find("projectile").get("Class"))

    def projectile(self, n, x):
        props = x.find("projectile")
        entity = x.findtext("thingClass")
        if not entity:
            require(x.get("ParentName") == "BaseBullet", n)
            entity = "Bullet"
        ap = pair(props, "armorPenetration")
        base = props.findtext("armorPenetrationBase", "—")
        damage = props.findtext("damageDef")
        details = [join(self.shots[n]) or "无发射边", entity + " / " + short(props.get("Class", "原属性")),
                   f"{damage} ×{props.findtext('damageAmountBase', '默认')}，基穿 {base}"]
        if props.findtext("flyOverhead") == "true":
            details.append("高抛")
        if ap:
            details.append("锐/钝 " + ap)
        for stage in stages(x):
            kind = stage.findtext("damageDef")
            amount = stage.findtext("damageAmount", "默认")
            pen = stage.findtext("armorPenetration", "默认")
            if kind == "Bomb" or self.scalar_damage_parent(kind) == "Bomb":
                if n in self.scaled:
                    pen += f"→{float(amount) * 0.4:g}¹"
                elif self.owner(n) == "Turrets" and ap:
                    pen += "→" + props.findtext("armorPenetrationBlunt") + "²"
            details.append(f"段 {kind} ×{amount} 穿 {pen}")
        details += ["附 " + k for k in values(props, "extraDamages/li/def")]
        for child in x.findall("modExtensions/li/bulletLaunches/li"):
            target = child.findtext("projectileDef")
            require(target in self.groups["弹体"], target)
            details.append(f"子→{target} ×{child.findtext('bulletCount', '默认')}")
        details.extend(f"{role}→{target}" for role, target in edges(x, SPAWNS))
        status, route = self.shot_route(n)
        return status, "；".join(details + [route])

    def scalar_damage_parent(self, kind):
        damage = self.groups["DamageDef"].get(kind)
        if damage is not None and damage.find("armorCategory") is None:
            return damage.get("ParentName")
        return None

    def shot_route(self, n):
        x = self.groups["弹体"][n]
        entity = x.findtext("thingClass", "Bullet")
        damage = x.findtext("projectile/damageDef")
        ap = pair(x.find("projectile"), "armorPenetration")
        owner = self.owner(n)
        if not self.shots[n]:
            require(n == "Bullet_KT_LMG", n)
            return OUTSIDE, "LMG 与 HMG 共用另一弹"
        if n == "Proj_KT_AGT_AP":
            require(owner == "Arms" and ap and not self.grants["KT_AGT_AP"], n)
            return OUTSIDE, "Arms 已恢复实体，能力无授予"
        if n == OVERLOADER:
            require(Counter(self.shots[n]) == Counter("子弹·" + p for p in PLASMA_PARENTS), n)
            return NATIVE, ("仅地面跨界且 CheckIntercept 成功时按盾配置触发 EMP、扣正盾值；"
                            "AT/分体直接盾伤 0；SRA 空扩展，落点及拦截后均无额外 EMP 爆炸")
        if n == "Projectile_InterceptorMissile":
            require(entity == "TurbojetBackpack.Projectile_ActiveInterceptor" and len(self.shots[n]) == 2, n)
            return CONNECTED, "Arms.BackpackTracking 对 CE 高抛执行 InterceptProjectile"
        if n == "KTLM_BULLET_Splinter":
            require(set(self.shots[n]) == {"子弹·KT_WLL_Bullet", "子弹·KTLM_BULLET"} and damage == "Bomb", n)
            return CONNECTED, "Arms.Splinter 按 WLL 来源，Turrets.ApplyBlast 按 KTLM 来源，基准钝穿 10"
        if not owner:
            require(n in {"Bullet_TripletTurbolasers", "Bullet_TripletTurbolasers_II",
                          "KT_Bullet_TripletTurbolasers_EMP_bulletLaunches"} and stages(x), n)
            return CONNECTED, "Turrets.ApplyBlast 仅上报危险，热/EMP 原生"
        if ap:
            props = x.find("projectile")
            sharp = float(props.findtext("armorPenetrationSharp"))
            blunt = float(props.findtext("armorPenetrationBlunt"))
            require(blunt > 0 and sharp >= 0, n)
            if not stages(x):
                require(float(props.findtext("armorPenetrationBase")) == (sharp or blunt), n)
            elif sharp:
                require(sharp in [float(k.findtext("armorPenetration", "0")) for k in stages(x)]
                        or float(props.findtext("armorPenetrationBase")) == sharp, n)
            return CONNECTED, owner + " 物理参数" + ("，含分段" if stages(x) else "")
        if damage == "BulletTranquilizer" and entity == "Bullet":
            return CONNECTED, owner + " 仅 Bullet.Impact 危险通知，麻醉原生"
        if damage == "EMP":
            if owner == "Turrets":
                return CONNECTED, "Turrets.ApplyBlast 危险通知，EMP 原生"
            return NATIVE, "EMP 原生，Arms.Report 要求 harmsHealth"
        if damage == "Extinguish":
            return NATIVE, "灭火，ApplyBlast 明确跳过"
        if damage == "KTBeamBypassShields" and entity == "Beam":
            return CONNECTED, "Beam 继承 Bullet，Turrets 限未挡且在图的 Impact 危险通知，热穿原生"
        if n == "Bullet_KTROCKET_IED":
            require("KTROCKET_IED_Trap" in dict(edges(x, SPAWNS)).values(), n)
            return NATIVE, "零伤布雷，后续陷阱另列"
        if damage == "Flame" and n in self.scaled and any(s.findtext("damageDef") == "Bomb" for s in stages(x)):
            return CONNECTED, "Turrets.RememberStages 处理 Bomb，燃烧原生"
        raise ValueError(f"missing payload review: {n}")

    def magazine(self, x, owner):
        user = x.find("comps/li[ammoSet]")
        n = name(x)
        key = user.findtext("ammoSet")
        if owner == "NativeArms":
            require(user.get("Class") == "UFHICE.NativeArms.Magazine" and key.startswith("UFHICE_Set_KT_"), n)
        else:
            require(user.get("Class") == "CombatExtended.CompProperties_AmmoUser", n)
            if owner == "Arms":
                require(key == "UFHI_Arms_" + n, n)
        capacity = int(user.findtext("magazineSize"))
        normal, generic = [m.defs[AMMO_SET, "defName", key] for m in (self.xml, self.generic)]
        cost = int(normal.findtext("ammoConsumedPerShot", "1"))
        require(capacity >= cost > 0 and float(user.findtext("reloadTime")) > 0, n)
        supplies = list(dict.fromkeys(a.find("ammoTypes/*").tag for a in (normal, generic)))
        detail = f"{owner} {key} 仓{capacity}，耗{cost}，" + "→通用 ".join(supplies)
        if normal.findtext("isMortarAmmoSet") == "true":
            detail += "（迫击炮组）"
        if n == "KT_Rumbler":
            require(all(a.findtext("isMortarAmmoSet", "false") == "false" for a in (normal, generic)), n)
            detail += "（随 CE 弹药开关）"
        return detail

    def weapon(self, g, n, x):
        require(len(x.findall("verbs/li")) == 1, n)
        verb = x.find("verbs/li")
        cast = verb.findtext("verbClass")
        main = verb.findtext("defaultProjectile")
        hosts = self.mounts[n]
        require(hosts or g == "手持远程", n)
        details = [join(hosts), cast, outgoing(x, SHOTS)]
        if not main:
            require(cast == "SRA.Verb_SRAShootBeam" and verb.findtext("beamArmorPenetration") == "800" and
                    hosts == ["塔·KT_Turret_Tachyon_Lances"], n)
            return CONNECTED, f"{details[0]}；{cast} → {verb.findtext('beamDamageDef')} 穿800，Turrets.IsLance"
        for role, shot in edges(x, SHOTS):
            require(shot in self.groups["弹体"], shot)
            if role == "替代":
                require(verb.get("Class") == "SRA.VerbProperties_SRAMultiProjectile", n)
            if role == "同轴":
                coax = x.find("modExtensions/li[@Class='SRA.ModExtension_CoaxialWeapon']")
                require(coax.findtext("projectile") == shot, n)
                details.append(f"副仓 {coax.findtext('ammoThingDef')} ×{coax.findtext('shotsPerAmmoItem')} 发/件")
        owner = self.owner(main)
        is_turret = any(host.startswith("塔·") for host in hosts)
        has_user = x.find("comps/li/ammoSet") is not None
        state = CONNECTED
        if has_user:
            feed = "Turrets" if is_turret else owner
            require(feed in PROPS.values(), n)
            require(cast in ("Verb_Shoot", "SRA.Verb_ShootWithOffset", "SRA.Verb_ShootSustained"), n)
            details.append(self.magazine(x, feed))
        elif is_turret:
            state = NATIVE
            _, scope = self.shot_route(main)
            details.append("原供给，弹端 " + scope)
        elif g == "手持远程":
            require(cast == "Verb_ShootOneUse" and owner, n)
            details.append(f"一次性，弹端 {owner}")
        else:
            require(owner, n)
            details.append(f"原挂载/供给，弹端 {owner}")
        if not is_turret:
            bulk = x.findtext("statBases/Bulk")
            require(bulk and (float(bulk) > 0 or "Patched" in values(x, "weaponTags/li")), n)
            details.append("Bulk " + bulk)
        details += [tool_detail(self.items(x, "tools")), x.findtext("comps/li/hediff")]
        if n == "KT_SniperII":
            details.append("Settings.ScaleTracker")
        if x.findtext("statBases/ToughnessRating"):
            details.append("韧性 " + x.findtext("statBases/ToughnessRating"))
        return state, "；".join(filter(None, details))

    def tower(self, n, x):
        gun = x.findtext("building/turretGunDef")
        weapon = self.groups["炮塔与背包武器"][gun]
        feed = "UFHI.Turrets.CompTurretFeed" in classes(x)
        require(feed == (weapon.find("comps/li/ammoSet") is not None), n)
        require("CompProperties_Power" in classes(x), n)
        info = [x.findtext("thingClass"), gun, outgoing(weapon, SHOTS) or weapon.findtext("verbs/li/beamDamageDef")]
        state = NATIVE
        if feed:
            require(info[0] == "SRA.Building_TurretGunHasSpeed" and "CompProperties_Refuelable" not in classes(x), n)
            info.append("Turrets.CompTurretFeed → " + weapon.findtext("comps/li/ammoSet"))
            state = CONNECTED
        elif "CompProperties_Refuelable" in classes(x):
            info.append(f"原仓 {x.findtext('comps/li/fuelFilter/thingDefs/li')} 容量{x.findtext('comps/li/fuelCapacity')}")
        else:
            info.append("供电，无主燃料仓")
        remote = x.find("comps/li[@Class='SRA.CompProperties_HNGT_GlobalBallisticAttack']")
        if remote is not None:
            info.append(outgoing(x, SPAWNS))
            if n == "KT_510MMCannon":
                require(weapon.findtext("verbs/li/consumeFuelPerShot") == "1", n)
                state = CONNECTED
                info.append("仅跨图耗量 Turrets.RemoteFuel")
        if n == "KT_Turret_Tachyon_Lances":
            state = CONNECTED
            info.append("Turrets.Beam 按施法塔上报危险")
        return state, "；".join(info)

    def mech(self, n, x):
        parts = self.items(x, "comps")
        kinds = {k.get("Class") or k.findtext("compClass") for k in parts}
        inherited = all(k.get("Inherit", "").lower() != "false" for a in self.lineage(x) for k in a.findall("comps"))
        require(self.lineage(x)[-1].get("ParentName") == "BasePawn" and
                self.scalar(x, "race/intelligence") == "ToolUser" and
                self.scalar(x, "race/fleshType") == "Mechanoid", n)
        require(inherited or "CombatExtended.CompProperties_Inventory" in kinds, n)
        require({"CompAmmoGiver", "MechAmmo"} <= {short(k) for k in kinds}, n)
        shape = x.findtext("modExtensions/li[@Class='CombatExtended.RacePropertiesExtensionCE']/bodyShape")
        armor = [self.scalar(x, "statBases/ArmorRating_" + channel) for channel in ("Sharp", "Blunt")]
        require(shape and all(armor), n)
        info = [x.get("ParentName"), shape + " 甲 " + "/".join(armor),
                ("BasePawn 继承" if inherited else "重置后补") + " Inventory + 机体弹药组件",
                tool_detail(self.items(x, "tools")), outgoing(x, {"comps/li/turretDef": "挂载"})]
        if "CompProperties_ProjectileInterceptor" in kinds:
            info.append(self.interceptor(x))
        return CONNECTED, "；".join(filter(None, info))

    def pawn(self, n, x):
        race = self.scalar(x, "race")
        require(race in self.groups["机械体"] and self.candidates[n], n)
        require(not any(short(k.get("Class", "")) == "LoadoutPropertiesExtension"
                        for k in self.items(x, "modExtensions")), n)
        starting = join(k.findtext("def") for k in self.items(x, "startingHediffs"))
        abilities = join(k.text + ("（" + k.get("MayRequire") + "）" if k.get("MayRequire") else "")
                         for k in self.items(x, "abilities"))
        info = f"{race} → CE 自动 Loadout 2–5；初始 {starting}；标签候选 {join(self.candidates[n])}"
        if abilities:
            info += "；" + abilities
        if any(len(k.findall("abilities")) > 1 for k in self.lineage(x)):
            info += "（重复字段，见授予风险）"
        return CONNECTED, info

    def apparel(self, n, x):
        bulk, worn = x.findtext("statBases/Bulk"), x.findtext("statBases/WornBulk")
        armor = pair(x, "statBases/ArmorRating_")
        require(bulk and worn and armor, n)
        info = [f"Gear Bulk/穿戴 {bulk}/{worn}，甲 {armor}"]
        if x.find("equippedStatOffsets/CarryWeight") is not None:
            info.append(f"负重/容积 +{x.findtext('equippedStatOffsets/CarryWeight')}/{x.findtext('equippedStatOffsets/CarryBulk')}")
        if n in PACKS:
            require("TurbojetShield" in map(short, classes(x)), n)
            info.append("Shields.AllowTurbojet")
        if n == "KT_HeavyShield":
            info.append("Belt 部位甲")
        info.extend(values(x, "verbs/li/verbClass"))
        info.extend([outgoing(x, SHOTS), outgoing(x, GRANTS), x.findtext("comps/li/hediff")])
        reloadable = x.find("comps/li[@Class='CompProperties_ApparelReloadable']")
        if reloadable is not None:
            info.append(f"原充能 {reloadable.findtext('maxCharges')}，{reloadable.findtext('ammoDef')}")
        return CONNECTED, "；".join(filter(None, info))

    @staticmethod
    def interceptor(x):
        props = x.find("comps/li[@Class='CompProperties_ProjectileInterceptor']")
        kinds = [label for label, key in [("对地", "Ground"), ("对空", "Air")]
                 if props.findtext(f"intercept{key}Projectiles") == "true"]
        require(kinds, name(x))
        return f"CE 自动 CheckIntercept {join(kinds)} R{props.findtext('radius')}"

    def shield(self, n, x):
        if "CompProperties_ProjectileInterceptor" in classes(x):
            return CONNECTED, self.interceptor(x)
        entity = x.findtext("thingClass")
        if entity in {"DeflectorShields.DeflectorShieldController", "IntegratedDeflectorShields.IntegratedGenerator"}:
            require(n in DEFLECTORS, n)
            return CONNECTED, entity + " → Shields.DeflectorBridge + ExplosionBridge"
        controller = self.things["DeflectorShieldController"]
        require(n in values(controller, "comps/li/linkableFacilities/li"), n)
        return NATIVE, entity + " → 控制器 linkableFacilities，原生盾网"

    def melee(self, n, x):
        details = [join(self.mounts[n]), tool_detail(self.items(x, "tools")), x.findtext("comps/li/hediff"),
                   "韧性 " + x.findtext("statBases/ToughnessRating")]
        if n in {"KT_Pknife", "KT_ChainSword"}:
            details.append("Gear.ShieldParry 限无甲类附伤")
        return CONNECTED, "；".join(filter(None, details))

    def maneuver(self, n, x):
        move = self.groups["ManeuverDef"][n]
        require(move.findtext("requiredCapacity") == n and
                move.find("verb").get("Class") == "CombatExtended.VerbPropertiesCE" and
                move.findtext("verb/verbClass") == "UFHI.Gear.Verb_MeleeAreaCE", n)
        link = "requiredCapacity → Gear.Verb_MeleeAreaCE → " + move.findtext("verb/meleeDamageDef")
        if not self.tools[n]:
            return OUTSIDE, "无工具使用；" + link
        return (CONNECTED if x.tag == "ManeuverDef" else NATIVE), join(self.tools[n]) + "；" + link

    def ability(self, n, x):
        grants = join(self.grants[n])
        verb = x.findtext("verbProperties/verbClass", x.get("ParentName"))
        if "CompProperties_AbilityLaunchProjectile" in classes(x):
            shot = x.findtext("comps/li/projectileDef")
            require(self.things[shot].findtext("thingClass") == "Projectile_Explosive" and self.owner(shot) == "Arms", n)
            if not grants:
                require(n == "KT_AGT_AP", n)
                return OUTSIDE, f"无授予 → AbilityLaunchProjectile → {shot}，仅弹体有补丁"
            return NATIVE, f"{grants}（重复字段）→ AbilityLaunchProjectile → {shot}，Arms 处理弹端"
        require(grants, n)
        if "SRA.CompProperties_AbilitySpawnFlyOver" in classes(x):
            fly = x.findtext("comps/li/flyOverDef")
            require(self.things[fly].findtext("thingClass") == "SRA.FlyOver", n)
            return NATIVE, f"{grants} → AbilitySpawnFlyOver → {fly}，后续载荷另列"
        if x.find("modExtensions/li/strikes") is not None:
            return NATIVE, grants + " → OrbitalAbilityExtension → " + join(values(x, "modExtensions/li/strikes/li"))
        if verb == "TurbojetBackpack.Verb_BezierMissileLaunch":
            require(x.findtext("verbProperties/defaultProjectile") == "Projectile_BezierMissile", n)
            return NATIVE, f"{grants} → {verb}（{x.findtext('comps/li/maxCharges')}充能）→ Projectile_BezierMissile"
        if verb in {"TurbojetBackpack.Verb_TurbojetJump", "TurbojetBackpack.Verb_TurbojetDash"}:
            flyer = {"TurbojetBackpack.Verb_TurbojetJump": "PawnFlyer_Turbojet_Jump",
                     "TurbojetBackpack.Verb_TurbojetDash": "PawnFlyer_Turbojet_Dash"}[verb]
            return NATIVE, f"{grants} → {verb} → {flyer}，撞击另列"
        if verb == "LongJumpMech":
            return NATIVE, grants + " → LongJumpMech 跳跃，范围 " + x.findtext("verbProperties/range")
        require("AbilityAnimalRoar" in map(short, classes(x)), n)
        return NATIVE, grants + " → AnimalRoar / " + x.findtext("comps/li/stateDef")

    def hediff(self, n, x):
        require(self.effects[n], n)
        details = [join(self.effects[n]), join(map(short, classes(x))) or x.findtext("hediffClass"),
                   outgoing(x, MOUNTS), outgoing(x, GRANTS)]
        if x.find("stages/li/statOffsets") is not None:
            details.append("阶段 " + join(y.tag for y in x.findall("stages/li/statOffsets/*")))
        if x.findtext("stages/li/capMods/li/setMax"):
            details.append(x.findtext("stages/li/capMods/li/capacity") + " 上限 " + x.findtext("stages/li/capMods/li/setMax"))
        state = NATIVE
        if "SRA.HediffCompProperties_SRABarrier" in classes(x):
            require(n in BARRIERS, n)
            state = CONNECTED
            details.append("Shields.AllowBarrier")
        if n in {"KT_ResurrectionAlready", "KT_ResurrectionBound", "KT_30000_CountdownDeath",
                 "KT_medical", "KT_Voidwalker", "KT_Boots_Hediff"}:
            state = OUTSIDE
        return state, "；".join(filter(None, details))

    def damage(self, n, x):
        parent = x.get("ParentName")
        worker = self.scalar(x, "workerClass") or ("继承 " + parent if parent else "默认 Worker")
        category = self.scalar(x, "armorCategory")
        if not category:
            category = {"Bomb": "Blunt", "Beam": "Heat", "Flame": "Heat",
                        "Bullet": "Sharp", "CutBase": "Sharp"}.get(parent, "无显式甲类")
        detail = [worker, category, join(self.hits[n]) or "无伤害引用"]
        detail.extend("附加→" + h for h in values(x, "additionalHediffs/li/hediff"))
        state = NATIVE
        if not self.hits[n] or self.hits[n] == ["动作·KT_Melee_AOE_III"]:
            state = OUTSIDE
            detail.append("未见可达效果")
        elif x.findtext("ignoreShields") == "true":
            require(n in {"KT_Beamflashlight", "KT_Narcotic_gas", "KTBeamBypassShields"}, n)
            state = CONNECTED
            detail.append("ignoreShields → Shields 个人盾白名单")
        elif n == "FreeElectronLaserFlame":
            require(x.findtext("modExtensions/li[@Class='CombatExtended.DamageDefExtensionCE']/isAmbientDamage")
                    == "true" and x.findtext("defaultArmorPenetration") == "1.5", n)
            state = CONNECTED
            detail.append("Arms 环境伤，默认热穿 1.5")
        elif worker == "SRA.DamageWorker_AddInjury_NoDamageFactor":
            modules = set()
            for source in self.hits[n]:
                target = source.split("·", 1)[1]
                if target in self.groups["弹体"]:
                    modules.add(self.owner(target))
                elif target in self.groups["OrbitalWarheadDef"] or target == "KT_Orbital_FirePower_Incoming":
                    modules.add("Arms")
                elif target == "KT_TurretGun_Tachyon_Lances":
                    modules.add("Turrets")
            require(modules and None not in modules, n)
            state = CONNECTED
            detail.append("/".join(sorted(modules)) + " 限来源转 CE 护甲")
        elif n == "BulletTranquilizer":
            state = CONNECTED
            detail.append("仅 KT_Pknife 附伤的 Gear.ShieldParry，麻醉原生")
        return state, "；".join(detail)

    def strike(self, n, x):
        require(self.strikes[n], n)
        worker = short(x.findtext("workerClass"))
        targets = values(x, "warheads/li")
        if targets:
            require(all(k in self.groups["OrbitalWarheadDef"] for k in targets), n)
            result = f"{join(targets)} ×{x.findtext('shellCount')}"
        else:
            result = x.findtext("worldBiome") + " R" + x.findtext("worldRadius")
        return NATIVE, f"{join(self.strikes[n])} → {worker} → {result}"

    def warhead(self, n, x):
        hosts = join(self.warheads[n])
        if x.findtext("projectileDef"):
            require(hosts and self.owner(x.findtext("projectileDef")) == "Arms", n)
            return NATIVE, (f"{hosts} → {x.findtext('projectileDef')}，ignoreGroundInterceptors="
                            + x.findtext("ignoreGroundInterceptors"))
        detail = (f"{hosts or '无打击引用'} → {x.findtext('skyfallerDef')} → {x.findtext('damageDef')} "
                  f"×{x.findtext('damageAmount')} R{x.findtext('explosionRadius')}，Arms 穿{x.findtext('armorPenetration')}")
        require(("armorPenetration",) in self.xml.writes[x.tag, n], n)
        return (CONNECTED if hosts else OUTSIDE), detail

    def drops(self, n, x):
        hosts = join(self.spawn[n])
        if x.get("ParentName") == "PawnFlyerBase":
            cls = x.findtext("thingClass")
            method = {"TurbojetBackpack.PawnFlyer_Turbojet": "DoLandingImpact",
                      "TurbojetBackpack.PawnFlyer_TurbojetFlat": "ApplyKnockback"}[cls]
            return CONNECTED, f"{cls}.{method} → Arms.JetImpact，工具命中 Gear.JetToolDamage"
        if x.find("skyfaller/explosionDamage") is not None:
            require(hosts and x.findtext("skyfaller/explosionDamage") == "KTBlueBomb_50P" and
                    x.findtext("skyfaller/explosionRadius") == "10" and
                    x.findtext("skyfaller/explosionDamageFactor") == "15", n)
            return CONNECTED, hosts + " → KTBlueBomb_50P ×15，Arms.IsShipShell 限无来源 750/R10"
        if x.get("ParentName") == "UFHICHE_ShellBase":
            state = OUTSIDE if self.spawn[n] == ["落体·UFHICHE_HeavyHE"] else NATIVE
            return state, hosts + " → " + self.scalar(x, "thingClass") + "，伤害见弹头"
        if x.findtext("skyfaller/spawnThing"):
            return OUTSIDE, f"{hosts or '未见本包事件'} → spawnThing → {x.findtext('skyfaller/spawnThing')}"
        kind = x.findtext("comps/li/pawnKindDef")
        require(kind in self.groups["PawnKindDef"] and "UseEffect_ActivateMech" in map(short, classes(x)), n)
        return OUTSIDE, hosts + " → ActivateMech → " + kind

    def support(self, n, x):
        hosts = join(self.spawn[n])
        kinds = list(map(short, classes(x)))
        entity = x.findtext("thingClass")
        if entity == "SRA.FlyOver":
            require(hosts, n)
            return NATIVE, hosts + " → " + join(kinds) + " → " + (outgoing(x, SHOTS) or outgoing(x, SPAWNS))
        if entity == "SRA.HighOrbitAttack":
            require(hosts and edges(x, SHOTS), n)
            return NATIVE, hosts + " → HighOrbitAttack → " + outgoing(x, SHOTS)
        if entity == "SRA.ExplosionWithProcessing":
            return CONNECTED, "SRALib_DefOf → 独立 StartExplosion，Arms / NativeArms / Turrets 均按来源挂钩"
        if entity == "FreeElectronOrbitalLaser.FreeElectronLaserBeam":
            require(hosts and x.findtext("armorPenetration") == "1.5", n)
            return CONNECTED, hosts + " → " + x.findtext("damageDef") + "，Arms 热穿 1.5"
        if "FreeElectronOrbitalLaser" in kinds:
            return NATIVE, outgoing(x, SPAWNS) + "；Odyssey → " + join(values(x, "comps/li/strikes/li"))
        if "PulseElectrode" in kinds:
            return CONNECTED, f"PulseElectrode ×{kinds.count('PulseElectrode')} → {x.findtext('comps/li/damageDef')}，Turrets 仅爆炸危险"
        if "LaserADS" in kinds:
            return CONNECTED, "Turrets.LaserAds 高抛筛选与拦截，GroundLaser 地面命中危险"
        if "Explosive" in kinds:
            params = x.find("comps/li[@Class='CompProperties_Explosive']")
            detail = f"CompExplosive {params.findtext('explosiveDamageType')} R{params.findtext('explosiveRadius')}"
            if hosts:
                return CONNECTED, f"{hosts} → {detail}，引爆时 CE 自动 Detonate"
            return OUTSIDE, detail + "，未见本包生成链"
        if n == "KT_Barricade":
            require(x.findtext("passability") == "PassThroughOnly", n)
            return CONNECTED, "CE 自动 CollisionVertical 读取 fillPercent " + x.findtext("fillPercent")
        if "SRAWarUnitSpawner" in kinds:
            return NATIVE, "WarUnitSpawner → " + join(values(x, "comps/li/units/li/pawnKindDef"))
        if "ResurrectionBeacon" in kinds or "RepairTower" in kinds:
            return OUTSIDE, join(kinds) + "，复活/维修"
        if x.get("ParentName") == "BodyPartProstheticKTBase":
            recipes = [a for a in self.nodes if a.tag == "RecipeDef" and a.findtext("addsHediff")
                       and n in values(a, ".//thingDefs/li")]
            require(len(recipes) == 1, n)
            return OUTSIDE, f"植入材料 → {name(recipes[0])} → {recipes[0].findtext('addsHediff')}"
        require(x.get("ParentName") == "CraterBase" or entity == "FreeElectronOrbitalLaser.MoltenFlowProcess", n)
        return OUTSIDE, (hosts or "未见生成边") + " → " + (entity or "CraterBase " + x.findtext("size"))

    def classify(self, g, n, x):
        if g in {"手持远程", "机械体武器", "炮塔与背包武器"}:
            return self.weapon(g, n, x)
        if g == "WorldObjectDef":
            cls = x.findtext("worldObjectClass")
            if cls == "SRA.WorldObject_GlobalAttackDevice":
                require(self.spawn[n], n)
                return NATIVE, join(self.spawn[n]) + " → " + cls + "，载荷见同塔"
            return OUTSIDE, cls + "，Odyssey 观测地图"
        if g == "ApparelLayerDef":
            users = [name(k) for k in self.things.values() if n in values(k, "apparel/layers/li")]
            require(users, n)
            return OUTSIDE, "原穿戴层 → " + join(users)
        if g == "StatDef":
            return OUTSIDE, f"Turbojet 原 MassUtility.Capacity 读值，整包移除 {len(self.removed)} 处装备偏移"
        handler = {
            "弹体": self.projectile, "炮塔建筑": self.tower, "机械体": self.mech, "PawnKindDef": self.pawn,
            "护盾建筑": self.shield, "服装与装备": self.apparel, "近战": self.melee,
            "ManeuverDef": self.maneuver, "ToolCapacityDef": self.maneuver, "AbilityDef": self.ability,
            "DamageDef": self.damage, "HediffDef": self.hediff, "OrbitalWarheadDef": self.warhead,
            "OrbitalStrikeDef": self.strike, "空降与移动": self.drops, SUPPORT: self.support,
        }[g]
        return handler(n, x)

    def rows(self):
        ledger = []
        history = []
        for g, entries in sorted(self.groups.items()):
            for n, x in sorted(entries.items()):
                old = previous(g, n)
                history.append(f"{g} {n} {old}")
                state, detail = self.classify(g, n, x)
                require(detail and "None" not in detail and "|" not in detail, (g, n))
                path = self.sources[x]
                gate = "Odyssey" if "Odyssey" in path.parts else self.gates.get(n)
                if gate and state != GAP:
                    state, detail = OPTIONAL, f"【{state}】{gate}；{detail}"
                writes = self.xml.writes.get((x.tag, n), {})
                patch = join(sorted(set(writes.values()))) or "—"
                source = path.as_posix().removeprefix("Defs/")
                ledger.append((g, state, old, n, detail, patch, source))
        require(sha256("\n".join(history).encode()).hexdigest() == OLD_DIGEST, "review baseline changed")
        return ledger


def summary(groups):
    print("| 范围 | " + " | ".join(STATES) + " | 合计 |")
    print("| --- |" + " ---: |" * (len(STATES) + 1))
    for label, subset in groups:
        totals = Counter(r[1] for r in subset)
        print("| " + label + " | " + " | ".join(str(totals[s]) for s in STATES) + f" | {sum(totals.values())} |")
    print()


INTRO = """# UFHI 1.7 × Combat Extended 17.8 整包战斗核销

主表以 Def 类型和 defName 为键。123 个弹体包含在 473 项中。旧列保存上次核对结论，便于直接筛出原 209 项待核查。当前状态按本行自身的行为判定，一条链上可以同时有原生炮塔、已接入的弹体和原生伤害定义。

- **接入** 有具体生效字段、匹配的模块代码路径或满足前置条件的 CE 通用入口。行内标明仅危险通知、仅归属、仅格挡等局部范围。CE 自动入口另见下表。
- **原生** 有实际调用或挂接，保留原发射、供能、状态、效果或调度。弹端有补丁时也单独核销。
- **可选** 受目录、顶层依赖、唯一宿主或载荷限制。方括号标出条件成立时的结论。依赖只影响某个子功能时在本体行内注明。
- **外围** 包括投送、材料、后勤、残留物及缺少使用方的定义。**未处理** 留给可达链中缺少实际效果的环节。旧列的“待核查”仅为历史标识。
"""

NOTES = """## 合并判断与归属

| 对象 | 静态证据与影响 | 归属 |
| --- | --- | --- |
| 原生 · `KT_Bullet_shield_overloader` | EMP 640 的盾效在 Impact 前由原版地面拦截器按条件结算。短飞行段必须实际跨界并通过拦截检查。普通落点及拦截后均无额外 EMP 爆炸。 | UFHI/SRA 发射子弹，Verse 处理拦截。NativeArms 适配三枚母弹，子弹保留原属性。 |
| 仅定义 · `KT_AGT_AP` 与 `Proj_KT_AGT_AP` | AGT 种类仅授予 SmokepopMech，装备和植入也没有授予此能力。能力确实引用已恢复的 Projectile_Explosive。 | 上游确认是否应授予，Arms 仅有弹端。 |
| 授予冲突 · `KT_Main_battlewalker` | 同一 PawnKind 先后两个 abilities 列表分别写 AX 和 doommissile，两派生种类继承此父项。Verse.DirectXmlToObject 按字段赋值，存在后写覆盖风险。AX 另有轻型空袭植入；末日导弹只有这条种类入口。 | 上游机械体定义，Arms 核对能力弹。QA 分别查三种种类的实际技能。 |
| 闲置定义 | LMG 与 HMG 都发 `Bullet_KT_HMG`。`Bullet_KT_LMG` 无发射者。`KT_Melee_AOE_III` 容量没有工具使用，连带同名动作与 `KT_cut`。`UFHICHE_HeavyHE` 虽有穿甲写入，缺少 Strike 引用，专用 HeavyShellIncoming 随之悬空。 | 上游保留项，分别归 Arms、Gear、Arms 核对启用意图。 |
| 其他无使用边 | `KTGREENBomb`、`KTWHITEBomb`、`KT_PsychicShock`、`KT_Bomb_Buildingkiller` 缺伤害调用，`KT_Shell_EMP`、`KT_Crater_Massive` 缺本包生成链。两种主战步行机变体 Incoming 有载荷，未见本包事件选择它们。 | 上游内容。仅对包内 XML 和已核 IL 负责，外部调用待独立确认。 |

## 关键路径与证据索引

下列路径以仓库根为基准。主表补丁列相对 `mod/Patches`，仅列直接变更该 Def 的文件。来源相对 `upstream/UFHI/1.7/Defs`，Odyssey 行从 `1.7` 起算。工具与甲值按锐/钝，弹体“基穿”指 armorPenetrationBase。主属性与 SRA 实际执行的各段分列，不能相加推断一次实际命中。属性类继承 ProjectilePropertiesCE，实体和发射仍沿 Verse、SRA、ECT 或背包自有路径。

### 过载弹的原生拦截条件

交叉依据为 [README 的过载弹路径](../README.md#过载弹的原生盾效静态路径)、[check_lasers.py 的 IL 断言](../tools/check_lasers.py) 和整包合成后的 Def。

- `Bullet_KT_Plasma_Pistol`、`Bullet_KT_Plasmagun`、`Bullet_KTPLASMACANNON` 先执行 KTBLUEBomb 和仅对敌的 EMP 50，再由 `LaunchAdditionalBullets` 各发 2、2、4 枚过载弹，传递原射手与装备。距离固定为 1，方向分量取整后目标常在原格，Verse 再加小幅随机偏移。发射数量不能直接当作拦截次数。
- `Verse.Projectile.TickInterval → CheckForFreeInterceptBetween → CompProjectileInterceptor.CheckIntercept` 先检查有效飞行段、盾激活、地面许可、敌我、出射限制与盾缘相交。拦截成功时，`disarmedByEmpForTicks > 0` 才调用 `BreakShieldEmp`，`currentHitPoints > 0` 才扣 `Projectile.DamageAmount`，基础 640 受装备倍率影响。
- `KT_Main_battlewalker` 地面盾 R6、盾值 6400、EMP 参数 900 tick，传给 StunHandler 的量为 900 / 30 = 30。实物弹开启时，基线与补丁各有 9 枚派生子弹从外向内穿过激活盾缘，均扣 640 并写入 900 tick 停盾计时，Electrical 当次实伤为 0。两侧直瞄机体样本各 4 枚派生子弹均未跨界。个人盾带直射未掉能。[步行机专项](../qa/runs/20261226T182046Z-map-o00e5b0q/review.md#L3) · [分组记录](../qa/runs/20261226T182046Z-map-o00e5b0q/review.md#L38)`KTShieldGeneratorBullets` 对地，默认盾值 −1、EMP 参数 0。`KTShieldGeneratorMortar` 仅对空。AT 和分体盾另走 `ProjectileInterception.DamageForShield`，EMP 的 `harmsHealth=false` 使直接盾伤为 0，返射由原生判定。
- 普通落点和原版拦截后的 `SRA.Projectile_MultiExplosive.Impact → Explode` 都只遍历扩展中的爆炸与子弹列表。过载弹两表均空，随后销毁。EMP 640、半径 1 的主属性没有额外起爆调用。子弹缺少 NativeShot，NativeArms 设置扫描跳过它。

### CE 自动与整包显式入口

| 路径 | 适用证据及实际边界 |
| --- | --- |
| CE `Compatibility/PawnKindAutoPatcher.cs` | 默认开启。7 个 ToolUser 机械体经 BasePawn 或重置后显式补 Inventory，9 种 PawnKind 均无 LoadoutPropertiesExtension，故可追加 primaryMagazineCount 2–5。没有给机载枪创建弹匣。机械体避开 RaceAutoPatcher 的 Animal 条件。 |
| CE `ProjectileCE.CheckIntercept` | 读取 ProjectileInterceptor 的地/空开关。两座区域盾和主战步行机自带拦截器走此入口。 |
| CE `Harmony_CompExplosive.cs`、`CollisionVertical` | 原 CompExplosive 引爆时转 GenExplosionCE，适用于布雷陷阱和肩炮生成的小 EMP 物件。路障按 fillPercent 参与碰撞高度。 |
| CE 自动开关 | `CombatExtended/ModSettings/Settings.cs` 中 Gun 与 Apparel 自动补丁默认关闭。88 个武器按合成后 Patched、默认弹实体和 verbClass 复查，均有排除条件。22 件穿戴物都有 Bulk/WornBulk。WeaponToughness 默认开，仍受 IsWeapon、现有韧性与非零 Bulk 等限制，表内韧性仅列显式值。 |
| Gear | `mod/Patches/Gear` 的 ToolCE 双穿、机体父甲和 RacePropertiesExtensionCE、穿戴体积逐项核值。`modules/Gear/Verb_MeleeAreaCE.cs` 由 requiredCapacity 配对，沿 SRA 范围选敌后调用 CE DamageInfosToApply。SH-12 是 Belt 部位甲，`ShieldParry.cs` 仅处理 CE Apparel_Shield 遇爪刀麻醉和链锯眩晕的附伤。 |

CE 源码从 `upstream/CE-source/Source/CombatExtended` 起算。父补丁取 `upstream/CombatExtended/Patches/Core` 下 Races_Animal_Base、Damages_LocalInjury、Weapons_RangedNeolithic、Weapons_Grenades。自动配装取决于对应 CE 开关与最终父链。标签列只表示 weaponTags 交集候选，另列实际 WeaponSwitcher 和 MultiTurretGun，从候选无法推出出生必带。

### 手持、特殊武器与机载

- `modules/Arms/Ammo.cs` 的 ArmsMod.Owns 要求同名 UFHI_Arms_ 弹组、单一主弹 NativeRound 和当前主武器。Magazine 拦原 Verb_Shoot 与 SRA.Verb_ShootWithOffset，后者也承接 Sustained。BeforeWarmup 有阵营和库存时查 TryStartCastChecks。`Source/NativeArms/NativeArms.cs` 的 Feed.For / Fire 要求 Magazine、NativeShot、主 Verb。两路均先 TryPrepareShot，成功后 Notify_ShotFired。手持常驻 23 + 10 匣，可选 MoeLotl 再加 1，另有两把一次性。主表列普通物资，切换 genericAmmo 有差异才加箭头。Rumbler 的弹组未设 isMortarAmmoSet，按 AmmoSetDef 默认 false 随 CE 弹药开关。EMP 迫击炮与灭火塔弹组显式设 true，适用 AmmoUtility.IsAmmoSystemActive 的迫击炮例外。
- `KT_Analnail` 与 ECT 炮塔共享 Bullet_ElectromagneticCannon。`KT_101Rifle` 走 ECT 制导，巨弓弹恢复 Bullet。`KT_SniperII` 的跟踪弹经替代列表进入 Arms.Settings.ScaleTracker。WLL 子片按 `Armor.cs` 的 Blast.IsSplinter 与 `Settings.cs` 的 Splinter 匹配武器、弹体和 Bomb，KTLM 同弹由 Turrets 按炮枪或炮塔来源处理。质子鱼雷与分裂枪共享子弹，`Source/NativeArms/Impacts.cs` 的 Blast.Owns 和 `modules/Turrets/NativeImpacts.cs` 的 IsTurretExplosion 依来源分流。
- `KT_SPEAR` 同时有射击和两条 ToolCE。HPLASMA 两形态走 NativeArms，巨镰的 SealMG、SealRailgun、SealScythe 分属 Arms、NativeArms、Gear，链锯两态走 Gear。原生切换由 Hediff 的 linkedWeapons 决定。战争践踏是步行机挂载射击，射程 2、连发 2，弹端是 500 伤的 KTBomb_EMPTY 段。
- `KT_Powerarmor` 两个 Verb_LaunchProjectileStatic 共用 ApparelReloadable，8 格，每格 25 Steel。`Proj_120mm` 和 `Proj_plasmabullet` 各自恢复 Projectile_Explosive，后者生成 KT_Shell_EMP_small。两枚机械能力弹同样显式恢复，四弹 explosionDamageFalloff=false。CE 的 Harmony_CompAbilityEffect_LaunchProjectile 同时检查实体和属性，原生实体继续走原发射。`KT_SK_Powerarmor` 走 Verb_Jump。

### 炮塔、伤害和主动防御

- `modules/Turrets/TurretFeed.cs` 的 NativeShot 要求 Building_TurretGunHasSpeed、同枪、CompTurretFeed。15 座与 15 枪成对，13 组供给，霰弹每次耗 6。两把同轴副仓按各自 ammoThingDef 补给。其余 21 座保留燃料或供电，其中 510 的 RemoteFuel 仅在 consumeFuelPerShot=1 时避开跨图二次扣费。三种跨图炮经 GlobalBallisticAttack 同时指向世界物与 HighOrbitAttack 载荷，后者发独立 II 弹。长矛无弹，须同时匹配枪、塔和 KT_SEALBullet。
- ¹ `TurretSettings.Sync → Remember → RememberStages` 在上游字典可用时沿 KT_weapon 主弹、替代、同轴和专属子弹递归，触达 30 弹。CE 把 Bomb 改为 Blunt，正伤钝段按伤害 ×0.4 后乘穿甲倍率，箭头给倍率 1 的推算值。203/381 燃烧弹的 Bomb 段分别为 80/120。² `NativeImpacts.ApplyBlast` 对识别到的炮塔爆炸且钝穿大于零时以弹端钝穿覆盖钝段。三联热弹与 Tesla 限危险通知，灭火与零伤在此早退。白昼用 RimWorld.Beam，继承 Bullet.Impact，原热穿 2，个人盾逻辑随 KTBeamBypassShields。
- `modules/Arms/Armor.cs` 的 SraArmor.Apply、`Source/NativeArms/Impacts.cs` 的 GuidedArmor、`modules/Turrets/SpecialArmor.cs` 的 UseCE 按实际来源将 SRA NoDamageFactor 的指定命中转给 ArmorUtilityCE。普通伤害行保留原 Worker，弹体参数另计。`SRA_ExplosionWithProcessing` 由 SRALib_DefOf 取用，独立 StartExplosion 也有入口。DangerTracker 落点或爆炸通知只说明危险上报。
- `modules/Shields/Startup.cs` 限六个 SRA 屏障、三种 Turbojet 盾及指定 ignoreShields 伤害。AT 与控制器经 DeflectorBridge 的 CE 线段/落点回调、SpecialShots 空爆/射线与 ExplosionBridge 的 StartExplosionCE 前缀。TryShieldDamage 计入 CE 破片载荷，FragmentBurst 仅在本次爆炸实际受抑制时取消配对投片。原生过载弹走上文拦截路径。
- `modules/Arms/PointDefense.cs` 的 BackpackScan、BackpackTracking 和 `modules/Turrets/LaserAds.cs` 的 Candidate 通过可选委托查询 `ReturnFlight.ReturnedBy(ProjectileCE, Faction)`。仅排除最后由本方成功返射的 CE 弹，其他来弹沿用原判敌。返射保留原射手和装备。NativeArms 的 StartCast.Postfix 经 CE CheckReload 进入供弹及战术检查，Feed.Busy 避让已有战术、换弹和取装作业。
- 双背包曲线导弹依能力弹仓。跳跃与冲刺经原生 Flyer，`modules/Arms/Impacts.cs` 改固定撞击，`modules/Gear/JetToolDamage.cs` 处理工具命中。轻重空袭芯片经手术、Hediff 授予五种 FlyOver。舰炮落体限 Blast.IsShipShell 的无来源、伤害、半径和类型组合。Odyssey 三能力和两个通信建筑分别查 strikes，轨道直接爆炸按 `Arms/Support.xml` 和 Blast.IsOrbitalBomb / IsOrbitalNarcotic 核对，发射式弹头另查原生 projectileDef 及其子弹。
"""


def report():
    files, sources, named = read_defs()
    merged, generic, counts = compose(sources)
    builds = check_code()
    audit = Audit(merged, generic, sources, named)
    rows = audit.rows()
    appendix = defaultdict(list)
    abstract = []
    for x, path in sources.items():
        if not x.findtext("defName"):
            abstract.append(x)
        elif not group(x, path):
            appendix[x.tag].append(name(x))
    others = sum(map(len, appendix.values()))
    require(len(rows) + others == len(named), "inventory mismatch")
    gaps = [(g, n) for g, state, _, n, *_ in rows if state == GAP]
    require(not gaps, ("review gap list", gaps))
    print(INTRO)
    print("## 数量与旧表迁移\n")
    print(f"本体 {len(files)} 份 XML，{len(named)} 个具名 Def，另有 {len(abstract)} 个抽象父项。"
          f"全表 {len(rows)} 行，其余 {others} 项在附录。数字仅用于对账。\n")
    summary([(g, [r for r in rows if r[0] == g]) for g in sorted(audit.groups)] + [("合计", rows)])
    summary([("原 " + old, [r for r in rows if r[2] == old]) for old in ("CE自动", "显式", "待核查")] +
            [("原待核查中的弹体", [r for r in rows if r[0] == "弹体" and r[2] == "待核查"])])
    print("常驻接入中，14 项以 CE 通用入口为据，包含 9 个 PawnKind、2 座区域盾、2 个引爆物与路障。"
          "其余依据整包字段或代码。主战步行机兼有区域盾，归入 Gear 显式机体项。\n")
    subset = Counter(r[4].split("】")[0][1:] for r in rows if r[1] == OPTIONAL)
    print("可选条件成立时，其中" + join(f"{s} {subset[s]} 项" for s in STATES if subset[s]) + "。\n")
    print("弹体按属性对象另计，" + join(f"`{short(prop)}` {sum(x.find('projectile').get('Class') == prop for x in audit.groups['弹体'].values())}"
                                      for prop in PROPS) + "，原属性 7。"
          "从主枪、挂载、能力、空袭、跨图及轨道沿子弹链可追到 121 项，含仅在拦截条件成立时产生盾效的过载弹。\n")
    print(NOTES)
    print("## 可复核范围\n")
    print("在仓库根执行 `python3 -B modules/Shields/coverage.py > docs/coverage.md`。依赖 Python 3.10+、"
          "`ilspycmd --disable-updatecheck` 和 `tools/check_lasers.py --il` 所需的本地游戏与 Workshop 依赖。只读取当前 XML、源码和程序集元数据。\n")
    print("- 按 UFHI LoadFolders.xml 取目录，用 `tools/check_package_xml.py` 的 Composition 在内存叠加整包。"
          "Odyssey、MoeLotl 武器、其他顶层依赖整体开关、genericAmmo 共 16 组，"
          f"每组通过主弹与物资唯一链接、肩炮断言，各有 {min(counts)} 或 {max(counts)} 个 AmmoSet。"
          "主表用全量条件，嵌套依赖按字段记录。按本包 ParentName 读取列表、标量与 Inherit=False，外部父类只核本文所引分支。")
    print("- 只追运行字段。XML 注释、说明、标签同名、条件测试、只读 `Laser.xml` 和单独 AmmoLink 均不构成发射证据。"
          "旧基线锁定分组、名称和旧状态的逐键摘要。合成或关键证据变化时需复审。")
    print("- 生成器调用 `tools/check_lasers.py --il` 复查原生盾效与母子弹链，逐组核对过载弹及三种拦截器配置。"
          "对交付 DLL 按方法体核关键 call/callvirt、返射委托签名与调用、CE 源码守卫和 Core 父补丁。"
          "交付 DLL 在检查前后比对完整 SHA-256，以下列前 12 位。")
    print("  " + builds + "。\n")
    print("独立 QA 留证范围包括实际加载条件与补丁顺序、切换及供弹、弹体归属和护甲分段、重复技能字段、"
          "过载弹实际跨界与 EMP 停机、盾与近防竞争、跨图落点、空袭与轨道效果。主表按离线证据分类，步行机实测见上文专项记录。\n")
    order = ["手持远程", "炮塔建筑", "炮塔与背包武器", "机械体", "PawnKindDef", "机械体武器",
             "AbilityDef", "弹体", "DamageDef", "护盾建筑", "服装与装备", "近战", "ToolCapacityDef",
             "ManeuverDef", "HediffDef", SUPPORT, "OrbitalStrikeDef", "OrbitalWarheadDef", "WorldObjectDef",
             "空降与移动", "ApparelLayerDef", "StatDef"]
    require(set(order) == audit.groups.keys(), "section mismatch")
    for g in order:
        print(f"## {g}\n")
        print("| 当前 | 旧 | defName | 入口、实值及范围 | 直接补丁 | 上游来源 |")
        print("| --- | --- | --- | --- | --- | --- |")
        for section, state, old, n, detail, patch, source in rows:
            if section == g:
                print(f"| {state} | {old} | `{n}` | {detail} | {patch} | {source} |")
        print()
    print("## 附录 · 父项和其余具名 Def\n")
    print("| 抽象父项 | 上级 | 直接补丁 |")
    print("| --- | --- | --- |")
    for x in sorted(abstract, key=name):
        writes = merged.writes.get((x.tag, name(x)), {})
        print(f"| `{name(x)}` | {x.get('ParentName', '—')} | {join(sorted(set(writes.values()))) or '—'} |")
    print("\n下列按类型列出其余具名项。手术、事件等会作为主表行的来源证据。\n")
    for tag, names in sorted(appendix.items()):
        print(f"- {tag}（{len(names)}） " + join(f"`{n}`" for n in sorted(names)))


if __name__ == "__main__":
    report()

