"""Verify the native arms module against local input XML without running the game."""
import subprocess
import sys
from copy import deepcopy
from hashlib import sha256
from pathlib import Path
from xml.etree import ElementTree as ET

sys.dont_write_bytecode = True
from native_arms import AMMO, PATCH, GUNS, PLASMA, CHILD_BLUNT, generate

root = Path(__file__).resolve().parents[1]
uf = root / 'upstream/UFHI/1.7/Defs'
workshop = Path.home() / '.local/share/Steam/steamapps/workshop/content/294100'


def read(path):
    return ET.parse(path).getroot()


def index(nodes):
    result = {}
    for node in nodes:
        name = node.findtext('defName')
        if name:
            assert name not in result, name
            result[name] = node
    return result


def check_il(native_dll):
    """Inspect the pinned dependencies and emitted calls without loading the mod."""
    def inspect(path, *options):
        return subprocess.check_output([
            'ilspycmd', '--disable-updatecheck', '-r', str(root / 'game'), *options, str(path)
        ], text=True)

    sra = workshop / '3565275325/1.7/Assemblies/SRALib.dll'
    ect = uf.parent / 'Assemblies/ElectromagneticCannon.dll'
    worker = inspect(sra, '-t', 'SRA.DamageWorker_AddInjury_NoDamageFactor')
    assert 'class DamageWorker_AddInjury_NoDamageFactor : DamageWorker\n' in worker
    assert 'void ApplyDamageToPart(DamageInfo dinfo, Pawn pawn, DamageResult result)' in worker
    assert worker.count('ArmorUtility.GetPostArmorDamage(') == 1
    multi = inspect(sra, '-t', 'SRA.Projectile_MultiExplosive')
    assert 'projectile.Launch(launcher,' in multi and 'preventFriendlyFire: false, equipment)' in multi
    assert 'ThingDef projectile = def;' in multi and 'ThingDef projectile2 = def;' in multi
    explode = multi.split('void Explode()', 1)[1].split('private void ExecuteExplosion', 1)[0]
    assert explode.index('ExecuteExplosion(') < explode.index('LaunchAdditionalBullets(') < explode.rindex('Destroy();')
    assert 'DoExplosion(' not in explode and 'base.Impact(' not in multi
    payload = inspect(sra, '-t', 'SRA.MultiExplosiveExtension')
    assert 'multiexplosions = new List<MultiExplosionProperties>();' in payload
    assert 'bulletLaunches = new List<BulletLaunchProperties>();' in payload
    game = root / 'game/Assembly-CSharp.dll'
    flight = inspect(game, '-t', 'Verse.Projectile')
    assert flight.index('.CheckIntercept(this,') < flight.index('Impact(null, blockedByShield: true)')
    shield = inspect(game, '-t', 'RimWorld.CompProjectileInterceptor')
    assert 'projectile.DamageDef == DamageDefOf.EMP' in shield and 'Props.disarmedByEmpForTicks > 0' in shield
    assert 'currentHitPoints -= projectile.DamageAmount;' in shield
    deflector = inspect(uf.parent / 'Assemblies/deflectorshield.serval.dll', '-t',
                        'DeflectorShields.ProjectileInterception')
    damage = deflector.split('int DamageForShield(Projectile shot)', 1)[1]
    assert damage.index('!damageDef.harmsHealth') < damage.index('return 0;') < damage.index('return shot.DamageAmount;')
    emp = index(read(root / 'game/Data/Core/Defs/DamageDefs/Damages_Stun.xml'))['EMP']
    assert emp.findtext('harmsHealth') == 'false'
    processing = inspect(sra, '-t', 'SRA.ExplosionWithProcessing')
    assert 'override void StartExplosion(' in processing and 'base.StartExplosion(' not in processing
    guided = inspect(ect, '-t', 'ECT.Projectile_GuidedCartridge')
    assert 'ThingDef projectile = def;' in guided and 'GenExplosion.DoExplosion(' in guided
    heavy = inspect(ect, '-t', 'ECT.Projectile_HeavyArmourPiercer')
    assert 'void ApplyDamage(Thing t, Vector3 flightDir, bool isFirstHit)' in heavy
    assert 'base.Impact(' not in heavy
    ce = root / 'upstream/CombatExtended/Assemblies/CombatExtended.dll'
    stun = inspect(ce, '-t', 'CombatExtended.HarmonyCE.Harmony_StunHandler_Notify_DamageApplied')
    assert 'CE_DamageDefOf.Electrical' in stun and '__instance.parent.TakeDamage(' in stun
    assert 'Props.disarmedByEmpForTicks / 30f' in shield and 'stunner.Notify_DamageApplied(dinfo)' in shield
    gate = 'CombatExtended.HarmonyCE.Harmony_Verb_TryStartCastOn'
    original = inspect(ce, '-t', gate)
    assert 'CheckReload(Verb __instance, LocalTargetInfo castTarg, LocalTargetInfo destTarg)' in original
    assert 'Verb_ShootCE' in original and '"CheckReload"' in original
    patch = inspect(native_dll, '-r', str(workshop / '2009463077/1.7/Assemblies'), '-r', str(ce.parent),
                    '-t', 'UFHICE.NativeArms.StartCast')
    assert f'HarmonyPatch("{gate}", "CheckReload"' in patch
    assert 'Postfix(Verb __0, LocalTargetInfo castTarg, LocalTargetInfo destTarg, ref bool __result)' in patch
    assert 'IJobDriver_Tactical' in inspect(ce, '-t', 'CombatExtended.CompTacticalManager')
    reload = inspect(ce, '-t', 'CombatExtended.AI.CompReload')
    assert 'SwitchToNextViableWeapon(' in reload and '.TryStartReload()' in reload
    inventory = inspect(ce, '-t', 'CombatExtended.CompInventory')
    assert 'HasAndUsesAmmoOrMagazine' in inventory and 'CE_JobDefOf.EquipFromInventory' in inventory
    job = inspect(ce, '-t', 'CombatExtended.AI.JobDriver_AttackOpportunistic')
    assert job.index('ReloadEquipedWeapon(') < job.index('AttackStatic(') < job.index('AddFinishAction(')
    assert 'class Verb_ShootSustained : Verb_ShootWithOffset' in inspect(sra, '-t', 'SRA.Verb_ShootSustained')
    assert 'class Verb_ShootWithOffset : Verb_Shoot' in inspect(sra, '-t', 'SRA.Verb_ShootWithOffset')
    calls = inspect(native_dll, '--ilcode')
    for method in ('ArmorUtilityCE::GetAfterArmorDamage', 'CompAmmoUser::TryStartReload',
                   'CompTacticalManager::TryStartCastChecks', 'CompInventory::TryFindViableWeapon',
                   'CompAmmoUser::TryPrepareShot', 'CompAmmoUser::Notify_ShotFired',
                   'DangerTracker::Notify_DangerRadiusAt'):
        assert calls.count(method + '(') == 1, method
    assert 'StartCast::Prefix' not in calls and 'IJobDriver_Tactical' in calls
    assert '::TryStartCastOn(' not in calls and '::DoOutOfAmmoAction(' not in calls
    assert '::SwitchToNextViableWeapon(' not in calls and '::StartJob(' not in calls
    assert 'DangerTracker::Notify_BulletAt(' in calls
    for method in ('::TakeDamage(', '::Launch(', '::DoExplosion(', '::Notify_PostShotFired('):
        assert method not in calls, method
    print('SRA/ECT, shield interception, CE tactical gate and NativeArms IL OK (static only)')


