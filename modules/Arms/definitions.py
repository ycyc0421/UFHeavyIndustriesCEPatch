"""Generate or verify only Arms XML, offline. Run without arguments to check."""
import argparse
from collections import defaultdict
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
UFHI = ROOT / "upstream/UFHI/1.7"
CE = ROOT / "upstream/CombatExtended"
MOD = ROOT / "mod"
MOE = "fxz.moelotlzombie.update"
DRAGOON_ID = "KindSeal.MobileDragoon"

# Bulk, range, magazine, reload seconds, CE supply. Native verbs select projectiles.
LASER = "LaserChargePack"
GUNS = {
    "KT_Mininggun": (10, 18, 12, 4, LASER),
    "KT_LMG": (9, 64, 120, 4.5, LASER),
    "KT_HMG": (14, 80, 180, 6, LASER),
    "KT_Sniper": (10, 140, 10, 4.5, LASER),
    "KT_WLL": (12.5, 90, 4, 5, "50mmRocket_HE"),
    "KT_MG142D": (16, 65, 100, 5, "6x24mmCharged"),
    "KT_HEAVYLASERCANNON": (15, 90, 6, 6, LASER),
    "KT_DoomLauncher": (22, 70, 1, 6, "ChargedRocket"),
    "KT_Boltgun": (10, 62, 24, 4.5, "20x42mm_APHE"),
    "KT_Tranquilizer": (9, 39, 50, 4, "Dart_Venom"),
    "KT_SealMG": (20, 88, 64, 6, "8x35mmCharged_AP"),
    "KT_SPEAR": (10, 75, 12, 4, LASER),
    "KTLaserArraygun": (10, 30, 90, 5, LASER),
    "KT_WSGW": (35, 500, 1, 6, "ChargedRocket_BB"),
    "KT_BoltgunP": (12, 85, 12, 4.5, "25x40mmGrenade_HE"),
    "KT_Special_SMG": (4, 55, 60, 3.5, "6x24mmCharged"),
    "KT_Bow_Great": (5, 50, 80, 4, "GreatArrow_Steel"),
    "KT_SKGUN": (12, 65, 45, 5, LASER),
    "KT_Assassingun": (3, 16, 2, 3, "12Gauge_Slug"),
    "KT_101Rifle": (7, 120, 8, 4, "8x35mmCharged_AP"),
    "KT_Rumbler": (11.5, 110, 3, 5, "Shell_HighExplosive"),
    "KT_SniperII": (10, 500, 6, 5, "8x35mmCharged_AP"),
    "KT_Sniperknife": (1, 40, 0, 0, None),
    "KT_LaserDMR": (10, 100, 36, 4.5, LASER),
    "KT_MoeLotl_Gatling": (16, 55, 100, 4, LASER),
}

# Bulk of the weapon itself. The auxiliary render-only mounts have nominal
# mass 0.1 or 0. Their carrier already accounts for the assembly.
MOUNTS = {
    "KT_AG_TANK_Turret": 40,
    "KT_AG_TANK_turret_AAGUN": 32,
    "KT_AG_TANK_turret_Rocket": 36,
    "KT_AG_TANK_LMG": 12,
    "KT_BIO_CATGIRL_Machinegun": 12,
    "KT_BIO_CATGIRL_ghost_turret": 0.1,
    "KT_Drone_Ghost_gun": 6,
    "KT_Main_battlewalker_main_gun": 60,
    "KT_Main_battlewalker_machinegun": 14,
    "KT_Main_battlewalker_EMPlauncher": 16,
    "KT_Main_battlewalker_war_tramples": 0,
    "KT_Battle_walker_main_autogun": 42,
    "KT_Battle_walker_main_gatling_gun": 48,
    "KT_JETPACK_TURRET_GUN": 0.1,
}

