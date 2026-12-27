"""Generate only this module's CE data. Native verbs and projectile classes stay upstream."""
from dataclasses import dataclass
from pathlib import Path
from xml.etree import ElementTree as ET
import sys

PATCH = Path('mod/Patches/UFHICE_NativeArms.xml')
AMMO = Path('mod/Defs/UFHICE_NativeAmmo.xml')
LABELS = {
    'LaserChargePack': 'laser charge pack',
    'PlasmaCellPistol': 'plasma pistol cell',
    'PlasmaCellRifle': 'plasma rifle cell',
    'PlasmaCellHeavy': 'heavy plasma cell',
    '8mmRailgun_Sabot': '8 mm railgun sabot',
}


@dataclass(frozen=True)
class Gun:
    name: str
    shot: str
    sharp: int
    blunt: int
    bulk: int = 0
    ammo: str = ''
    capacity: int = 0
    reload: float = 0
    damage: int = 0
    reach: int = 0


# Energy cells and magazines apply to portable, reloadable guns only.
# A zero sharp value denotes native Bomb (Blunt under CE).
GUNS = (
    Gun('KT_Pistol', 'Bullet_KT_Pistol', 60, 14, 2, 'LaserChargePack', 60, 3, 14, 26),
    Gun('KT_SMG', 'Bullet_KT_SMG', 60, 14, 3, 'LaserChargePack', 90, 3.5, 10, 32),
    Gun('KT_HSMG', 'Bullet_KT_HSMG', 75, 20, 4, 'LaserChargePack', 75, 4, 19, 34),
    Gun('KT_AR', 'Bullet_KT_AR', 90, 18, 6, 'LaserChargePack', 90, 4, 21, 55),
    Gun('KT_Plasma_Pistol', 'Bullet_KT_Plasma_Pistol', 100, 60, 4, 'PlasmaCellPistol', 12, 3),
    Gun('KT_Plasmagun', 'Bullet_KT_Plasmagun', 140, 40, 8, 'PlasmaCellRifle', 24, 4),
    Gun('KT_Splitter_Gun', 'KT_Bullet_Splitter_Gun', 150, 120, 12, 'PlasmaCellHeavy', 4, 5),
    Gun('KT_HPLASMA', 'KT_HPLASMA_Bullet', 85, 24, 16, 'PlasmaCellRifle', 90, 5),
    Gun('KT_HPLASMA_Grenade', 'KT_HPLASMA_Bullet_II', 120, 80, 16, 'PlasmaCellHeavy', 6, 5),
    Gun('KT_SealRailgun', 'KT_Bullet_SealRailgun', 0, 1000, 18, '8mmRailgun_Sabot', 6, 5),
    Gun('KT_Analnail', 'Bullet_ElectromagneticCannon', 0, 1000, 24),
    Gun('KT_BIO_CATGIRL_Grenadelauncher', 'KT_Bullet_BIO_CATGIRL_Grenadelauncher', 120, 90, 12),
    Gun('KT_BIO_CATGIRL_Railgun', 'KT_Bullet_BIO_CATGIRL_Railgun', 200, 160, 14),
    Gun('Gun_KTPLASMAAC', 'Bullet_KTPLASMAAC', 95, 32),
    Gun('Gun_KTPLASMACANNON', 'Bullet_KTPLASMACANNON', 100, 160),
    Gun('Gun_KTRAILAUTOGUN', 'Bullet_KTRAILAUTOGUN', 150, 260),
    Gun('Gun_KTRAILGUN', 'Bullet_KTRAILGUN', 200, 400),
    Gun('Gun_KTMEGARAILCANNON', 'Bullet_KTMEGARAILCANNON', 0, 1000),
    Gun('Gun_ElectromagneticCannon', 'Bullet_ElectromagneticCannon', 0, 1000),
)

