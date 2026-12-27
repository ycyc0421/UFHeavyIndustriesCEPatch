using System.Collections.Generic;
using System.Reflection;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using Verse;

namespace UFHI.Turrets;

// Opt-in marker on the dedicated projectile Def. No projectile class replacement.
public sealed class TurretProjectileProperties : ProjectilePropertiesCE { }

[HarmonyPatch]
internal static class NativeImpacts
{
    internal static readonly AccessTools.StructFieldRef<DamageInfo, ThingDef> Weapon =
        AccessTools.StructFieldRefAccess<DamageInfo, ThingDef>("weaponInt");

    [HarmonyPrefix, HarmonyPatch(typeof(Bullet), "Impact")]
    private static void BulletImpact(Bullet __instance, bool blockedByShield)
    {
        if (!blockedByShield && __instance.def.projectile is TurretProjectileProperties &&
            __instance.Spawned)
            __instance.Map.GetComponent<DangerTracker>().Notify_BulletAt(__instance.Position, __instance.DamageAmount);
    }

    internal static bool IsTurretExplosion(Explosion explosion)
    {
        if (explosion.projectile?.projectile is TurretProjectileProperties)
            return true;

        // SRA beam pulses omit projectile. The two submunitions are also used by
        // portable weapons, so they need the original launcher as well as the Def.
        return (explosion.weapon?.defName, explosion.projectile?.defName) switch
        {
            ("Gun_KTLASERTURRET", null) => true,
            ("Gun_KTLM", "KTLM_BULLET_Splinter") => true,
            ("Gun_KT_protontorpedo", "KT_Bullet_Splitter_Gun_bulletLaunches") => true,
            (null, "KTLM_BULLET_Splinter") => explosion.instigator?.def.defName == "KTLM",
            (null, "KT_Bullet_Splitter_Gun_bulletLaunches") => explosion.instigator?.def.defName == "KT_protontorpedo",
            _ => false
        };
    }

    // SRA's processing variant overrides StartExplosion without calling base.
    // Calibrate the actual stage once before damage falloff, including _II payloads.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Explosion), nameof(Explosion.StartExplosion))]
    private static void ExplosionStarted(Explosion __instance) => ApplyBlast(__instance);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ExplosionWithProcessing), nameof(Explosion.StartExplosion))]
    private static void ProcessingStarted(ExplosionWithProcessing __instance) => ApplyBlast(__instance);

    private static void ApplyBlast(Explosion blast)
    {
        if (!blast.Spawned || blast.damAmount <= 0 || blast.damType == DamageDefOf.Extinguish)
            return;

        if (IsTurretExplosion(blast))
        {
            // Dedicated sharp stages already have their final AP in SRA's
            // extension. Shared stages are adjusted only on this explosion.
            if (blast.projectile?.defName == "KTLM_BULLET_Splinter")
                // The same 25-damage splinter in KT_WLL uses 10 MPa.
                blast.armorPenetration = blast.damAmount * 0.4f;
            else if (blast.projectile?.defName == "KT_Bullet_Splitter_Gun_bulletLaunches" &&
                     blast.damType.defName == "KTBLUEBomb" && blast.armorPenetration == 1.2f)
            {
                // NativeArms already scales this shared stage in a full install.
                // Also handle the original UFHI stage in a turret-only install.
                blast.damAmount = (int)(blast.damAmount * TurretSettings.DamageFactor);
                blast.radius *= TurretSettings.RadiusFactor;
                blast.armorPenetration = 120f * TurretSettings.PenFactor;
            }
            else if (blast.damType.armorCategory?.armorRatingStat == StatDefOf.ArmorRating_Blunt &&
                     blast.projectile?.projectile is TurretProjectileProperties props &&
                     props.armorPenetrationBlunt > 0f)
                blast.armorPenetration = props.armorPenetrationBlunt;
        }
        else if (blast.projectile?.defName is not ("Bullet_TripletTurbolasers" or
                     "Bullet_TripletTurbolasers_II" or "KT_Bullet_TripletTurbolasers_EMP_bulletLaunches")
                 && blast.instigator?.def.defName is not ("KT_Tesla" or "KT_Tesla_tower"))
            return;

        DangerTracker danger = blast.Map.GetComponent<DangerTracker>();
        IntVec3 center = blast.Position;
        IntVec3 size = blast.Map.Size;
        // CE's radius writer can index outside the map. Use the bounds-checked
        // point notification for edge impacts and oversized detonations.
        if (blast.radius > 0f && blast.radius < GenRadial.MaxRadialPatternRadius &&
            center.x >= blast.radius && center.z >= blast.radius &&
            center.x + blast.radius < size.x && center.z + blast.radius < size.z)
            danger.Notify_DangerRadiusAt(center, blast.radius, blast.damAmount);
        else
            danger.Notify_BulletAt(center, blast.damAmount);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Verb_SRAShootBeam), "ApplyDamage")]
    private static void Beam(Verb_SRAShootBeam __instance, Thing thing, float damageFactor)
    {
        if (__instance.Caster?.def.defName == "KT_Turret_Tachyon_Lances" &&
            __instance.verbProps is VerbProperties_SRAShootBeam props &&
            thing is { Spawned: true } && thing is not Mineable)
            thing.Map.GetComponent<DangerTracker>().Notify_BulletAt(thing.Position,
                props.beamDamageAmount * damageFactor);
    }

    // Keep SRA's chance and size rolls and its separate ground-fire branch.
    [HarmonyTranspiler, HarmonyPatch(typeof(Verb_SRAShootBeam), "TryApplyBeamFire", new[] { typeof(Thing) })]
    private static IEnumerable<CodeInstruction> BeamFire(IEnumerable<CodeInstruction> instructions,
        MethodBase original)
    {
        var code = new List<CodeInstruction>(instructions);
        var attach = SraCalls.RequireSingle(code, original, typeof(FireUtility), nameof(FireUtility.TryAttachFire),
            typeof(Thing), typeof(float), typeof(Thing));
        attach.operand = AccessTools.DeclaredMethod(typeof(NativeImpacts), nameof(AttachBeamFire));
        return code;
    }

    private static void AttachBeamFire(Thing target, float fireSize, Thing caster)
    {
        // TakeDamage can despawn a pawn that still passes CanEverAttachFire.
        // TryAttachFire attaches first, then spawns on the pawn's own Map.
        if (caster?.def?.defName == "KT_Turret_Tachyon_Lances" &&
            target is not { Spawned: true, Map: not null })
            return;
        target.TryAttachFire(fireSize, caster);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(CompLaserADS), "ShootGroundTarget")]
    private static void GroundLaser(CompLaserADS __instance, Thing target)
    {
        if (__instance.parent.def.defName == "KT_LaserADSTurret" && target is { Spawned: true })
            target.Map.GetComponent<DangerTracker>().Notify_BulletAt(target.Position, __instance.Props.groundDamageAmount);
    }
}