# (sharp, blunt, optional revised damage). CE patches the Bomb parent to Blunt.
# For SRA, only the named health-damage explosion is adjusted, including when
# the projectile's display damage type is EMP. Keep all rider effects separate.
ROUNDS = {
    "Bullet_KT_Mininggun": (65, 25),
    "Bullet_KT_HMG": (99, 24, 28),  # both MG-12 and MG-85 use this Def
    "Bullet_KT_Sniper": (125, 36, 76),
    "KT_WLL_Bullet": (0, 40),
    "KT_MG142D_Bullet": (72, 20, 15),
    "Bullet_KT_HEAVYLASERCANNON": (135, 55, 150),
    "Bullet_KT_DoomLauncher": (0, 1000),
    "Bullet_KT_Boltgun": (0, 28),
    "Bullet_KT_Tranquilizer": (0, 0),
    "KT_Bullet_SealMG": (150, 55, 60),
    "Bullet_KT_SPEAR": (130, 46, 120),
    "Bullet_KTLaserArraygun": (105, 19, 24),
    "Bullet_KT_WSGW": (0, 180),
    "Bullet_KT_BoltgunP": (0, 42),
    "KT_Bullet_Special_SMG": (85, 21, 25),
    "KT_Super_Arrow_Great": (70, 22, 20),
    "Bullet_KT_SKGUN": (125, 36, 78),
    "KT_Bullet_Assassingun": (180, 85),
    "KT_Bullet_101Rifle": (125, 55),
    "Bullet_KT_Rumbler": (0, 48),
    "KT_SniperII_Bullet": (0, 80),
    "KT_SniperII_track_Bullet": (155, 85),
    "KT_Bullet_Sniperknife": (110, 45),
    "Bullet_KT_LaserDMR": (120, 32, 72),
    "Bullet_KT_MoeLotl_Gatling": (40, 12, 8),
    "KT_Bullet_AG_TANK_Turret": (0, 58),
    "KT_Bullet_AG_TANK_Turret_AAGUN": (100, 40, 42),
    "KT_Bullet_AG_TANK_Turret_Rocket": (0, 32),
    "KT_Bullet_AG_TANK_LMG": (60, 19, 24),
    "KT_Bullet_BIO_CATGIRL_Machinegun": (95, 32, 30),
    "KT_Bullet_BIO_CATGIRL_ghost_turret": (60, 16, 19),
    "KT_Bullet_Drone_Ghost": (45, 12, 14),
    "KT_Bullet_Main_battlewalker_main_gun": (0, 120),
    "KT_Bullet_Main_battlewalker_machinegunn": (85, 30, 36),
    "KT_Main_battlewalker_EMPlauncher_BULLET": (0, 0),
    "KT_Bullet_Main_battlewalker_war_tramples": (180, 200),
    "KT_Bullet_Battle_walker_main_autogun": (0, 34),
    "KT_Bullet_Battle_walker_main_gatling_gun": (115, 45, 48),
    "KT_JETPACK_TURRET_Bullet": (90, 32),
    "Projectile_BezierMissile": (0, 72),
    "Proj_120mm": (0, 100),
    "Proj_plasmabullet": (130, 40),
    "Proj_KT_AGT_AP": (225, 180),
    "Proj_kt_doommissile": (0, 720),
    "KT_Bullet_FlyOver_Supportship": (0, 75),
    "KT_Bullet_FlyOver_Supportship_tiny": (0, 25),
    "KT_FlyOver_Bomber_bullet": (135, 100),
    "KT_Bullet_FlyOver_AX": (0, 40),
    "KT_Bullet_FlyOver_AX_rocket": (120, 80),
    "KT_Bullet_FlyOver_AX_5000KG": (300, 3200),
}

ORBITAL = {
    "Bullet_OrbitalBombardment_Eden": (0, 1200),
    "Bullet_OrbitalBombardment_gas_Eden": (60, 40),
    "Bullet_Orbital_missile_Eden": (0, 48000),
    "Bullet_Orbital_missile_Psychickiller": (200, 10),
    "Bullet_Orbital_missile_Eden_I": (250, 600),
    "Bullet_Orbital_missile_Eden_II": (210, 400),
    "Bullet_Orbital_missile_Eden_III": (180, 320),
}