if not __debug__:
    raise SystemExit('Run without -O to enable checks')

# These are the binaries whose call paths were inspected. A new build needs review.
for library, digest in {
    workshop / '3565275325/1.7/Assemblies/SRALib.dll':
        '3dcefd59598971b33af3ca49e1fe62dc66be725bf66ce400a0a406180b6b74db',
    root / 'game/Assembly-CSharp.dll':
        '2eb731476ccc7ead289d97a797345d3a45d5fe1b8c878c0b4ee8f9ce53f0fc37',
    root / 'upstream/CombatExtended/Assemblies/CombatExtended.dll':
        '7c2b02aaadba7b26ff6020a0ae2eee6e3d12d58dc8815625f91ccce8f4f2eb46',
    uf.parent / 'Assemblies/KT_Weapon_Adjustment.dll':
        '9946dd603836fbc9cf8842d02797b59352cfe30a5e312c06afb25ccb677965d0',
    uf.parent / 'Assemblies/ElectromagneticCannon.dll':
        '57c1972d03be99a5df99732c9beb5f893e66931fc6ed54a1631ac14ee58c7c2b',
}.items():
    assert sha256(library.read_bytes()).hexdigest() == digest, f'Recheck {library}'
    print(library.name, 'snapshot OK')

about = read(root / 'mod/About/About.xml')
assert about.findtext('supportedVersions/li') == '1.7'
for item in ('2009463077', '3565275325'):
    upstream = read(workshop / item / 'About/About.xml')
    package = upstream.findtext('packageId').lower()
    assert '1.7' in [v.text for v in upstream.findall('supportedVersions/li')]
    dep, = [d for d in about.findall('modDependencies/li') if d.findtext('packageId').lower() == package]
    assert dep.findtext('steamWorkshopUrl').endswith('/' + item)
    assert package in [v.text.lower() for v in about.findall('loadAfter/li')]
    print(package, '1.7 dependency and load order OK')
