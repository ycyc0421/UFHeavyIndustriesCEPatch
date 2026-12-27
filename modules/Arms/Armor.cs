using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using Verse;

namespace UFHI.Arms;

// An explosion may travel for many ticks after its launcher has been destroyed.
// Use its own saved projectile and weapon, not the pawn's current equipment.
[HarmonyPatch(typeof(DamageWorker), "ExplosionDamageThing")]
internal static class Blast
{
    [ThreadStatic] private static (Explosion source, Thing victim) current;

    private static void Prefix(Explosion explosion, Thing t, out (Explosion, Thing) __state)
    {
        __state = current;
        current = (explosion, t);
    }

    private static void Finalizer((Explosion, Thing) __state) => current = __state;

    internal static Explosion For(DamageInfo hit, Pawn victim)
    {
        var (source, target) = current;
        return source != null && target == victim && hit.Tool == null && source.damType == hit.Def &&
            source.weapon == hit.Weapon && source.instigator == hit.Instigator
            ? source : null;
    }

    internal static bool IsShipShell(Explosion source) =>
        source?.damType.defName == "KTBlueBomb_50P" && source.projectile == null &&
        source.weapon == null && source.instigator == null && source.radius == 10f && source.damAmount == 750;

    internal static bool IsOrbitalNarcotic(Explosion source) =>
        source?.damType.defName == "KT_Narcotic_gas" && source.projectile == null &&
        source.weapon == null && source.radius == 6f && source.damAmount == 2 &&
        source.armorPenetration == 65f;

    internal static bool IsOrbitalBomb(Explosion source) =>
        source?.damType.defName == "KT_SEALBomb_Super" && source.projectile == null &&
        source.weapon == null && (source.radius, source.damAmount, source.armorPenetration) is
            (15f, 1000, 400f) or (2.5f, 5000, 2000f);

    internal static Explosion DirectShell(DamageInfo hit)
    {
        var source = current.source;
        if (source == null || current.victim is not Pawn || hit.Tool != null ||
            source.damType != hit.Def || source.instigator != hit.Instigator)
            return null;
        if (IsShipShell(source) && hit.Weapon?.defName == "KT_Orbital_FirePower_Incoming")
            return source;
        return IsOrbitalNarcotic(source) && hit.Weapon == null ? source : null;
    }

    internal static bool IsSplinter(ThingDef weapon, ThingDef projectile, DamageDef damage) =>
        weapon?.defName == "KT_WLL" && projectile?.defName == "KTLM_BULLET_Splinter" &&
        damage == DamageDefOf.Bomb;

    internal static bool IsBeam(Explosion source) =>
        source != null && source.projectile == null && (source.weapon?.defName, source.damType.defName) is
            ("KT_SPEAR", "KTREDomb_20P") or ("KT_Sniper" or "KT_HEAVYLASERCANNON", "KTREDomb");
}

[HarmonyPatch(typeof(ArmorUtilityCE), nameof(ArmorUtilityCE.GetAfterArmorDamage))]
internal static class Armor
{
    private static readonly AccessTools.StructFieldRef<DamageInfo, ThingDef> Weapon =
        AccessTools.StructFieldRefAccess<DamageInfo, ThingDef>("weaponInt");
    private static readonly AccessTools.StructFieldRef<DamageInfo, float> Penetration =
        AccessTools.StructFieldRefAccess<DamageInfo, float>("armorPenetrationInt");

    internal static ThingDef Round(DamageInfo hit, Explosion blast)
    {
        if (hit.Tool != null)
            return null;

        if (blast?.projectile is ThingDef projectile)
            return projectile.projectile is NativeRound ? projectile : null;

        // Bullet.Impact, SRA beam-path hits and beam explosions supply only
        // equipmentDef. Resolve the actual mode by damage type, even after
        // the shooter has switched back to the default mode.
        var weapon = hit.Weapon;
        if (weapon == null || weapon.projectile != null || (blast != null && !Blast.IsBeam(blast)))
            return null;
        foreach (var verb in weapon.Verbs)
        {
            var primary = verb.defaultProjectile;
            if (primary?.projectile is not NativeRound props)
                continue;
            if (props.damageDef == hit.Def || Blast.IsBeam(blast))
                return primary;
            if (verb is VerbProperties_SRAMultiProjectile multi && multi.alternativeProjectiles != null)
            {
                foreach (var mode in multi.alternativeProjectiles)
                    if (mode.projectile?.projectile is NativeRound alt && alt.damageDef == hit.Def)
                        return mode.projectile;
            }
        }
        return null;
    }