# Splash on multi-explosive beams has its own damage category and AP.
BEAM_SPLASH = {
    "Bullet_KT_Sniper": 72,
    "Bullet_KT_SPEAR": 25,
    "Bullet_KT_HEAVYLASERCANNON": 95,
}
RESTORE = {
    "BaseIncendiaryProjectile_KTarmor": "Projectile_Explosive",
    "BaseProjectileNeolithic": "Bullet",
}


def index(folder, tag):
    defs = {}
    for path in folder.rglob("*.xml"):
        for node in ET.parse(path).getroot().findall(tag):
            name = node.findtext("defName")
            if name:
                assert name not in defs, (path, name)
                defs[name] = node
    return defs


def group_xpath(names):
    return "Defs/ThingDef[" + " or ".join(f'defName="{name}"' for name in names) + "]"


class Patch:
    def __init__(self, root, operation="Operation"):
        self.root = root
        self.operation = operation
        self.groups = defaultdict(list)

    def conditional(self, xpath, *, may_require=None):
        if may_require:
            # 1.7 filters MayRequire on List<PatchOperation> entries in
            # DirectXmlToObject.ListFromXml, not on top-level Operations.
            sequence = ET.SubElement(self.root, self.operation, Class="PatchOperationSequence")
            check = ET.SubElement(ET.SubElement(sequence, "operations"), "li",
                                  Class="PatchOperationConditional", MayRequire=may_require)
        else:
            check = ET.SubElement(self.root, self.operation, Class="PatchOperationConditional")
        ET.SubElement(check, "xpath").text = xpath
        match = ET.SubElement(check, "match", Class="PatchOperationSequence")
        return Patch(ET.SubElement(match, "operations"), "li")

    def change(self, action, xpath, value):
        op = ET.SubElement(self.root, self.operation, Class="PatchOperation" + action)
        ET.SubElement(op, "xpath").text = xpath
        ET.SubElement(op, "value").append(ET.fromstring(value))

    def remove(self, xpath):
        op = ET.SubElement(self.root, self.operation, Class="PatchOperationRemove")
        ET.SubElement(op, "xpath").text = xpath

    def collect(self, name, action, path, value):
        self.groups[action, path, value].append(name)

    def flush(self):
        for (action, path, value), names in self.groups.items():
            for start in range(0, len(names), 4):
                xpath = group_xpath(names[start:start + 4]) + path
                if action == "Class":
                    op = ET.SubElement(self.root, self.operation, Class="PatchOperationAttributeSet")
                    ET.SubElement(op, "xpath").text = xpath
                    ET.SubElement(op, "attribute").text = "Class"
                    ET.SubElement(op, "value").text = value
                else:
                    self.change(action, xpath, value)


def supply_def(ammo):
    return ammo if ammo.startswith("Shell_") else "Ammo_" + ammo


def generic_supplies(supplies):
    # CE hides the original cartridges of sets with similarTo. Follow its
    # ammoClass lookup, without relabelling UFHI's own projectile definitions.
    sets = index(CE / "Defs/Ammo", "CombatExtended.AmmoSetDef")
    used = {supply_def(row[-1]) for row in GUNS.values() if row[-1]}
    replacements = {}
    for group in sets.values():
        parent = group.findtext("similarTo")
        if not parent:
            continue
        for link in group.findall("ammoTypes/*"):
            if link.tag not in used:
                continue
            kind = supplies[link.tag].findtext("ammoClass")
            target = next(x.tag for x in sets[parent].findall("ammoTypes/*")
                          if supplies[x.tag].findtext("ammoClass") == kind)
            assert replacements.setdefault(link.tag, target) == target
    return replacements