damage_def = index(read(uf / 'DamageDefs/KT_Damages_Misc.xml'))['KT_Beamflashlight']
assert damage_def.findtext('workerClass') == 'DamageWorker_AddInjury'
assert damage_def.findtext('hediff') == 'BeamWound'
assert damage_def.findtext('armorCategory') == 'Sharp'
assert damage_def.findtext('harmAllLayersUntilOutside') == 'true'
assert damage_def.findtext('ignoreShields') == 'true', 'Recheck native shield behavior'
print('Native beam shield bypass expected')

motes = index(read(uf / 'Effects/KT_Mote_Visual.xml'))
effects = index(read(uf / 'Effects/KT_Effecter_Misc.xml'))
source = index(read(uf / 'ThingDefs_Items/KT_Weapons.xml'))
for name, damage, ap, burst, reach, warmup in [
    ('KT_Pistol', 10, 0.4, 3, 20, 0.2),
    ('KT_SMG', 7, 0.4, 5, 20, 0.4),
    ('KT_HSMG', 15, 0.5, 3, 22, 0.6),
    ('KT_AR', 15, 0.75, 3, 37, 0.8),
]:
    heavy = name == 'KT_HSMG'
    verb, = source[name].findall('verbs/li')
    assert verb.findtext('verbClass') == 'Verb_Shoot'
    assert verb.findtext('defaultProjectile') == 'Bullet_' + name
    assert int(verb.findtext('burstShotCount')) == burst
    assert int(verb.findtext('ticksBetweenBurstShots')) == 3
    assert int(verb.findtext('range')) == reach
    assert float(verb.findtext('warmupTime')) == warmup
    assert verb.findtext('soundCast') == ('KT_Beamflashlight_heavy' if heavy else 'KT_Beamflashlight_light')
    assert verb.findtext('soundCastTail') == 'GunTail_Medium'
    assert int(verb.findtext('muzzleFlashScale')) == (6 if name == 'KT_AR' else 2)
    beam = source['Bullet_' + name]
    assert beam.findtext('thingClass') == 'SRA.Projectile_BeamWithEffect'
    projectile = beam.find('projectile')
    assert projectile.findtext('damageDef') == 'KT_Beamflashlight'
    assert int(projectile.findtext('damageAmountBase')) == damage
    assert float(projectile.findtext('armorPenetrationBase')) == ap
    assert projectile.findtext('stoppingPower') == {'KT_HSMG': '0.9', 'KT_AR': '0.8'}.get(name)
    assert float(projectile.findtext('beamStartOffset')) == 0.5
    mote = 'KT_Beamflashlight_heavy' if heavy else 'KT_Beamflashlight'
    effect = 'KT_Laserhit_large' if heavy else 'KT_Laserhit'
    assert projectile.findtext('beamMoteDef') == mote
    assert motes[mote].findtext('thingClass') == 'MoteDualAttached'
    assert motes[mote].findtext('graphicData/shaderType') == 'MoteBeam'
    extension, = beam.findall("modExtensions/li[@Class='SRA.Projectile_BeamWithEffect_Extension']")
    assert extension.findtext('impactEffecter') == effect
    child, = effects[effect].findall('children/li')
    assert child.findtext('subEffecterClass') == 'SubEffecter_SprayerTriggered'
    assert child.findtext('moteDef') == ('KT_Mote_Laserhit_large' if heavy else 'KT_Mote_Laserhit')
    assert child.findtext('spawnLocType') == 'OnSource'
    print('UFHI source', name, damage, mote, effect, 'OK')

inspect_il = sys.argv[1:] == ['--il']
output = Path(sys.argv[1]) if len(sys.argv) == 2 and not inspect_il else root
for path, content in generate():
    assert (output / path).read_bytes() == content, f'Rebuild {path}'
