using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using Verse;

namespace UFHICE.NativeArms;

// ExplosionDamageThing passes the weapon but drops the projectile when creating
// DamageInfo. Scope the original pair to this victim, including nested explosions.
[HarmonyPatch(typeof(DamageWorker), "ExplosionDamageThing")]
internal static class Blast
{
    [ThreadStatic] private static (Explosion source, Thing victim) current;

    static void Prefix(Explosion explosion, Thing t, out (Explosion, Thing) __state)
    {
        __state = current;
        current = (explosion, t);
    }

    static void Finalizer((Explosion, Thing) __state) => current = __state;

    internal static bool Owns(Explosion source)
    {
        if (source?.projectile?.projectile is not NativeShot shot || source.damType == null ||
            source.damType == DamageDefOf.EMP)
            return false;

        // SRA's children use EMP as their display damage, but KTBLUEBomb
        // is the physical stage. The proton turret shares the first child.
        string gun = source.weapon?.defName;
        switch (source.projectile.defName)
        {
            case "KT_Bullet_Splitter_Gun_bulletLaunches":
                return source.damType.defName == "KTBLUEBomb" &&
                    (gun == "KT_Splitter_Gun" || (gun == null && source.instigator is Pawn));
            case "KT_HPLASMA_Bullet_II_bulletLaunches":
                return source.damType.defName == "KTBLUEBomb";
            default:
                return source.damType == shot.damageDef;
        }
    }

    internal static ThingDef Round(Pawn pawn, DamageInfo hit)
    {
        var (source, victim) = current;
        if (pawn != victim || hit.Tool != null || !Owns(source) || source.damType != hit.Def ||
            source.instigator != hit.Instigator || source.weapon != hit.Weapon) return null;
        return source.projectile;
    }
}

// CE needs the actual projectile before checking for unowned damage, shield
// coverage and deflection. Restore only our substitution on the outer return.
[HarmonyPatch(typeof(ArmorUtilityCE), nameof(ArmorUtilityCE.GetAfterArmorDamage))]
internal static class BlastArmor
{
    [HarmonyBefore("rimdev.ufhi.ce17.arms")]
    static void Prefix(Pawn pawn, ref DamageInfo originalDinfo, out (ThingDef gun, ThingDef round) __state)
    {
        __state = default;
        if (originalDinfo.Def?.armorCategory != DamageArmorCategoryDefOf.Sharp) return;
        var round = Blast.Round(pawn, originalDinfo);
        if (round == null) return;
        __state = (originalDinfo.Weapon, round);
        Deflection.Weapon(ref originalDinfo) = round;
    }

    static void Postfix(ref DamageInfo __result, (ThingDef gun, ThingDef round) __state)
    {
        if (__state.round != null && __result.Weapon == __state.round)
            Deflection.Weapon(ref __result) = __state.gun;
    }
}

// SRA's worker is a sibling of DamageWorker_AddInjury. Route exactly its
// armor call for the guided round, leaving SRA's fragmentation and injuries intact.
[HarmonyPatch(typeof(DamageWorker_AddInjury_NoDamageFactor), "ApplyDamageToPart")]
internal static class GuidedArmor
{
    private static bool Matches(Pawn victim, DamageInfo hit) =>
        hit.Def.defName == "KTBomb_EMPTY_20P" &&
        Blast.Round(victim, hit)?.defName == "KT_Bullet_BIO_CATGIRL_Railgun";

    private static float Resolve(Pawn pawn, float amount, float penetration, BodyPartRecord part,
        ref DamageDef damage, out bool deflected, out bool reduced, ref DamageInfo hit)
    {
        var result = ArmorUtilityCE.GetAfterArmorDamage(hit, pawn, part, out deflected, out reduced,
            out bool absorbed);
        damage = result.Def;
        hit.SetHitPart(result.HitPart);
        return absorbed ? 0f : result.Amount;
    }

    // Keep the original call as the non-matching branch for the other modules.
    // Arms may subsequently wrap it. A matching part jumps past that entire branch.
    [HarmonyBefore("rimdev.ufhi.ce17.arms")]
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var armor = AccessTools.Method(typeof(ArmorUtility), nameof(ArmorUtility.GetPostArmorDamage));
        int calls = 0;
        foreach (var instruction in instructions)
        {
            if (!instruction.Calls(armor))
            {
                yield return instruction;
                continue;
            }
            calls++;
            var fallback = generator.DefineLabel();
            var done = generator.DefineLabel();
            yield return new CodeInstruction(OpCodes.Ldarg_2).MoveLabelsFrom(instruction);
            yield return new CodeInstruction(OpCodes.Ldarg_1);
            yield return CodeInstruction.Call(typeof(GuidedArmor), nameof(Matches));
            yield return new CodeInstruction(OpCodes.Brfalse, fallback);
            yield return new CodeInstruction(OpCodes.Ldarga_S, (byte)1);
            yield return CodeInstruction.Call(typeof(GuidedArmor), nameof(Resolve));
            yield return new CodeInstruction(OpCodes.Br, done);
            yield return instruction.WithLabels(fallback);
            yield return new CodeInstruction(OpCodes.Nop).WithLabels(done);
        }
        if (calls != 1)
            throw new InvalidOperationException($"NativeArms: expected one SRALib armor call, found {calls}");
    }
}

[HarmonyPatch]
internal static class Danger
{
    [HarmonyPrefix, HarmonyPatch(typeof(Bullet), "Impact")]
    static void Impact(Bullet __instance, bool blockedByShield)
    {
        if (!blockedByShield && __instance.Spawned && __instance.def.projectile is NativeShot)
            __instance.Map.GetComponent<DangerTracker>()?.Notify_BulletAt(__instance.Position, __instance.DamageAmount);
    }

    // ECT does not call Bullet.Impact. Each actual sweep hit is separate
    // from its stun and from the eventual terminal explosion.
    [HarmonyPrefix, HarmonyPatch(typeof(ECT.Projectile_HeavyArmourPiercer), "ApplyDamage")]
    static void Sweep(Projectile __instance, Thing t)
    {
        if (t.Spawned && __instance.def.projectile is NativeShot)
            t.Map.GetComponent<DangerTracker>()?.Notify_BulletAt(t.Position, __instance.DamageAmount);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Explosion), nameof(Explosion.StartExplosion))]
    static void Start(Explosion __instance) => Report(__instance);

    // The SRA override implements its own start without calling base.
    [HarmonyPrefix, HarmonyPatch(typeof(ExplosionWithProcessing), nameof(Explosion.StartExplosion))]
    static void Processing(ExplosionWithProcessing __instance) => Report(__instance);

    private static void Report(Explosion blast)
    {
        if (!blast.Spawned || blast.damAmount <= 0 || !Blast.Owns(blast) || !blast.damType.harmsHealth)
            return;

        var tracker = blast.Map.GetComponent<DangerTracker>();
        var center = blast.Position;
        float radius = blast.radius;
        // CE's radius loop can index cells outside the map. Its point API
        // bounds-checks each cell and also handles zero-radius hits.
        if (radius > 0 && radius < GenRadial.MaxRadialPatternRadius &&
            center.x >= radius && center.z >= radius &&
            center.x + radius < blast.Map.Size.x && center.z + radius < blast.Map.Size.z)
            tracker?.Notify_DangerRadiusAt(center, radius, blast.damAmount, reduceOverDistance: false);
        else
            tracker?.Notify_BulletAt(center, blast.damAmount);
    }
}
