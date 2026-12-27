"""Offline XML and assembly inspection. Never execute the game or load saves."""
import argparse
from copy import deepcopy
from itertools import product
import os
from pathlib import Path
import re
import subprocess
import xml.etree.ElementTree as ET

from definitions import (CE, DRAGOON_ID, GUNS, MOD, MOE, MOUNTS, ORBITAL, RESTORE, ROOT,
                         ROUNDS, UFHI, build, index, supply_def)

WORKSHOP = Path(os.environ.get("RIMWORLD_WORKSHOP") or Path.home() / ".local/share/Steam/steamapps/workshop/content/294100")
DRAGOON = WORKSHOP / "3569644276/Defs"
UFPC = WORKSHOP / "3698316804/1.7/Defs"

NATIVE = {
    "KT_Pistol", "KT_SMG", "KT_HSMG", "KT_AR", "KT_Analnail", "KT_SealRailgun",
    "KT_Plasma_Pistol", "KT_Plasmagun", "KT_HPLASMA", "KT_HPLASMA_Grenade",
    "KT_Splitter_Gun", "KT_BIO_CATGIRL_Grenadelauncher", "KT_BIO_CATGIRL_Railgun",
}
GENERIC = {
    "Ammo_6x24mmCharged": "Ammo_RifleCharged",
    "Ammo_8x35mmCharged_AP": "Ammo_RifleCharged_AP",
    "Ammo_20x42mm_APHE": "Ammo_LauncherGrenade_APHE",
    "Ammo_25x40mmGrenade_HE": "Ammo_LauncherGrenade_HE",
    "Ammo_12Gauge_Slug": "Ammo_Shotgun_Slug",
}


def select(root, path):
    head, filters, tail = re.fullmatch(r"Defs/([\w.]+)\[([^\]]+)\](.*)", path).groups()
    for term in filters.split(" or "):
        matches = root.findall(f"{head}[{term}]{tail}")
        assert len(matches) <= 1, (path, term)
        yield matches[0] if matches else None


def apply(root, operations, checks, generic, packages):
    for op in operations:
        if op.get("MayRequire"):
            assert op.tag == "li" and operations.tag == "operations"
            if op.get("MayRequire") not in packages:
                continue
        kind = op.get("Class")
        if kind == "PatchOperationSequence":
            apply(root, op.find("operations"), checks, generic, packages)
            continue
        if kind == "CombatExtended.PatchOperationSettingsConditional":
            assert op.findtext("settingName") == "genericAmmo"
            if generic:
                apply(root, op.find("match/operations"), checks, generic, packages)
            continue
        path = op.findtext("xpath")
        if kind == "PatchOperationConditional":
            # Evaluate XPath 1.0 guards against the document at this step.
            result = subprocess.check_output(["xmllint", "--xpath", f"boolean(/{path})", "-"],
                                             input=ET.tostring(root, encoding="utf-8"))
            assert result.strip() in (b"true", b"false"), path
            if result.strip() == b"true":
                apply(root, op.find("match/operations"), checks, generic, packages)
            continue
        nodes = list(select(root, path))
        assert None not in nodes, path
        checks.append(f"count(/{path})={len(nodes)}")
        for node in nodes:
            if kind == "PatchOperationAttributeSet":
                node.set(op.findtext("attribute"), op.findtext("value"))
            elif kind == "PatchOperationReplace":
                value = op.find("value")[0]
                assert node.tag == value.tag, path
                node.text = value.text
                node[:] = deepcopy(list(value))
            elif kind == "PatchOperationRemove":
                root.find(path[5:].rsplit("/", 1)[0]).remove(node)
            else:
                assert kind == "PatchOperationAdd"
                for child in op.find("value"):
                    assert child.tag == "li" or node.find(child.tag) is None, path
                    node.append(deepcopy(child))