assert (output / 'mod/Assemblies/UFHICE.NativeArms.dll').read_bytes()[:2] == b'MZ'

# Only emulate the three operations emitted by this module, on the raw source
# nodes. Every selector must be unambiguous before RimWorld XML inheritance.
tree = ET.Element('Defs')
for name in ('Weapons', 'Weapons_Plasma', 'Weapons_seal', 'Weapons_special'):
    tree.extend(read(uf / f'ThingDefs_Items/KT_{name}.xml').findall('ThingDef'))
tree.extend(read(uf / 'ThingDefs_Races/KT_Races_Mechanoid_bio_catgirl.xml').findall('ThingDef'))
for name in ('PLASMAAC', 'PLASMACANNON', 'RAILAUTOGUN', 'RAILGUN', 'MEGARAILCANNON', 'ElectromagneticCannon'):
    tree.extend(read(uf / f'ThingDefs_defense_Buildings/KT_{name}.xml').findall('ThingDef'))
before = index(deepcopy(tree))
operations = read(output / PATCH)
allowed = {g.name for g in GUNS} | {g.shot for g in GUNS} | PLASMA.keys()
assert len({g.name for g in GUNS}) == 19 and len({g.shot for g in GUNS}) == 18
for op in operations:
    xpath = op.findtext('xpath')
    assert xpath.startswith('Defs/ThingDef[defName='), xpath
    assert xpath.split('"')[1] in allowed, xpath
    nodes = tree.findall(xpath.removeprefix('Defs/'))
    assert len(nodes) == 1, (xpath, len(nodes))
    node = nodes[0]
    value = op.find('value')
    if op.get('Class') == 'PatchOperationAttributeSet':
        assert node.tag == 'projectile' and not node.get('Class')
        node.set(op.findtext('attribute'), value.text)
    elif op.get('Class') == 'PatchOperationAdd':
        for item in value:
            assert item.tag == 'li' or node.find(item.tag) is None
            node.append(deepcopy(item))
    else:
        assert op.get('Class') == 'PatchOperationReplace' and len(node) == 0
        assert node.tag == value[0].tag
        node.text = value[0].text

after = index(tree)
sets = index(read(output / AMMO))
assert len(sets) == 10
ammo_dir = root / 'upstream/CombatExtended/Defs/Ammo/Advanced'
for gun in GUNS:
    weapon = after[gun.name]
    shot = after[gun.shot]
    verb, = weapon.findall('verbs/li')
    assert verb.findtext('defaultProjectile') == gun.shot
    original = deepcopy(before[gun.name])
    assert 'KT_weapon' in [item.text for item in original.findall('weaponTags/li')], gun.name
    if gun.reach:
        original.find('verbs/li/range').text = str(gun.reach)
    assert shot.findtext('thingClass') == before[gun.shot].findtext('thingClass')
    props = shot.find('projectile')
    assert props.get('Class') == 'UFHICE.NativeArms.NativeShot'
    assert int(props.findtext('armorPenetrationBase')) == (gun.sharp or gun.blunt)
    assert int(props.findtext('armorPenetrationSharp')) == gun.sharp
    assert int(props.findtext('armorPenetrationBlunt')) == gun.blunt
    if gun.bulk:
        assert int(weapon.findtext('statBases/Bulk')) == gun.bulk
        original.find('statBases').append(weapon.find('statBases/Bulk'))
    comps = weapon.findall("comps/li[@Class='UFHICE.NativeArms.Magazine']")
    if gun.ammo:
        assert verb.findtext('verbClass') in ('Verb_Shoot', 'SRA.Verb_ShootSustained')
        comp, = comps
        original.find('comps').append(comp)
        assert int(comp.findtext('magazineSize')) == gun.capacity
        assert float(comp.findtext('reloadTime')) == gun.reload
        link, = sets[comp.findtext('ammoSet')].find('ammoTypes')
        assert (link.tag, link.text) == ('Ammo_' + gun.ammo, gun.shot)
        ammo = index(read(ammo_dir / (gun.ammo.split('_')[0] + '.xml')))[link.tag]
        assert ammo.get('Class') == 'CombatExtended.AmmoDef'
        assert ammo.findtext('ammoCount', '1') == '1'
    else:
        assert not comps
    assert ET.tostring(weapon) == ET.tostring(original), gun.name
    if gun.shot in PLASMA:
        assert gun.sharp == PLASMA[gun.shot]
        assert shot.find("modExtensions/li[@Class='SRA.TailBulletDef']") is not None
    elif not gun.reach:
        base_ap = before[gun.shot].findtext('projectile/armorPenetrationBase')
        assert round(float(base_ap) * 100) == (gun.sharp or gun.blunt), gun.shot
    # The complete upstream object must survive, except for the named CE fields.
    baseline = before[gun.shot]
    expected = deepcopy(baseline)
    base = expected.find('projectile')
    base.set('Class', 'UFHICE.NativeArms.NativeShot')
    if gun.damage:
        base.find('damageAmountBase').text = str(gun.damage)
    base.find('armorPenetrationBase').text = str(gun.sharp or gun.blunt)
    for stat in ('armorPenetrationSharp', 'armorPenetrationBlunt'):
        base.append(props.find(stat))
    if gun.shot in PLASMA:
        expected.find('.//multiexplosions/li[damageDef="KTBLUEBomb"]/armorPenetration').text = str(gun.sharp)
    assert ET.tostring(expected) == ET.tostring(shot), gun.shot