def guns(patch, defs, supplies, sets):
    optional = patch.conditional(group_xpath(["KT_MoeLotl_Gatling"]))
    generic = ET.SubElement(patch.root, "Operation", Class="CombatExtended.PatchOperationSettingsConditional")
    ET.SubElement(generic, "settingName").text = "genericAmmo"
    match = ET.SubElement(generic, "match", Class="PatchOperationSequence")
    generic_patch = Patch(ET.SubElement(match, "operations"), "li")
    replacements = generic_supplies(supplies)
    used = set()
    for name in sorted(GUNS.keys() | MOUNTS.keys()):
        gun = defs[name]
        verb = gun.find("verbs/li")
        projectile = verb.findtext("defaultProjectile")
        assert projectile in ROUNDS and len(gun.find("verbs")) == 1, name
        used.add(projectile)
        assert gun.get("MayRequire") == (MOE if name == "KT_MoeLotl_Gatling" else None)
        target = optional if gun.get("MayRequire") else patch
        if gun.find("weaponTags") is None:
            target.collect(name, "Add", "", "<weaponTags><li>Patched</li></weaponTags>")
        else:
            target.collect(name, "Add", "/weaponTags", "<li>Patched</li>")
        bulk = MOUNTS[name] if name in MOUNTS else GUNS[name][0]
        assert gun.find("statBases") is not None and gun.find("statBases/Bulk") is None
        target.collect(name, "Add", "/statBases", f"<Bulk>{bulk}</Bulk>")
        if name in MOUNTS:
            continue
        _, distance, count, seconds, ammo = GUNS[name]
        if float(verb.findtext("range")) != distance:
            target.collect(name, "Replace", "/verbs/li/range", f"<range>{distance}</range>")
        if not ammo:
            assert verb.findtext("verbClass") == "Verb_ShootOneUse"
            continue
        assert verb.findtext("verbClass") in (
            "Verb_Shoot", "SRA.Verb_ShootSustained", "SRA.Verb_ShootWithOffset")
        assert int(verb.findtext("additionalProjectilesPerShot", "0")) == 0
        assert count % int(verb.findtext("burstShotCount", "1")) == 0
        cartridge = supply_def(ammo)
        assert supplies[cartridge].get("Class") == "CombatExtended.AmmoDef"
        set_name = "UFHI_Arms_" + name
        group = ET.SubElement(sets, "CombatExtended.AmmoSetDef")
        if gun.get("MayRequire"):
            group.set("MayRequire", MOE)
        ET.SubElement(group, "defName").text = set_name
        ET.SubElement(group, "label").text = supplies[cartridge].findtext("label")
        ET.SubElement(ET.SubElement(group, "ammoTypes"), cartridge).text = projectile
        if name == "KT_Rumbler":
            # Portable magazines follow EnableAmmoSystem even with a mortar supply.
            # CE keeps this same 81 mm supply in both modes and changes its display name.
            extension = ET.SubElement(ET.SubElement(group, "modExtensions"), "li",
                                      Class="CombatExtended.GenericLabelExtension")
            ET.SubElement(extension, "genericLabel").text = supplies[cartridge].findtext(
                'modExtensions/li[@Class="CombatExtended.GenericLabelExtension"]/genericLabel')
        if cartridge in replacements:
            replace = replacements[cartridge]
            path = f'Defs/CombatExtended.AmmoSetDef[defName="{set_name}"]'
            generic_patch.change("Replace", path + "/ammoTypes",
                                 f"<ammoTypes><{replace}>{projectile}</{replace}></ammoTypes>")
            label = ET.Element("label")
            label.text = supplies[replace].findtext("label")
            generic_patch.change("Replace", path + "/label", ET.tostring(label, encoding="unicode"))
        comp = ('<li Class="CombatExtended.CompProperties_AmmoUser">'
                f'<ammoSet>{set_name}</ammoSet><magazineSize>{count}</magazineSize>'
                f'<reloadTime>{seconds}</reloadTime></li>')
        if gun.find("comps") is None:
            target.collect(name, "Add", "", f"<comps>{comp}</comps>")
        else:
            target.collect(name, "Add", "/comps", comp)
    optional.flush()
    assert used | {"KT_SniperII_track_Bullet"} == {
        name for name in ROUNDS if not name.startswith(("Proj_", "KT_FlyOver_", "KT_Bullet_FlyOver_", "Projectile_"))
    }