def verify_native(things):
    patches = ET.parse(MOD / "Patches/UFHICE_NativeArms.xml").getroot()
    sets = {d.findtext("defName"): d for d in ET.parse(MOD / "Defs/UFHICE_NativeAmmo.xml").getroot()}
    owned = set()
    for op in patches:
        path = op.findtext("xpath")
        owned.update(re.findall(r'defName="([^"]+)"', path))
    assert not owned.intersection(GUNS.keys() | MOUNTS.keys() | ROUNDS.keys() | ORBITAL.keys())
    assert len(sets) == 10
    for name in sorted(NATIVE):
        gun = things[name]
        verb = gun.find("verbs/li")
        projectile = verb.findtext("defaultProjectile")
        assert things[projectile].findtext("thingClass").startswith(("SRA.", "ECT."))
        gun_path = f'Defs/ThingDef[defName="{name}"]'
        shot_path = f'Defs/ThingDef[defName="{projectile}"]/projectile'
        assert any(p.findtext("xpath") == gun_path + "/statBases" and p.find("value/Bulk") is not None
                   for p in patches), name
        shot_ops = [p for p in patches if p.findtext("xpath") == shot_path]
        assert any(p.findtext("value") == "UFHICE.NativeArms.NativeShot" for p in shot_ops), projectile
        assert any(p.find("value/armorPenetrationBlunt") is not None for p in shot_ops), projectile
        for child in [projectile] + [p.text for p in things[projectile].findall(".//projectileDef")]:
            if child == "KT_Bullet_shield_overloader":
                assert things[child].findtext("projectile/damageDef") == "EMP"
                continue
            if things[child].find('.//multiexplosions/li[damageDef="KTBLUEBomb"]') is not None:
                assert any(f'defName="{child}"' in p.findtext("xpath") and
                           'damageDef="KTBLUEBomb"' in p.findtext("xpath") for p in patches), child
                if child != projectile:
                    path = f'Defs/ThingDef[defName="{child}"]/projectile'
                    ops = [op for op in patches if op.findtext("xpath") == path]
                    assert any(op.findtext("value") == "UFHICE.NativeArms.NativeShot" for op in ops), child
                    assert any(op.find("value/armorPenetrationBlunt") is not None for op in ops), child
        magazines = [p.find('value/li[@Class="UFHICE.NativeArms.Magazine"]') for p in patches
                     if p.findtext("xpath") == gun_path + "/comps"]
        if name.startswith("KT_BIO_CATGIRL_") or verb.findtext("verbClass") == "Verb_ShootOneUse":
            assert not magazines
        else:
            assert len(magazines) == 1 and magazines[0] is not None
            links = sets[magazines[0].findtext("ammoSet")].find("ammoTypes")
            assert len(links) == 1 and links[0].text == projectile
    for folder in ("Gear", "Turrets", "Shields"):
        for path in (MOD / "Patches" / folder).rglob("*.xml"):
            for op in ET.parse(path).iter():
                target = op.findtext("xpath", "")
                matches = set(re.findall(r'defName="([^"]+)"', target))
                if matches.intersection(GUNS.keys() | MOUNTS.keys()):
                    assert "/statBases/Bulk" not in target and op.find("value/Bulk") is None, target
                    assert op.find('.//li[@Class="CombatExtended.CompProperties_AmmoUser"]') is None, target
    print(f"NativeArms: {len(NATIVE)} weapon entries, 10 magazines, disjoint XML ownership")


