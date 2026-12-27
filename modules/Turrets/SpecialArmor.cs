using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using Verse;

namespace UFHI.Turrets;

// HighOrbitAttack launches a real projectile with no equipment. Carry the
// explosion's own saved source through the synchronous damage call, even if
// the firing building no longer exists or a second explosion is nested.
[HarmonyPatch(typeof(DamageWorker), "ExplosionDamageThing")]
internal static class ExplosionSource
{
    [ThreadStatic] private static (Explosion blast, Thing victim) current;

    private static void Prefix(Explosion explosion, Thing t, out (Explosion, Thing) __state)
    {
        __state = current;
        current = (explosion, t);
    }

    private static void Finalizer((Explosion, Thing) __state) => current = __state;

    internal static Explosion For(DamageInfo hit, Pawn pawn = null)
    {
        var (blast, victim) = current;
        if (blast == null || (pawn != null && victim != pawn) || blast.damType != hit.Def ||
            blast.instigator != hit.Instigator ||
            !NativeImpacts.IsTurretExplosion(blast))
            return null;
        if (blast.weapon != hit.Weapon && !(blast.weapon == null && blast.instigator == null &&
            blast.projectile?.defName == "Bullet_KT_510MMCannon_II" && hit.Weapon?.defName == "Gun_KT_510MMCannon"))
            return null;
        return blast;
    }
}

// Let CE read the actual primary stage (including the shared child), and
// prevent the pre-existing-injury shortcut on sourceless orbital hits.
[HarmonyPatch(typeof(ArmorUtilityCE), nameof(ArmorUtilityCE.GetAfterArmorDamage))]
internal static class BlastArmor
{
    private static void Prefix(ref DamageInfo originalDinfo, Pawn pawn, out (ThingDef weapon, ThingDef source) __state)
    {
        __state = default;
        if (ExplosionSource.For(originalDinfo, pawn) is not { projectile: { } round } blast)
            return;
        ThingDef source;
        if (blast.damType.armorCategory == DamageArmorCategoryDefOf.Sharp &&
            round.projectile is ProjectilePropertiesCE props && (props.damageDef == blast.damType ||
            round.defName == "KT_Bullet_Splitter_Gun_bulletLaunches"))
            source = round;
        else if (blast.weapon == null && blast.instigator == null)
            source = round.defName == "Bullet_KT_510MMCannon_II"
                ? DefDatabase<ThingDef>.GetNamed("Gun_KT_510MMCannon") : round;
        else
            return;
        __state = (originalDinfo.Weapon, source);
        NativeImpacts.Weapon(ref originalDinfo) = source;
    }

    private static void Postfix(ref DamageInfo __result, (ThingDef weapon, ThingDef source) __state)
    {
        if (__state.source != null && __result.Weapon == __state.source)
            NativeImpacts.Weapon(ref __result) = __state.weapon;
    }
}

[HarmonyPatch(typeof(ArmorUtilityCE), "GetDeflectDamageInfo")]
internal static class Deflection
{
    // For direct hits CE can use the actual round for both blunt AP and
    // fragment scaling. Restore the weapon only if CE returned that round.
    private static void Prefix(ref DamageInfo dinfo, out (ThingDef gun, ThingDef round) __state)
    {
        __state = default;
        if (dinfo.Weapon == null || dinfo.Weapon.projectile != null || dinfo.Weapon.Verbs is not { Count: 1 } verbs ||
            dinfo.Tool != null || dinfo.Def.armorCategory != DamageArmorCategoryDefOf.Sharp ||
            ExplosionSource.For(dinfo) != null)
            return;
        ThingDef round = verbs[0].defaultProjectile;
        if (round?.projectile is not TurretProjectileProperties props || props.damageDef != dinfo.Def)
            return;
        __state = (dinfo.Weapon, round);
        NativeImpacts.Weapon(ref dinfo) = round;
    }

    private static void Postfix(ref DamageInfo __result, (ThingDef gun, ThingDef round) __state)
    {
        if (__state.round != null && __result.Weapon == __state.round)
            NativeImpacts.Weapon(ref __result) = __state.gun;
    }

    // The continuous lance has no round. SRA secondary waves likewise need
    // their own pressure, without CE dividing by a different carrier's damage.
    [ThreadStatic] private static ProjectilePropertiesCE pressure;