    // CE looks for blunt penetration on DamageInfo.Weapon.projectile.
    // Substitute only in the by-value armor calculation and restore attribution
    // on its result. No modification to the projectile, weapon Def or log.
    private static void Prefix(ref DamageInfo originalDinfo, Pawn pawn,
        out (ThingDef weapon, ThingDef round) __state)
    {
        __state = default;
        var blast = Blast.For(originalDinfo, pawn);
        if (originalDinfo.Def.armorCategory != DamageArmorCategoryDefOf.Sharp)
            return;
        var round = Round(originalDinfo, blast);
        if (Blast.IsShipShell(blast))
        {
            // Skyfaller.Impact supplies neither an instigator nor a weapon;
            // otherwise CE treats this like an unowned pre-existing wound.
            round = DefDatabase<ThingDef>.GetNamed("KT_Orbital_FirePower_Incoming");
            Penetration(ref originalDinfo) = 180f;
        }
        if (round == null)
            return;

        __state = (originalDinfo.Weapon, round);
        Weapon(ref originalDinfo) = round;
    }

    private static void Postfix(ref DamageInfo __result, (ThingDef weapon, ThingDef round) __state)
    {
        if (__state.round != null && __result.Weapon == __state.round)
            Weapon(ref __result) = __state.weapon;
    }
}

// Direct skyfaller hits lack CE projectile data. Supply only
// the first type test, before the previous-melee-verb fallback. The later
// test for fragment scaling must still see the original projectile data.
[HarmonyPatch(typeof(ArmorUtilityCE), "GetDeflectDamageInfo")]
internal static class DirectDeflection
{
    // AmmoUtility.GetExplosionArmorPenetration uses base damage × 0.4.
    private static readonly ProjectilePropertiesCE Ship = new() { armorPenetrationBlunt = 750 * 0.4f };
    private static readonly ProjectilePropertiesCE Narcotic = new() { armorPenetrationBlunt = 2 * 0.4f };

    private static ProjectilePropertiesCE Resolve(ProjectilePropertiesCE data, DamageInfo hit)
    {
        if (data != null || Blast.DirectShell(hit) is not { } shell)
            return data;
        return Blast.IsShipShell(shell) ? Ship : Narcotic;
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var resolve = AccessTools.Method(typeof(DirectDeflection), nameof(Resolve));
        int found = 0;
        for (int i = 0; i < code.Count; i++)
        {
            yield return code[i];
            if (code[i].Is(OpCodes.Isinst, typeof(ProjectilePropertiesCE)) &&
                i + 1 < code.Count && code[i + 1].IsStloc())
            {
                found++;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call, resolve);
            }
        }
        if (found != 1)
            throw new InvalidOperationException($"UFHI.Arms expected one CE blunt data lookup, found {found}");
    }
}

// The SRA worker derives directly from DamageWorker, so CE's transpiler on
// DamageWorker_AddInjury does not reach this call. Retain SRA's part selection,
// organ handling, damage-factor bypass, propagation, injury and effect logic.
[HarmonyPatch(typeof(DamageWorker_AddInjury_NoDamageFactor), "ApplyDamageToPart")]
internal static class SraArmor
{
    [HarmonyPriority(Priority.Last)]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var vanilla = AccessTools.Method(typeof(ArmorUtility), nameof(ArmorUtility.GetPostArmorDamage));
        var bridge = AccessTools.Method(typeof(SraArmor), nameof(Apply));
        int found = 0;
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(vanilla))
            {
                found++;
                yield return new CodeInstruction(OpCodes.Ldarga_S, (byte)1).MoveLabelsFrom(instruction);
                instruction.operand = bridge;
            }
            yield return instruction;
        }
        if (found != 1)
            throw new InvalidOperationException($"UFHI.Arms expected one SRA armor call, found {found}");
    }

    private static float Apply(Pawn pawn, float amount, float penetration, BodyPartRecord part,
        ref DamageDef damageDef, out bool deflected, out bool reduced, ref DamageInfo hit)
    {
        var blast = Blast.For(hit, pawn);
        if (Armor.Round(hit, blast) == null && !Blast.IsShipShell(blast) &&
            !Blast.IsOrbitalBomb(blast))
        {
            return ArmorUtility.GetPostArmorDamage(pawn, amount, penetration, part,
                ref damageDef, out deflected, out reduced);
        }

        var result = ArmorUtilityCE.GetAfterArmorDamage(hit, pawn, part, out deflected,
            out reduced, out bool absorbed);
        damageDef = result.Def;
        hit.SetHitPart(result.HitPart);
        return absorbed ? 0f : result.Amount;
    }
}