def verify_assemblies():
    def inspect(dll, *options):
        return subprocess.check_output(["ilspycmd", "--disable-updatecheck", "-r", ROOT / "game",
                                        *options, dll], text=True)

    native = inspect(MOD / "Assemblies/UFHICE.NativeArms.dll", "-l", "c")
    for name in ("BlastArmor", "GuidedArmor", "Deflection", "Fire", "SwitchMode"):
        assert f"Class UFHICE.NativeArms.{name}\n" in native, name

    game = ROOT / "game/Assembly-CSharp.dll"
    burst = inspect(game, "-t", "Verse.Verb")
    assert "verbProps.soundCast.PlayOneShot(" in burst
    assert "verbProps.soundCastTail.PlayOneShotOnCamera(" in burst
    assert "virtual int ShotsPerBurst => 1;" in burst and "burstShotsLeft = ShotsPerBurst;" in burst
    verb = inspect(game, "-t", "Verse.Verb_LaunchProjectile")
    static = inspect(game, "-t", "Verse.Verb_LaunchProjectileStatic")
    assert "class Verb_LaunchProjectileStatic : Verb_LaunchProjectile" in static
    assert "class Verb_LaunchProjectile : Verb" in verb
    assert "override int ShotsPerBurst" not in verb + static
    assert "override int ShotsPerBurst => base.BurstShotCount;" in inspect(game, "-t", "Verse.Verb_Shoot")
    assert verb.index("UsedOnce()") < verb.index("(Projectile)GenSpawn.Spawn") < verb.index(".Launch(")
    explosive = inspect(game, "-t", "Verse.Projectile_Explosive")
    assert "ThingDef weapon = equipmentDef" in explosive and "ThingDef projectile = def" in explosive
    assert "preExplosionSpawnSingleThingDef);" in explosive and "GenExplosion.DoExplosion(" in explosive
    adjustment = inspect(UFHI / "Assemblies/KT_Weapon_Adjustment.dll", "-t", "KT_Setting.SimpleClass")
    assert "dictionary_Weapon_Damage_KT[defaultProjectile.defName]" in adjustment
    for field in ("damageAmountBase", "armorPenetrationBase", "Weapon_Patch5_KT", "Weapon_Patch6_KT",
                  "Weapon_Patch7_KT"):
        assert field in adjustment

    def ce(name):
        return inspect(CE / "Assemblies/CombatExtended.dll", "-t", "CombatExtended." + name)

    gate = ce("HarmonyCE.Harmony_Verb_TryStartCastOn")
    assert 'CheckReload(Verb __instance, LocalTargetInfo castTarg, LocalTargetInfo destTarg)' in gate
    assert '"CheckReload"' in gate and "Verb_ShootCE" in gate and "TryStartCastChecks(" in gate
    manager = ce("CompTacticalManager")
    assert "curDriver is IJobDriver_Tactical || AllChecksPassed(" in manager
    reload = ce("AI.CompReload")
    assert "SwitchToNextViableWeapon(" in reload and ".TryStartReload()" in reload
    job = ce("AI.JobDriver_AttackOpportunistic")
    assert job.index("ReloadEquipedWeapon(") < job.index("AttackStatic(") < job.index("AddFinishAction(")
    toil = ce("AI.Toils_CombatCE").split("maxNumStaticAttacks", 1)[1]
    assert toil.index("JobCondition.Succeeded") < toil.index("TryStartAttack(") < toil.index("JobCondition.Incompletable")
    ammo = ce("CompAmmoUser")
    assert "curDriver is IJobDriver_Tactical" in ammo and 'ref currentAmmoInt, "currentAmmo"' in ammo
    assert "AmmoUtility.IsAmmoSystemActive(CurAmmoSet)" in ammo
    assert "public bool isMortarAmmoSet;" in ce("AmmoSetDef")
    toggle = ce("AmmoUtility").split("IsAmmoSystemActive(AmmoSetDef ammoSet)", 1)[1]
    assert toggle.index("EnableAmmoSystem") < toggle.index("isMortarAmmoSet")
    assert "public float loadedAmmoBulkFactor;" in ce("CompProperties_AmmoUser")
    assert "Props.loadedAmmoBulkFactor" in ce("StatPart_LoadedAmmo")
    print("IL: UFHI adjustment fields, CE cast gate, tactical jobs, ammo switch and loaded bulk verified")

    shot = ce("ProjectileCE")
    position = shot.split("Vector3 ExactPosition", 1)[1].split("Vector3 ExactMinusLastPos", 1)[0]
    assert "value.InBounds(base.Map)" in position and "base.Position = exactPosition.ToIntVec3()" in position
    contact = shot.split("void InterceptProjectile(", 2)[1]
    assert contact.index("landed = true") < contact.index("if (destroyCompletely)") < contact.index("Destroy();")
    assert re.search(r"else\s*\{\s*Impact\(null\);", contact) and "Messages.Message" not in contact
    post_destroy = inspect(game, "-t", "RimWorld.CompExplosive").split("void PostDestroy(", 1)[1]
    assert post_destroy.index("!destroyedThroughDetonation") < post_destroy.index("Props.explodeOnDestroyed")
    ticks = inspect(game, "-t", "Verse.TickList")
    assert ticks.index("thing.Destroyed") < ticks.index("thing.DoTick()")

    # Verify each injection point against upstream IL, including the target
    # destroy call between the two self-destruct calls in DoIntercept.
    il = inspect(UFHI / "Assemblies/TurbojetBackpack.dll", "-il")
    methods = {}
    for segment in il.split(".method "):
        name = re.search(r"// end of method (\w+)::(\w+)", segment)
        if name:
            methods[name.groups()] = re.findall(r"IL_[0-9a-f]+: (.+)", segment)
    comp = "CompInterceptorSystem"
    missile = "Projectile_ActiveInterceptor"
    gate = "\n".join(methods[comp, "CompTick"])
    for member in ("get_Downed", "get_Drafted", "isActive", "IsHashIntervalTick", "TryFindAndIntercept"):
        assert "::" + member in gate, member
    scan = "\n".join(methods[comp, "TryFindAndIntercept"])
    for member in ("Verse.Projectile>::get_Count()", "Verse.Projectile>::GetEnumerator()",
                   "::PlayOneShot(", "::Roofed(", "::HostileTo("):
        assert scan.count(member) == 1, member
    launch = "\n".join(methods[comp, "LaunchInterceptor"])
    assert launch.count("Verse.LocalTargetInfo::.ctor(class ['Assembly-CSharp']Verse.Thing)") == 2
    assert launch.index("Verse.Projectile::Launch(") < launch.index("::SetInterceptTarget(")
    assign = "\n".join(methods[missile, "SetInterceptTarget"])
    assert assign.split("::targetProjectile", 1)[1].count("ldarg.1") == 3
    for method, reads in (("InitializeBezier", 4), ("Tick", 3), ("DoIntercept", 5)):
        ops = methods[missile, method]
        assert sum(op.endswith("::targetProjectile") for op in ops) == reads, method
    intercept = methods[missile, "DoIntercept"]
    assert not any("Messages::Message(" in op for op in intercept)
    assert next(i for i, op in enumerate(intercept) if "get_Destroyed" in op) < next(
        i for i, op in enumerate(intercept) if "::PlayOneShot(" in op)
    destroys = [i for i, op in enumerate(intercept) if "Verse.Thing::Destroy(" in op]
    assert len(destroys) == 3 and intercept[destroys[1] - 2].endswith("::targetProjectile")
    print("IL: NativeArms handlers, apparel launch and backpack scan, launch, tracking and contact verified")


