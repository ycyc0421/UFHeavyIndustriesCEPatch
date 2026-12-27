using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using Verse;

namespace UFHI.Gear;

// UFC_SA_cut uses SRA's own injury worker, outside CE's DamageWorker_AddInjury patch.
[HarmonyPatch(typeof(DamageWorker_AddInjury_NoDamageFactor), "ApplyDamageToPart")]
internal static class AreaArmor
{
    private static bool IsUfpcCut(DamageDef damage) =>
        damage?.defName == "UFC_SA_cut" &&
        string.Equals(damage.modContentPack?.PackageIdPlayerFacing, "Kindseal.UFPC",
            StringComparison.OrdinalIgnoreCase);

    private static bool Prepare() => IsUfpcCut(DefDatabase<DamageDef>.GetNamedSilentFail("UFC_SA_cut"));

    private static bool IsAreaHit(DamageInfo hit) =>
        IsUfpcCut(hit.Def) && hit.Tool != null &&
        Verb_MeleeAttackCE.LastAttackVerb is Verb_MeleeAreaCE attack && hit.Tool == attack.tool;

    // Run between Turrets (First) and Arms (Last). Keep the original call and
    // its seven stack arguments intact for their non-melee branches.
    [HarmonyPriority(Priority.Normal)]
    private static IEnumerable<CodeInstruction> Transpiler(
        IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var armor = AccessTools.Method(typeof(ArmorUtility), nameof(ArmorUtility.GetPostArmorDamage));
        var check = AccessTools.Method(typeof(AreaArmor), nameof(IsAreaHit));
        var resolve = AccessTools.Method(typeof(AreaArmor), nameof(Resolve));
        int found = 0;
        foreach (var instruction in instructions)
        {
            if (!instruction.Calls(armor))
            {
                yield return instruction;
                continue;
            }

            found++;
            var original = generator.DefineLabel();
            var done = generator.DefineLabel();
            yield return new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(instruction);
            yield return new CodeInstruction(OpCodes.Call, check);
            yield return new CodeInstruction(OpCodes.Brfalse, original);
            yield return new CodeInstruction(OpCodes.Ldarga_S, (byte)1);
            yield return new CodeInstruction(OpCodes.Call, resolve);
            yield return new CodeInstruction(OpCodes.Br, done);
            yield return instruction.WithLabels(original);
            yield return new CodeInstruction(OpCodes.Nop).WithLabels(done);
        }
        if (found != 1)
            throw new InvalidOperationException(
                $"UFHI.Gear expected one ArmorUtility.GetPostArmorDamage in SRA.ApplyDamageToPart, found {found}");
    }

    private static float Resolve(Pawn pawn, float amount, float penetration, BodyPartRecord part,
        ref DamageDef damage, out bool deflected, out bool reduced, ref DamageInfo hit)
    {
        var result = ArmorUtilityCE.GetAfterArmorDamage(hit, pawn, part,
            out deflected, out reduced, out bool absorbed);
        damage = result.Def;
        hit.SetHitPart(result.HitPart);
        return absorbed ? 0f : result.Amount;
    }
}