    private static ProjectileProperties Resolve(ProjectileProperties original, DamageInfo hit)
    {
        if (original is ProjectilePropertiesCE)
            return original;
        float blunt;
        if (SpecialArmor.IsLance(hit) && hit.Weapon.Verbs[0] is VerbProperties_SRAShootBeam beam)
            blunt = beam.beamDamageAmount * 0.4f;
        else if (ExplosionSource.For(hit) is { } blast)
        {
            // Use the actual saved stage AP so in-flight waves retain the
            // original penetration setting even after a settings change.
            blunt = blast.armorPenetration * (blast.damType.defName switch
            {
                "KTBLUEBomb" => 80f / 120f,
                "KTBLUEBomb_slow" => 50f / 120f,
                "KTBomb_EMPTY" when blast.projectile?.defName == "Bullet_KT203MMCANNON" => 20f / 100f,
                "KTBomb_EMPTY" when blast.projectile?.defName == "Bullet_KT381MMCANNON" => 28f / 120f,
                "KTBomb_EMPTY" => 40f / 120f,
                _ => 0f
            });
            if (blunt <= 0f)
                return original;
        }
        else
            return original;

        pressure ??= new ProjectilePropertiesCE();
        pressure.armorPenetrationBlunt = blunt;
        return pressure;
    }

    // Insert before the first type check, keeping the isinst/stloc pair
    // available to other modules. Leave CE's later fragment check alone.
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        bool inserted = false;
        foreach (var code in instructions)
        {
            if (!inserted && code.Is(OpCodes.Isinst, typeof(ProjectilePropertiesCE)))
            {
                inserted = true;
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Deflection), nameof(Resolve)));
            }
            yield return code;
        }
        if (!inserted)
            throw new InvalidOperationException("UFHI.Turrets could not locate CE's blunt AP lookup");
    }
}

[HarmonyPatch(typeof(DamageWorker_AddInjury_NoDamageFactor), "ApplyDamageToPart",
    new[] { typeof(DamageInfo), typeof(Pawn), typeof(DamageWorker.DamageResult) })]
internal static class SpecialArmor
{
    // SRA does not derive from DamageWorker_AddInjury. Branch around just the
    // vanilla armor call, leaving the original call available to other patches.
    // Both branches consume the same seven arguments and return one float.
    [HarmonyPriority(Priority.First)]
    [HarmonyBefore("rimdev.ufhi.ce17.arms")]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator, MethodBase original)
    {
        var code = new List<CodeInstruction>(instructions);
        var vanilla = SraCalls.RequireSingle(code, original, typeof(ArmorUtility), nameof(ArmorUtility.GetPostArmorDamage),
            typeof(Pawn), typeof(float), typeof(float), typeof(BodyPartRecord),
            typeof(DamageDef).MakeByRefType(), typeof(bool).MakeByRefType(), typeof(bool).MakeByRefType());
        var useCE = AccessTools.Method(typeof(SpecialArmor), nameof(UseCE));
        var resolve = AccessTools.Method(typeof(SpecialArmor), nameof(Resolve));
        foreach (CodeInstruction instruction in code)
        {
            if (instruction != vanilla)
            {
                yield return instruction;
                continue;
            }

            Label fallback = generator.DefineLabel();
            Label done = generator.DefineLabel();
            yield return new CodeInstruction(OpCodes.Ldarg_2).MoveLabelsFrom(instruction);
            yield return new CodeInstruction(OpCodes.Ldarg_1);
            yield return new CodeInstruction(OpCodes.Call, useCE);
            yield return new CodeInstruction(OpCodes.Brfalse, fallback);
            yield return new CodeInstruction(OpCodes.Ldarga_S, (byte)1);
            yield return new CodeInstruction(OpCodes.Call, resolve);
            yield return new CodeInstruction(OpCodes.Br, done);
            yield return instruction.WithLabels(fallback);
            yield return new CodeInstruction(OpCodes.Nop).WithLabels(done);
        }
    }

    internal static bool IsLance(DamageInfo hit) =>
        hit.Weapon?.defName == "KT_TurretGun_Tachyon_Lances" &&
        hit.Instigator?.def.defName == "KT_Turret_Tachyon_Lances" && hit.Def.defName == "KT_SEALBullet";

    private static bool UseCE(Pawn pawn, DamageInfo hit) =>
        ExplosionSource.For(hit, pawn) != null || IsLance(hit);

    private static float Resolve(Pawn pawn, float amount, float penetration, BodyPartRecord part,
        ref DamageDef damageDef, out bool deflected, out bool reduced, ref DamageInfo hit)
    {
        DamageInfo result = ArmorUtilityCE.GetAfterArmorDamage(hit, pawn, part,
            out deflected, out reduced, out bool absorbed);
        damageDef = result.Def;
        hit.SetHitPart(result.HitPart);
        return absorbed ? 0f : result.Amount;
    }
}