def verify_heavy_loads(things):
    stats = index(CE / "Defs/Stats", "StatDef")
    capacity = float(stats["CarryBulk"].findtext("defaultBaseValue"))
    weight = float(stats["CarryWeight"].findtext("defaultBaseValue"))
    ammo = index(CE / "Defs/Ammo", "ThingDef")
    for name in ("KT_Rumbler", "KT_WLL"):
        bulk, _, size, _, supply = GUNS[name]
        mass = float(things[name].findtext("statBases/Mass"))
        shell = ammo[supply_def(supply)]
        round_mass = float(shell.findtext("statBases/Mass"))
        round_bulk = float(shell.findtext("statBases/Bulk"))
        assert mass + (size + 1) * round_mass <= weight and bulk + round_bulk <= capacity
        print(f"{name} loaded + {size} spare: {mass + 2 * size * round_mass:.2f} kg, "
              f"{bulk + size * round_bulk:.2f} bulk")


def verify_equipment(things):
    armor = things["KT_Powerarmor"]
    assert [(v.findtext("verbClass"), v.findtext("defaultProjectile")) for v in armor.find("verbs")] == [
        ("Verb_LaunchProjectileStatic", "Proj_120mm"), ("Verb_LaunchProjectileStatic", "Proj_plasmabullet")]
    reloadable = armor.find('comps/li[@Class="CompProperties_ApparelReloadable"]')
    assert [reloadable.findtext(k) for k in ("ammoDef", "maxCharges", "ammoCountPerCharge")] == ["Steel", "8", "25"]
    assert reloadable.findtext("baseReloadTicks") == "30"
    assert [v.findtext("range") for v in armor.find("verbs")] == ["70", "35"]
    plasma = things["Proj_plasmabullet"].find("projectile")
    assert [v.text for v in plasma.findall("stoppingPower")] == ["1.5"]
    assert plasma.findtext("preExplosionSpawnSingleThingDef") == "KT_Shell_EMP_small"
    assert things["KT_Shell_EMP_small"].findtext(".//explosiveDamageType") == "EMP"
    assert things["KT_Shell_EMP_small"].findtext(".//wickTicks") == "30~60"
    assert [plasma.findtext(k) for k in ("damageAmountBase", "explosionRadius", "armorPenetrationBase",
                                        "armorPenetrationBlunt")] == ["100", "3.5", "130", "40"]
    assert plasma.findtext("damageDef") == "KTBLUEBomb" and plasma.findtext("flyOverhead") == "false"
    for name, thing in things.items():
        if thing.get("ParentName") in RESTORE:
            assert thing.findtext("thingClass") == RESTORE[thing.get("ParentName")], name
            if thing.get("ParentName") == "BaseIncendiaryProjectile_KTarmor":
                assert thing.findtext("projectile/explosionDamageFalloff") == "false", name
    for name, ticks in (("TurbojetBackpack_Armed", "720"), ("TurbojetBackpack_kindseal", "480")):
        comp = things[name].find('comps/li[@Class="TurbojetBackpack.CompProperties_InterceptorSystem"]')
        assert comp.findtext("checkInterval") == ticks and comp.findtext("burstCount") == "1"
        assert comp.findtext("interceptorProjectileDef") == "Projectile_InterceptorMissile"
    missile = things["Projectile_InterceptorMissile"]
    assert missile.findtext("thingClass") == "TurbojetBackpack.Projectile_ActiveInterceptor"
    assert missile.findtext("projectile/speed") == "150"
    stage = things["KT_Bullet_Main_battlewalker_war_tramples"].find(".//multiexplosions/li")
    assert stage.findtext("onlyAntiHostile") == stage.findtext("explosionDamageFalloff") == "true"
    assert stage.findtext("armorPenetration") == "180"