for name, ap in PLASMA.items():
    original = deepcopy(before[name])
    original_ap = original.find('.//multiexplosions/li[damageDef="KTBLUEBomb"]/armorPenetration')
    assert round(float(original_ap.text) * 100) == ap
    if name.endswith('_bulletLaunches'):
        original_ap.text = str(ap)
        props = original.find('projectile')
        assert props.findtext('damageDef') == 'EMP'
        assert int(props.findtext('damageAmountBase')) == CHILD_BLUNT[name]
        props.set('Class', 'UFHICE.NativeArms.NativeShot')
        for field, expected in (('armorPenetrationSharp', ap), ('armorPenetrationBlunt', CHILD_BLUNT[name])):
            value, = after[name].findall('projectile/' + field)
            assert int(value.text) == expected
            props.append(deepcopy(value))
        assert ET.tostring(original) == ET.tostring(after[name]), name
    stages = after[name].findall('.//multiexplosions/li')
    assert [item.findtext('damageDef') for item in stages] == ['KTBLUEBomb', 'EMP']
    assert int(stages[0].findtext('damageAmount')) == int(after[name].findtext('projectile/damageAmountBase')) > 0
    assert int(stages[0].findtext('armorPenetration')) == ap
    assert ET.tostring(stages[1]) == ET.tostring(before[name].findall('.//multiexplosions/li')[1])
    for launch in after[name].findall('.//bulletLaunches/li'):
        assert launch.findtext('projectileDef') in after

assert not {'KT_Powerarmor', 'Proj_plasmabullet', 'Gun_KT_protontorpedo'} & allowed
shared = 'KT_Bullet_Splitter_Gun_bulletLaunches'
torpedo = read(uf / 'ThingDefs_defense_Buildings/KT_ENERGYMISSILE.xml')
launch, = torpedo.findall('.//bulletLaunches/li')
assert (launch.findtext('projectileDef'), int(launch.findtext('bulletCount'))) == (shared, 8)
assert (PLASMA[shared], CHILD_BLUNT[shared]) == (120, 80)
assert (PLASMA['KT_HPLASMA_Bullet_II_bulletLaunches'], CHILD_BLUNT['KT_HPLASMA_Bullet_II_bulletLaunches']) == (80, 50)
railgun = after['KT_Bullet_BIO_CATGIRL_Railgun']
assert railgun.findtext('thingClass') == 'ECT.Projectile_GuidedCartridge'
assert railgun.findtext('projectile/damageDef') == 'KTBomb_EMPTY_20P'
assert [railgun.findtext('projectile/' + field) for field in (
    'armorPenetrationBase', 'armorPenetrationSharp', 'armorPenetrationBlunt')] == ['200', '200', '160']
worker = index(read(uf / 'DamageDefs/KT_Damages_Misc.xml'))['KTBomb_EMPTY_20P']
assert worker.findtext('workerClass') == 'SRA.DamageWorker_AddInjury_NoDamageFactor'
assert worker.findtext('armorCategory') == 'Sharp'
print('BCG-4 SRA worker and two plasma child CE data sets OK')

overload = 'KT_Bullet_shield_overloader'
assert ET.tostring(before[overload]) == ET.tostring(after[overload])
assert after[overload].findtext('thingClass') == 'SRA.Projectile_MultiExplosive'
assert [after[overload].findtext('projectile/' + k) for k in
        ('damageDef', 'damageAmountBase', 'explosionRadius', 'flyOverhead')] == ['EMP', '640', '1', 'false']
