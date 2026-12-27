using CombatExtended;
using RimWorld;
using Verse;

// The same probe runs against both mod lists. It has no assembly reference
// to NativeArms and uses independent expectations for the two configurations.
[StaticConstructorOnStartup]
public static class UFHICheck
{
    public static readonly bool Patched = ModsConfig.IsActive("rimdev.ufhi.ce17");

    static UFHICheck()
    {
        Log.Message($"UFHI active={Patched}");
        Log.Message($"UFHI ammo={Controller.settings.EnableAmmoSystem}");
        Laser("Pistol", 10, 0.40f, 20, 14, 60, 14, 26, 60, 3, 2);
        Laser("SMG", 7, 0.40f, 20, 10, 60, 14, 32, 90, 3.5f, 3);
        Laser("HSMG", 15, 0.50f, 22, 19, 75, 20, 34, 75, 4, 4);
        Laser("AR", 15, 0.75f, 37, 21, 90, 18, 55, 90, 4, 6);

        const string multi = "SRA.Projectile_MultiExplosive";
        const string bullet = "SRA.Projectile_BulletWithEffect";
        const string guided = "ECT.Projectile_GuidedCartridge";
        const string heavy = "ECT.Projectile_HeavyArmourPiercer";
        const string sustained = "SRA.Verb_ShootSustained";
        const string offset = "SRA.Verb_ShootWithOffset";
        const string ect = "ECT.Verb_ShootWithOffset";
        Check("KT_Plasma_Pistol", "Bullet_KT_Plasma_Pistol", multi, 60, 100, 60, 4, "PlasmaCellPistol", 12, 3);
        Check("KT_Plasmagun", "Bullet_KT_Plasmagun", multi, 40, 140, 40, 8, "PlasmaCellRifle", 24, 4);
        Check("KT_Splitter_Gun", "KT_Bullet_Splitter_Gun", multi, 120, 150, 120, 12, "PlasmaCellHeavy", 4, 5);
        Check("KT_HPLASMA", "KT_HPLASMA_Bullet", bullet, 22, 85, 24, 16, "PlasmaCellRifle", 90, 5, sustained);
        Check("KT_HPLASMA_Grenade", "KT_HPLASMA_Bullet_II", multi, 80, 120, 80, 16, "PlasmaCellHeavy", 6, 5);
        Check("KT_SealRailgun", "KT_Bullet_SealRailgun", heavy, 300, 0, 1000, 18, "8mmRailgun_Sabot", 6, 5);
        Check("KT_Analnail", "Bullet_ElectromagneticCannon", heavy, 1200, 0, 1000, 24, verb: "RimWorld.Verb_ShootOneUse");
        Check("KT_BIO_CATGIRL_Grenadelauncher", "KT_Bullet_BIO_CATGIRL_Grenadelauncher", multi, 90, 120, 90, 12);
        Check("KT_BIO_CATGIRL_Railgun", "KT_Bullet_BIO_CATGIRL_Railgun", guided, 160, 200, 160, 14);
        Check("Gun_KTPLASMAAC", "Bullet_KTPLASMAAC", bullet, 30, 95, 32, verb: sustained);
        Check("Gun_KTPLASMACANNON", "Bullet_KTPLASMACANNON", multi, 160, 100, 160, verb: offset);
        Check("Gun_KTRAILAUTOGUN", "Bullet_KTRAILAUTOGUN", "SRA.Projectile_SRA_Railgun", 65, 150, 260, verb: offset);
        Check("Gun_KTRAILGUN", "Bullet_KTRAILGUN", guided, 300, 200, 400, verb: offset);
        Check("Gun_KTMEGARAILCANNON", "Bullet_KTMEGARAILCANNON", heavy, 800, 0, 1000, verb: ect);
        Check("Gun_ElectromagneticCannon", "Bullet_ElectromagneticCannon", heavy, 1200, 0, 1000, verb: ect);
    }

    private static bool Child(ThingDef primary, string name, int count, int sharp, int blunt)
    {
        var launches = primary.GetModExtension<SRA.MultiExplosiveExtension>()?.bulletLaunches;
        var child = ThingDef.Named(name);
        var stages = child.GetModExtension<SRA.MultiExplosiveExtension>()?.multiexplosions;
        return launches?.Count == 1 && launches[0].projectileDef == child && launches[0].bulletCount == count
            && child.thingClass == typeof(SRA.Projectile_MultiExplosive)
            && child.projectile.damageDef == DamageDefOf.EMP
            && child.projectile is ProjectilePropertiesCE props && props.armorPenetrationSharp == sharp
            && props.armorPenetrationBlunt == blunt && stages?.Count == 2
            && stages[0].damageDef.defName == "KTBLUEBomb" && stages[0].armorPenetration == sharp
            && stages[0].damageAmount == blunt && stages[1].damageDef == DamageDefOf.EMP
            && stages[1].armorPenetration == 8;
    }