def rounds(patch, defs, rows):
    for name, (sharp, blunt, *damage) in rows.items():
        node = defs[name]
        props = node.find("projectile")
        assert props.get("Class") is None and props.find("damageAmountBase") is not None
        patch.collect(name, "Class", "/projectile", "UFHI.Arms.NativeRound")
        original = RESTORE.get(node.get("ParentName"))
        if original:
            assert node.find("thingClass") is None
            patch.collect(name, "Add", "", f"<thingClass>{original}</thingClass>")
            if original == "Projectile_Explosive":
                patch.collect(name, "Add", "/projectile",
                              "<explosionDamageFalloff>false</explosionDamageFalloff>")
        if damage:
            patch.collect(name, "Replace", "/projectile/damageAmountBase",
                          f"<damageAmountBase>{damage[0]}</damageAmountBase>")
        if sharp or blunt:
            ap = sharp or blunt
            field = "armorPenetrationBase"
            value = f"<{field}>{ap}</{field}>"
            if props.find(field) is None:
                patch.collect(name, "Add", "/projectile", value)
            else:
                patch.collect(name, "Replace", "/projectile/" + field, value)
            for kind, level in (("Sharp", sharp), ("Blunt", blunt)):
                patch.collect(name, "Add", "/projectile",
                              f"<armorPenetration{kind}>{level}</armorPenetration{kind}>")
        for path in ("multiexplosions", "MultiExplosive_Beams"):
            base = f"modExtensions/li/{path}/li"
            for blast in node.findall(base):
                kind = blast.findtext("damageDef")
                if kind in {"EMP", "Stun", "ToxGas", "KT_ToxGas"}:
                    continue
                assert blast.find("armorPenetration") is not None, name
                pen = BEAM_SPLASH.get(name, sharp or blunt)
                patch.collect(name, "Replace", f'/{base}[damageDef="{kind}"]/armorPenetration',
                              f"<armorPenetration>{pen}</armorPenetration>")


def shoulder_cannon(patch):
    # The optional package can be present with older or conflicting definitions.
    # Resolve the verb and its shell uniquely before adding either missing field.
    apparel = group_xpath(["KTMD_Apparel_ShoulderCannon"])
    shell = group_xpath(["Proj_203mm"])
    parent = 'ThingDef[@Name="BaseIncendiaryProjectile_KTarmor"][@ParentName="BaseGrenadeProjectile"]'
    shoulder = patch.conditional(
        apparel + '[last()=1][@ParentName="DMS_ModuleApparelAttachment"]'
        '/verbs/li[verbClass="Verb_LaunchProjectileStatic"]'
        '/defaultProjectile[.="Proj_203mm"]', may_require=DRAGOON_ID)
    linked = shoulder.conditional(
        shell + '[last()=1][@ParentName="BaseIncendiaryProjectile_KTarmor"]'
        f'[../{parent}[not(thingClass)]]'
        '[not(thingClass) or thingClass="Projectile_Explosive" or thingClass="Verse.Projectile_Explosive"]'
        '[count(projectile)=1]/projectile[not(@Class)][damageDef="Bomb"]')
    linked.conditional(shell + "[not(thingClass)]").change(
        "Add", shell, "<thingClass>Projectile_Explosive</thingClass>")
    linked.conditional(shell + f"[not(../{parent}/projectile/explosionDamageFalloff)]"
                       "/projectile[not(explosionDamageFalloff)]").change(
        "Add", shell + "/projectile", "<explosionDamageFalloff>false</explosionDamageFalloff>")