assert len(after[overload].find("modExtensions/li[@Class='SRA.MultiExplosiveExtension']")) == 0
for name, child, count in [
    ('Bullet_KT_Plasma_Pistol', overload, 2), ('Bullet_KT_Plasmagun', overload, 2),
    ('Bullet_KTPLASMACANNON', overload, 4),
    ('KT_Bullet_Splitter_Gun', 'KT_Bullet_Splitter_Gun_bulletLaunches', 8),
    ('KT_HPLASMA_Bullet_II', 'KT_HPLASMA_Bullet_II_bulletLaunches', 3),
]:
    launch, = after[name].findall('.//bulletLaunches/li')
    assert (launch.findtext('projectileDef'), int(launch.findtext('bulletCount'))) == (child, count)
    if child == overload:
        assert [launch.findtext(k) for k in ('angleRange', 'distanceRange/min', 'distanceRange/max')] == ['120', '1', '1']
        emp, = after[name].findall('.//multiexplosions/li[damageDef="EMP"]')
        assert emp.findtext('damageAmount') == '50' and emp.findtext('onlyAntiHostile') == 'true'

for name, fuel in [
    ('KTPLASMAAC', None), ('KTPLASMACANNON', None), ('KTRAILAUTOGUN', 'Steel'),
    ('KTRAILGUN', 'Steel'), ('KTMEGARAILCANNON', 'ComponentSpacer'),
    ('KT_Turret_ElectromagneticCannon', 'ComponentSpacer'),
]:
    turret = after[name]
    assert turret.findtext('.//fuelFilter/thingDefs/li') == fuel
    gun = after[turret.findtext('building/turretGunDef')]
    assert gun.findtext('verbs/li/consumeFuelPerShot') == '1'
    assert any(ext.get('Class', '').endswith('.ModExtension_ShootWithOffset')
               for ext in gun.findall('modExtensions/li'))
    assert ET.tostring(gun) == ET.tostring(before[gun.findtext('defName')])

for name, hits, knockback in [
    ('KT_Bullet_SealRailgun', 3, 7), ('Bullet_KTMEGARAILCANNON', 2, 6),
    ('Bullet_ElectromagneticCannon', 3, 15),
]:
    ext = after[name].find("modExtensions/li[@Class='ECT.ModExtension_HeavyArmourPiercer']")
    assert int(ext.findtext('maxHitsPerTarget')) == hits and int(ext.findtext('knockbackDistance')) == knockback
    assert int(ext.findtext('maxHomingAngle')) == 10
for name in ('Bullet_KTRAILGUN', 'KT_Bullet_BIO_CATGIRL_Railgun'):
    assert after[name].findtext(".//li[@Class='ECT.ModExtension_GuidedCartridge']/maxHomingAngle") == '45'
rail = after['Bullet_KTRAILAUTOGUN'].find(".//li[@Class='SRA.SRA_RailgunProjectileExtension']")
assert rail.findtext('maxPenetrations') == '6' and rail.findtext('penetrationDelayTicks') == '1'
assert rail.findtext('explosionDamage') == rail.findtext('explosionArmorPenetration') == '0'

for gun, weight, cooldown in zip(GUNS[:4], (1, 2, 3, 5), (1, 0.6, 0.7, 1), strict=True):
    stats = after[gun.name].find('statBases')
    assert float(stats.findtext('Mass')) == weight
    assert float(stats.findtext('RangedWeapon_Cooldown')) == cooldown

for key, damage, sharp, blunt, reach, mag, reload, bulk in [
    ('Pistol', 14, 60, 14, 26, 60, 3, 2), ('SMG', 10, 60, 14, 32, 90, 3.5, 3),
    ('HSMG', 19, 75, 20, 34, 75, 4, 4), ('AR', 21, 90, 18, 55, 90, 4, 6),
]:
    gun = next(g for g in GUNS if g.name == 'KT_' + key)
    assert gun.ammo == 'LaserChargePack'
    assert (gun.damage, gun.sharp, gun.blunt, gun.reach, gun.capacity, gun.reload, gun.bulk) == (
        damage, sharp, blunt, reach, mag, reload, bulk)
print(f'{len(GUNS)} weapons, {len(sets)} magazines, {len(operations)} native XML selectors OK')
if inspect_il:
    check_il(output / 'mod/Assemblies/UFHICE.NativeArms.dll')