    private static void Laser(string id, int original, float ap, int originalRange,
        int damage, int sharp, int blunt, int range, int capacity, float reload, int bulk)
    {
        string name = "KT_" + id;
        var verb = ThingDef.Named(name).Verbs[0];
        var beam = ThingDef.Named("Bullet_" + name);
        var props = beam.projectile;
        var effect = beam.GetModExtension<SRA.Projectile_BeamWithEffect_Extension>()?.impactEffecter;
        bool heavy = id == "HSMG";
        bool valid = verb.range == (Patched ? range : originalRange)
            && verb.burstShotCount == (id == "SMG" ? 5 : 3) && verb.ticksBetweenBurstShots == 3
            && verb.soundCast?.defName == (heavy ? "KT_Beamflashlight_heavy" : "KT_Beamflashlight_light")
            && verb.soundCastTail?.defName == "GunTail_Medium" && verb.muzzleFlashScale == (id == "AR" ? 6 : 2)
            && beam.thingClass == typeof(SRA.Projectile_BeamWithEffect)
            && beam.thingClass.BaseType == typeof(Beam)
            && props.damageDef.defName == "KT_Beamflashlight" && props.damageDef.ignoreShields
            && props.damageDef.hediff?.defName == "BeamWound" && props.damageDef.armorCategory == DamageArmorCategoryDefOf.Sharp
            && (Patched || props.GetArmorPenetration() == ap) && props.beamStartOffset == 0.5f
            && props.beamMoteDef?.defName == (heavy ? "KT_Beamflashlight_heavy" : "KT_Beamflashlight")
            && effect?.defName == (heavy ? "KT_Laserhit_large" : "KT_Laserhit");
        Log.Message($"UFHI resolved {name} range={verb.range} burst={verb.burstShotCount} mote={props.beamMoteDef} effect={effect}");
        Check(name, beam.defName, "SRA.Projectile_BeamWithEffect", Patched ? damage : original,
            sharp, blunt, bulk, "LaserChargePack", capacity, reload, valid: valid);
    }

    private static void Check(string name, string shot, string type, int damage, int sharp, int blunt,
        int bulk = 0, string ammo = null, int capacity = 0, float reload = 0,
        string verb = "Verse.Verb_Shoot", bool valid = true)
    {
        var gun = ThingDef.Named(name);
        var projectile = ThingDef.Named(shot);
        var props = projectile.projectile;
        var mag = gun.GetCompProperties<CompProperties_AmmoUser>();
        var set = mag?.ammoSet;
        var amount = props.GetDamageAmount((Thing)null);
        var ap = props.GetArmorPenetration();
        valid &= gun.Verbs.Count == 1 && gun.Verbs[0].verbClass.FullName == verb
            && gun.Verbs[0].defaultProjectile == projectile && projectile.thingClass.FullName == type
            && amount == damage;
        if (Patched)
        {
            if (name == "KT_BIO_CATGIRL_Railgun")
                valid &= props.damageDef.defName == "KTBomb_EMPTY_20P" &&
                    props.damageDef.Worker is SRA.DamageWorker_AddInjury_NoDamageFactor &&
                    props.damageDef.armorCategory == DamageArmorCategoryDefOf.Sharp;
            if (name == "KT_Splitter_Gun")
                valid &= Child(projectile, "KT_Bullet_Splitter_Gun_bulletLaunches", 8, 120, 80);
            if (name == "KT_HPLASMA_Grenade")
                valid &= Child(projectile, "KT_HPLASMA_Bullet_II_bulletLaunches", 3, 80, 50);
            valid &= props is ProjectilePropertiesCE ce && ce.armorPenetrationSharp == sharp
                && ce.armorPenetrationBlunt == blunt && ap == (sharp == 0 ? blunt : sharp)
                && (bulk == 0 || gun.statBases.Exists(s => s.stat == CE_StatDefOf.Bulk && s.value == bulk));
            var stages = projectile.GetModExtension<SRA.MultiExplosiveExtension>()?.multiexplosions;
            if (stages != null)
                valid &= stages.Count == 2 && stages[0].damageAmount == damage && stages[0].armorPenetration == sharp
                    && stages[1].damageDef == DamageDefOf.EMP && stages[1].armorPenetration == 8;
        }
        if (Patched && ammo != null)
            valid &= set?.defName == "UFHICE_Set_" + name && mag.magazineSize == capacity
                && mag.reloadTime == reload && set.ammoTypes.Count == 1
                && set.ammoTypes[0].ammo?.defName == "Ammo_" + ammo && set.ammoTypes[0].projectile == projectile;
        else
            valid &= mag == null;
        Log.Message($"UFHI resolved {name} {gun.Verbs[0].verbClass} {projectile.thingClass} damage={amount} ap={ap} ammo={set} capacity={mag?.magazineSize}");
        if (valid) Log.Message($"UFHI check OK {name} -> {shot}");
        else Log.Error("UFHI check failed for " + name);
    }
}