def build():
    defs = index(UFHI / "Defs", "ThingDef")
    ammo = index(CE / "Defs/Ammo", "ThingDef")
    sets = ET.Element("Defs")
    weapons = Patch(ET.Element("Patch"))
    guns(weapons, defs, ammo, sets)
    weapons.flush()
    # TryCastNextBurstShot plays only the tail on camera. The shared silent
    # sound has map subsounds and is valid for the cast and explosion.
    tail = group_xpath(["KT_Main_battlewalker_war_tramples"]) + '/verbs/li/soundCastTail[.="KTNONESOUND"]'
    weapons.conditional(tail).remove(tail)

    projectiles = Patch(ET.Element("Patch"))
    # UFHI declares the field twice. Keep the final explicit value (1.5).
    assert [v.text for v in defs["Proj_plasmabullet"].findall("projectile/stoppingPower")] == ["5", "1.5"]
    projectiles.remove(group_xpath(["Proj_plasmabullet"]) + "/projectile/stoppingPower[1]")
    regular = ROUNDS.copy()
    rune = "Bullet_KT_MoeLotl_Gatling"
    optional = projectiles.conditional(group_xpath(["KT_MoeLotl_Gatling"]))
    rounds(optional, defs, {rune: regular.pop(rune)})
    optional.flush()
    rounds(projectiles, defs, regular)
    projectiles.flush()

    shoulder_cannon(projectiles)

    support = Patch(ET.Element("Patch"))
    # Heat alone does not enable CE's ambient formula.
    support.change("Add", 'Defs/DamageDef[defName="FreeElectronLaserFlame"]',
                   '<modExtensions><li Class="CombatExtended.DamageDefExtensionCE">'
                   '<isAmbientDamage>true</isAmbientDamage>'
                   '<canCauseWallFragmentation>false</canCauseWallFragmentation></li></modExtensions>')
    support.change("Replace", 'Defs/DamageDef[defName="FreeElectronLaserFlame"]/defaultArmorPenetration',
                   "<defaultArmorPenetration>1.5</defaultArmorPenetration>")
    support.change("Replace", group_xpath(["FreeElectronOrbitalLaserBeam"]) + "/armorPenetration",
                   "<armorPenetration>1.5</armorPenetration>")
    warhead = "UFHICHEOrbitalSupportLibrary.OrbitalWarheadDef"
    optional = support.conditional('Defs/' + warhead + '[defName="UFHICHE_Area_bullet"]')
    directory = UFHI / "Odyssey/Defs"
    warheads = index(directory, warhead)
    for name, ap in (("UFHICHE_HeavyHE", 400), ("UFHICHE_Area_bullet", 400),
                     ("UFHICHE_Precision_Bullet", 2000), ("UFHICHE_Orbital_Narcotic_Bullet", 65)):
        assert warheads[name].find("armorPenetration") is not None
        optional.change("Replace", f'Defs/{warhead}[defName="{name}"]/armorPenetration',
                        f"<armorPenetration>{ap}</armorPenetration>")
    rounds(optional, index(directory, "ThingDef"), ORBITAL)
    optional.flush()
    return {
        "Defs/Arms/Ammo.xml": sets,
        "Patches/Arms/Weapons.xml": weapons.root,
        "Patches/Arms/Projectiles.xml": projectiles.root,
        "Patches/Arms/Support.xml": support.root,
    }


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write", action="store_true")
    args = parser.parse_args()
    for filename, root in build().items():
        ET.indent(root, space="  ")
        data = ET.tostring(root, encoding="utf-8", xml_declaration=True) + b"\n"
        path = MOD / filename
        if args.write:
            if not path.exists() or path.read_bytes() != data:
                path.write_bytes(data)
        elif path.read_bytes() != data:
            raise SystemExit(f"Out of date: {filename}")
        print(filename, len(root), "top-level entries")