def verify_shoulder_guards(patches):
    if DRAGOON.is_dir():
        assert ET.parse(DRAGOON.parent / "About/About.xml").findtext("packageId") == DRAGOON_ID
    operation, = [op for op in patches if any("Proj_203mm" in x.text for x in op.iter("xpath"))]
    assert operation.find("operations/li").get("MayRequire") == DRAGOON_ID
    # Minimal raw nodes also exercise the guards without a local Dragoon install.
    source = """<Defs>
      <ThingDef Name="BaseIncendiaryProjectile_KTarmor" ParentName="BaseGrenadeProjectile"/>
      <ThingDef ParentName="DMS_ModuleApparelAttachment">
        <defName>KTMD_Apparel_ShoulderCannon</defName>
        <verbs><li><verbClass>Verb_LaunchProjectileStatic</verbClass>
          <defaultProjectile>Proj_203mm</defaultProjectile></li></verbs>
      </ThingDef>
      <ThingDef ParentName="BaseIncendiaryProjectile_KTarmor">
        <defName>Proj_203mm</defName><projectile><damageDef>Bomb</damageDef></projectile>
      </ThingDef>
    </Defs>"""

    def check(root, expected, packages=(DRAGOON_ID,)):
        before = ET.tostring(root)
        checks = []
        apply(root, [operation], checks, False, packages)
        assert len(checks) == expected, checks
        after = ET.tostring(root)
        if not expected:
            assert after == before
        apply(root, [operation], checks, False, packages)
        assert len(checks) == expected and ET.tostring(root) == after

    check(ET.fromstring(source), 0, packages=("Aoba.DeadManSwitch.MobileDragoon",))
    for index in range(3):
        missing = ET.fromstring(source)
        missing.remove(missing[index])
        check(missing, 0)
        if index:
            duplicate = ET.fromstring(source)
            duplicate.append(deepcopy(duplicate[index]))
            check(duplicate, 0)
    for old, new in (("Verb_LaunchProjectileStatic", "Verb_Shoot"),
                     ("DMS_ModuleApparelAttachment", "OtherApparel"),
                     ("BaseGrenadeProjectile", "OtherBase"),
                     ('ParentName="BaseIncendiaryProjectile_KTarmor"', 'ParentName="OtherShell"'),
                     ("<projectile>", '<projectile Class="Other.Properties">'),
                     ("<damageDef>Bomb", "<damageDef>EMP"),
                     ("<defaultProjectile>Proj_203mm", "<defaultProjectile>Other")):
        check(ET.fromstring(source.replace(old, new)), 0)
    for cls, falloff in product((None, "Projectile_Explosive", "Other.Shell"), (None, "true", "false")):
        root = ET.fromstring(source)
        shell = root[-1]
        if cls:
            ET.SubElement(shell, "thingClass").text = cls
        if falloff:
            ET.SubElement(shell.find("projectile"), "explosionDamageFalloff").text = falloff
        check(root, 0 if cls == "Other.Shell" else (cls, falloff).count(None))
        assert shell.findtext("thingClass") == (cls or "Projectile_Explosive")
        assert shell.findtext("projectile/explosionDamageFalloff") == (
            falloff if cls == "Other.Shell" else falloff or "false")
    print("Shoulder: package, identity, upstream overrides and repeat application verified")


def verify_shoulder(things, original):
    apparel = things["KTMD_Apparel_ShoulderCannon"]
    verb = apparel.find("verbs/li")
    assert verb.findtext("verbClass") == "Verb_LaunchProjectileStatic"
    assert verb.findtext("defaultProjectile") == "Proj_203mm"
    assert [verb.findtext(k) for k in ("minRange", "range", "burstShotCount", "forcedMissRadius")] == [
        "35", "150", "2", "1.5"]
    reloadable = apparel.find('comps/li[@Class="CompProperties_ApparelReloadable"]')
    assert [reloadable.findtext(k) for k in ("ammoDef", "maxCharges", "ammoCountPerCharge", "baseReloadTicks")] == [
        "ComponentSpacer", "4", "1", "60"]
    shell = deepcopy(things["Proj_203mm"])
    assert shell.get("ParentName") == "BaseIncendiaryProjectile_KTarmor"
    # verify_equipment checks both overrides. All other fields must match upstream.
    shell.remove(shell.find("thingClass"))
    shell.find("projectile").remove(shell.find("projectile/explosionDamageFalloff"))
    assert ET.tostring(shell) == ET.tostring(original["Proj_203mm"])