# SRA reads KTBLUEBomb penetration from individual stages. EMP stages have
# their own penetration and hostility filters. Never create additional stages.
PLASMA = {
    'Bullet_KT_Plasma_Pistol': 100,
    'Bullet_KT_Plasmagun': 140,
    'KT_Bullet_Splitter_Gun': 150,
    'KT_Bullet_Splitter_Gun_bulletLaunches': 120,
    'KT_HPLASMA_Bullet_II': 120,
    'KT_HPLASMA_Bullet_II_bulletLaunches': 80,
    'KT_Bullet_BIO_CATGIRL_Grenadelauncher': 120,
    'Bullet_KTPLASMACANNON': 100,
}

# Fragment blunt AP follows its own base health damage. These are still
# SRA multi-explosives, including the splitter also used by the proton turret.
CHILD_BLUNT = {
    'KT_Bullet_Splitter_Gun_bulletLaunches': 80,
    'KT_HPLASMA_Bullet_II_bulletLaunches': 50,
}


def field(parent, key, value):
    ET.SubElement(parent, key).text = str(value)


def operation(root, kind, name, path):
    node = ET.SubElement(root, 'Operation', Class='PatchOperation' + kind)
    field(node, 'xpath', f'Defs/ThingDef[defName="{name}"]/{path}')
    return node


def replace(root, name, path, value):
    node = operation(root, 'Replace', name, path)
    field(ET.SubElement(node, 'value'), path.split('/')[-1], value)


def add(root, name, path):
    return ET.SubElement(operation(root, 'Add', name, path), 'value')


def penetration(patch, shot, sharp, blunt):
    node = operation(patch, 'AttributeSet', shot, 'projectile')
    field(node, 'attribute', 'Class')
    field(node, 'value', 'UFHICE.NativeArms.NativeShot')
    fields = add(patch, shot, 'projectile')
    field(fields, 'armorPenetrationSharp', sharp)
    field(fields, 'armorPenetrationBlunt', blunt)


def generate():
    patch = ET.Element('Patch')
    sets = ET.Element('Defs')
    shots = {}
    for gun in GUNS:
        if gun.bulk:
            field(add(patch, gun.name, 'statBases'), 'Bulk', gun.bulk)
        if gun.reach:
            replace(patch, gun.name, 'verbs/li/range', gun.reach)
        if gun.ammo:
            name = 'UFHICE_Set_' + gun.name
            ammo_set = ET.SubElement(sets, 'CombatExtended.AmmoSetDef')
            field(ammo_set, 'defName', name)
            field(ammo_set, 'label', LABELS[gun.ammo])
            field(ET.SubElement(ammo_set, 'ammoTypes'), 'Ammo_' + gun.ammo, gun.shot)
            comp = ET.SubElement(add(patch, gun.name, 'comps'), 'li', Class='UFHICE.NativeArms.Magazine')
            field(comp, 'ammoSet', name)
            field(comp, 'magazineSize', gun.capacity)
            field(comp, 'reloadTime', gun.reload)
        if gun.shot in shots:
            assert shots[gun.shot] == (gun.sharp, gun.blunt, gun.damage)
            continue
        shots[gun.shot] = (gun.sharp, gun.blunt, gun.damage)
        penetration(patch, gun.shot, gun.sharp, gun.blunt)
        replace(patch, gun.shot, 'projectile/armorPenetrationBase', gun.sharp or gun.blunt)
        if gun.damage:
            replace(patch, gun.shot, 'projectile/damageAmountBase', gun.damage)

    for shot, ap in PLASMA.items():
        if shot in CHILD_BLUNT:
            penetration(patch, shot, ap, CHILD_BLUNT[shot])
        path = ('modExtensions/li[@Class="SRA.MultiExplosiveExtension"]/multiexplosions/'
                'li[damageDef="KTBLUEBomb"]/armorPenetration')
        replace(patch, shot, path, ap)
    for path, root in [(PATCH, patch), (AMMO, sets)]:
        ET.indent(root, space='  ')
        yield path, ET.tostring(root, encoding='utf-8', xml_declaration=True) + b'\n'


if __name__ == '__main__':
    output = Path(sys.argv[1])
    for path, data in generate():
        (output / path).parent.mkdir(parents=True, exist_ok=True)
        (output / path).write_bytes(data)