def verify_payloads(things, original):
    # Only the first physical stage's penetration changes. Compare entire
    # extensions, including EMP, stun, explosion filters and post-effects.
    for name, ap in (("KT_FlyOver_Bomber_bullet", "135"), ("Bullet_OrbitalBombardment_Eden", "1200"),
                     ("KT_Main_battlewalker_EMPlauncher_BULLET", None),
                     ("KT_Bullet_Main_battlewalker_war_tramples", "180")):
        if name not in things:
            continue
        before = original[name]
        assert before.findtext("useHitPoints") == things[name].findtext("useHitPoints")
        extensions = deepcopy(before.find("modExtensions"))
        if ap:
            extensions.find(".//multiexplosions/li/armorPenetration").text = ap
        assert ET.tostring(extensions) == ET.tostring(things[name].find("modExtensions")), name


def verify(files, odyssey, moe, generic, dragoon, ufpc):
    root = ET.Element("Defs")
    folders = [UFHI / "Defs"]
    if odyssey:
        folders.append(UFHI / "Odyssey/Defs")
    if dragoon:
        folders.append(DRAGOON)
    if ufpc:
        folders.append(UFPC)
    for folder in folders:
        for path in folder.rglob("*.xml"):
            for node in ET.parse(path).getroot():
                if moe or node.get("MayRequire") != MOE:
                    root.append(node)

    guns = set(GUNS)
    rounds = ROUNDS.copy()
    if not moe:
        guns.remove("KT_MoeLotl_Gatling")
        del rounds["Bullet_KT_MoeLotl_Gatling"]
    if odyssey:
        rounds.update(ORBITAL)

    things = {d.findtext("defName"): d for d in root.findall("ThingDef") if d.find("defName") is not None}
    original = deepcopy(things)
    ammo = {d.findtext("defName"): d for d in ET.fromstring(files["Defs/Arms/Ammo.xml"])
            if moe or d.get("MayRequire") != MOE}
    root.extend(ammo.values())
    by_source = {d.findtext("defName") for folder in ("ThingDefs_Items", "ThingDefs_Races", "Ability")
                 for path in (UFHI / "Defs" / folder).glob("*.xml")
                 for d in ET.parse(path).getroot().findall("ThingDef")
                 if d.find("verbs/li/defaultProjectile") is not None and (moe or not d.get("MayRequire"))}
    expected = guns | MOUNTS.keys() | NATIVE | {"KT_Powerarmor"}
    assert by_source == expected, by_source ^ expected
    raw = ET.tostring(root, encoding="utf-8")
    checks = []
    packages = {DRAGOON_ID} if dragoon else set()
    for path in sorted(files):
        if path.startswith("Patches/Arms/"):
            apply(root, ET.fromstring(files[path]), checks, generic, packages)
    # Cross-check actual XPath 1.0 against upstream, independently of ElementTree's subset.
    for start in range(0, len(checks), 50):
        expr = " and ".join(checks[start:start + 50])
        result = subprocess.check_output(["xmllint", "--xpath", expr, "-"], input=raw)
        assert result.strip() == b"true", expr

    affected = {k for k in things if ET.tostring(original[k]) != ET.tostring(things[k])}
    if dragoon:
        verify_shoulder(things, original)
        affected.remove("Proj_203mm")
    assert affected == guns | MOUNTS.keys() | rounds.keys() | {"FreeElectronOrbitalLaserBeam"}
    verify_equipment(things)
    verify_payloads(things, original)
    camera_tails = ET.parse(ROOT / "game/Data/Core/Defs/SoundDefs/World_Oneshots_Tails.xml")
    valid = {sound.findtext("defName") for sound in camera_tails.findall("SoundDef")
             if any(v.text.lower() == "true" for v in sound.findall("subSounds/li/onCamera"))}
    assert {tail.text for tail in root.iter("soundCastTail")} <= valid
    flame = root.find('DamageDef[defName="FreeElectronLaserFlame"]')
    assert flame.findtext("armorCategory") == "Heat"
    assert flame.findtext('modExtensions/li[@Class="CombatExtended.DamageDefExtensionCE"]/isAmbientDamage') == "true"
    assert flame.findtext("defaultArmorPenetration") == things["FreeElectronOrbitalLaserBeam"].findtext("armorPenetration")
    # Direct explosions have no projectile. Guard the exact inputs used by
    # Blast and DirectDeflection, including the other user of the gas damage.
    ship = things["KT_Orbital_FirePower_Incoming"].find("skyfaller")
    assert ship.findtext("explosionDamage") == "KTBlueBomb_50P"
    assert float(ship.findtext("explosionRadius")) == 10
    damage = root.find('DamageDef[defName="KTBlueBomb_50P"]')
    parent = root.find(f'DamageDef[@Name="{damage.get("ParentName")}"]')
    assert float(parent.findtext("defaultDamage")) * float(ship.findtext("explosionDamageFactor")) == 750
    if odyssey:
        for name, radius, amount, ap in (("Area_bullet", 15, 1000, 400), ("Precision_Bullet", 2.5, 5000, 2000)):
            shell = root.find(f'UFHICHEOrbitalSupportLibrary.OrbitalWarheadDef[defName="UFHICHE_{name}"]')
            assert shell.find("projectileDef") is None and shell.findtext("damageDef") == "KT_SEALBomb_Super"
            assert float(shell.findtext("explosionRadius")) == radius and int(shell.findtext("damageAmount")) == amount
            assert float(shell.findtext("armorPenetration")) == ap
        gas = root.find('UFHICHEOrbitalSupportLibrary.OrbitalWarheadDef[defName="UFHICHE_Orbital_Narcotic_Bullet"]')
        assert gas.find("projectileDef") is None and gas.findtext("damageDef") == "KT_Narcotic_gas"
        assert float(gas.findtext("explosionRadius")) == 6 and int(gas.findtext("damageAmount")) == 2
        assert float(gas.findtext("armorPenetration")) == 65
        mortar = things["KTNarcotic_MORTAR_BULLET"].find("projectile")
        assert mortar.findtext("damageDef") == gas.findtext("damageDef")
        assert int(mortar.findtext("damageAmountBase")) == 5
    assert len(ammo) == len(guns) - 1
    for name in guns | MOUNTS.keys():
        weapon = things[name]
        bulk = weapon.findall("statBases/Bulk")
        assert len(bulk) == 1 and float(bulk[0].text) == (MOUNTS[name] if name in MOUNTS else GUNS[name][0])
        assert [ET.tostring(t) for t in weapon.findall("tools")] == [
            ET.tostring(t) for t in original[name].findall("tools")]
        assert weapon.find('weaponTags/li[.="Patched"]') is not None, name
        verb = weapon.find("verbs/li")
        assert verb.findtext("defaultProjectile") in rounds
        before = original[name].find("verbs/li")
        before.find("range").text = verb.findtext("range")
        if name == "KT_Main_battlewalker_war_tramples":
            assert before.findtext("soundCastTail") == before.findtext("soundCast") == "KTNONESOUND"
            before.remove(before.find("soundCastTail"))
        assert ET.tostring(before) == ET.tostring(verb), name
        users = weapon.findall('comps/li[@Class="CombatExtended.CompProperties_AmmoUser"]')
        if name in MOUNTS or name == "KT_Sniperknife":
            assert not users
            continue
        assert len(users) == 1
        assert int(users[0].findtext("magazineSize")) == GUNS[name][2] > 0
        assert users[0].findtext("loadedAmmoBulkFactor", "0") == "0"
        group = ammo.pop(users[0].findtext("ammoSet"))
        assert group.findtext("defName") == "UFHI_Arms_" + name
        assert group.findtext("isMortarAmmoSet", "false") == "false", name
        link = group.find("ammoTypes")
        assert len(link) == 1 and link[0].text == verb.findtext("defaultProjectile")
        supply = supply_def(GUNS[name][-1])
        assert link[0].tag == (GENERIC.get(supply, supply) if generic else supply)
        if name == "KT_Rumbler":
            assert link[0].tag == "Shell_HighExplosive"
            assert group.findtext('modExtensions/li[@Class="CombatExtended.GenericLabelExtension"]/genericLabel') == "mortar shell (HE)"
    assert not ammo

    for name, (sharp, blunt, *damage) in rounds.items():
        d = things[name]
        p = d.find("projectile")
        assert p.get("Class") == "UFHI.Arms.NativeRound"
        assert d.findtext("thingClass") == RESTORE.get(d.get("ParentName"), original[name].findtext("thingClass"))
        if sharp or blunt:
            assert float(p.findtext("armorPenetrationBase")) == (sharp or blunt)
            assert float(p.findtext("armorPenetrationSharp")) == sharp
            assert float(p.findtext("armorPenetrationBlunt")) == blunt
        if damage:
            assert int(p.findtext("damageAmountBase")) == damage[0]
        for child in d.findall(".//projectileDef"):
            assert child.text in rounds or (name == "KT_WLL_Bullet" and child.text == "KTLM_BULLET_Splinter")
    for gun in ("KT_SniperII", "KT_WLL"):
        assert things[gun].find('weaponTags/li[.="KT_weapon"]') is not None
        assert things[gun].findtext("verbs/li/defaultProjectile") == gun + "_Bullet"
    alternate = things["KT_SniperII"].findtext(".//alternativeProjectiles/li/projectile")
    assert things["KT_SniperII"].find("verbs/li").get("Class") == "SRA.VerbProperties_SRAMultiProjectile"
    assert alternate == "KT_SniperII_track_Bullet" and alternate in rounds
    assert things[alternate].findtext("projectile/damageAmountBase") == "400"
    for parent, count in (("KT_WLL_Bullet", "8"), ("KTLM_BULLET", "6")):
        child = things[parent].find(".//bulletLaunches/li")
        assert child.findtext("projectileDef") == "KTLM_BULLET_Splinter" and child.findtext("bulletCount") == count
    shared = things["KTLM_BULLET_Splinter"].find("projectile")
    assert [shared.findtext(k) for k in ("damageDef", "damageAmountBase", "explosionRadius")] == ["Bomb", "25", "1"]
    for carrier in root.findall("ThingDef"):
        if carrier.findtext("thingClass") == "SRA.FlyOver":
            payloads = [p.text for p in carrier.findall(".//projectileDef")]
            if carrier.findtext("defName") == "UFC_FlyOver_AX":
                # UFPC supplies its own cannon shell and reuses the UFHI rocket.
                assert payloads == ["UFC_Bullet_FlyOver_AX", "KT_Bullet_FlyOver_AX_rocket"]
                assert things[payloads[0]].findtext("thingClass") == "Projectile_Explosive"
                assert payloads[1] in rounds
            else:
                assert all(name in rounds for name in payloads)
    print(f"Odyssey={odyssey} MoeLotl={moe} GenericAmmo={generic} Dragoon={dragoon} UFPC={ufpc}: "
          f"{len(checks)} operations, {len(guns)} portable, {len(MOUNTS)} mounted, "
          f"{len(rounds)} native rounds, {int(dragoon)} shoulder projectile")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--generated", action="store_true", help="Inspect generated Arms XML in memory before writing")
    args = parser.parse_args()
    files = {}
    for name, tree in build().items():
        ET.indent(tree, space="  ")
        files[name] = ET.tostring(tree, encoding="utf-8", xml_declaration=True) + b"\n"
        if not args.generated:
            assert files[name] == (MOD / name).read_bytes(), name
    verify_shoulder_guards(ET.fromstring(files["Patches/Arms/Projectiles.xml"]))
    for parent, core, patch, changed in (
        ("BaseProjectileNeolithic", "RangedNeolithic", "Weapons_RangedNeolithic", "BulletCE"),
        ("BaseGrenadeProjectile", "RangedIndustrialGrenades", "Weapons_Grenades", "ProjectileCE_Explosive"),
    ):
        base = ET.parse(ROOT / f"game/Data/Core/Defs/ThingDefs_Misc/Weapons/{core}.xml")
        assert base.findtext(f'./ThingDef[@Name="{parent}"]/thingClass') in RESTORE.values()
        changes = ET.parse(CE / f"Patches/Core/ThingDefs_Misc/{patch}.xml")
        assert any(op.findtext("xpath") == f'Defs/ThingDef[@Name="{parent}"]/thingClass'
                   and op.findtext("value/thingClass") == "CombatExtended." + changed for op in changes.getroot())
    parents = ET.parse(UFHI / "Defs/ThingDefs_Items/KT_BaseWeapons.xml")
    assert parents.find('./ThingDef[@Name="BaseIncendiaryProjectile_KTarmor"]').get("ParentName") == "BaseGrenadeProjectile"
    shells = ET.parse(CE / "Defs/Ammo/Shell/81mmMortar.xml")
    mortar = shells.find('./CombatExtended.AmmoSetDef[defName="AmmoSet_81mmMortarShell"]')
    assert mortar.findtext("isMortarAmmoSet") == "true" and mortar.find("similarTo") is None
    assert mortar.findtext("ammoTypes/Shell_HighExplosive") == "Bullet_81mmMortarShell_HE"
    assert shells.findtext('./ThingDef[defName="Shell_HighExplosive"]/detonateProjectile') == "Bullet_81mmMortarShell_HE"
    weapons = index(UFHI / "Defs", "ThingDef")
    verify_native(weapons)
    verify_heavy_loads(weapons)
    verify_assemblies()
    switches = (False, True)
    for options in product(switches, switches, switches, switches if DRAGOON.is_dir() else (False,),
                           switches if UFPC.is_dir() else (False,)):
        verify(files, *options)
