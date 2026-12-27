using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using Verse;

namespace UFHI.Gear;

// Keep Exosuit's registered verb, including its load ID and native DoSweep.
// Resolve the optional class from its owning maneuver only when both packs exist.
internal static class DragoonSweep
{
    private static ThingDef sword;
    private static ManeuverDef sweep;
    private static ToolCE sweepTool;
    private static MethodInfo applyNative;

    internal static void Install(Harmony harmony)
    {
        sword = DefDatabase<ThingDef>.GetNamedSilentFail("KTMD_ENERGYSword");
        sweep = DefDatabase<ManeuverDef>.GetNamedSilentFail("WG_HeavySweep");
        var type = sweep?.verb?.verbClass;
        if (!string.Equals(sword?.modContentPack?.PackageIdPlayerFacing, "KindSeal.MobileDragoon",
                StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(sweep?.modContentPack?.PackageIdPlayerFacing, "Aoba.Exosuit.Framework",
                StringComparison.OrdinalIgnoreCase) ||
            sweep.requiredCapacity?.defName != "WG_HeavySweep" ||
            type?.FullName != "Exosuit.Verb_MeleeSweep" ||
            !sweep.modContentPack.assemblies.loadedAssemblies.Contains(type.Assembly))
            return;

        sweepTool = sword.tools?.Find(t => t is ToolCE && t.capacities?.Contains(sweep.requiredCapacity) == true) as ToolCE;
        if (sweepTool == null)
            return;

        applyNative = AccessTools.DeclaredMethod(type, "ApplyMeleeDamageToTarget", new[] { typeof(LocalTargetInfo) });
        var doSweep = AccessTools.DeclaredMethod(type, "DoSweep",
            new[] { typeof(LocalTargetInfo), typeof(DamageWorker.DamageResult).MakeByRefType() });
        if (applyNative?.ReturnType != typeof(DamageWorker.DamageResult) || doSweep == null)
            throw new InvalidOperationException("UFHI.Gear: Exosuit sweep signatures changed");

        harmony.Patch(doSweep, transpiler: new HarmonyMethod(typeof(DragoonSweep), nameof(TagSector)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ArmorUtilityCE), "GetDeflectDamageInfo"),
            transpiler: new HarmonyMethod(typeof(DragoonSweep), nameof(SweepDeflection)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Verb_MeleeAttackCE), "DoParry"),
            transpiler: new HarmonyMethod(typeof(DragoonSweep), nameof(Riposte)));
    }

    private static bool IsSwordSweep(Verb verb) =>
        verb?.maneuver == sweep && verb.tool == sweepTool &&
        verb.GetType() == sweep.verb.verbClass && verb.EquipmentSource?.def == sword;

    // The direct Cut already carries the sword. The sector is applied later by
    // Explosion.Tick, so give GenExplosion the same saved weapon attribution.
    private static ThingDef SectorWeapon(Verb verb) => IsSwordSweep(verb) ? sword : null;

    private static IEnumerable<CodeInstruction> TagSector(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var sound = AccessTools.Field(typeof(SoundDefOf), nameof(SoundDefOf.Pawn_Melee_Punch_Miss));
        var explosion = AccessTools.Method(typeof(GenExplosion), nameof(GenExplosion.DoExplosion));
        int call = UniqueIndex(code, op => op.Calls(explosion), "DoSweep explosion");
        int weapon = UniqueIndex(code, op => op.LoadsField(sound), "DoSweep explosion sound") + 1;
        var args = explosion.GetParameters();
        if (weapon >= call || code[weapon].opcode != OpCodes.Ldnull || args.Length <= 8 ||
            args[7].Name != "explosionSound" || args[8].Name != "weapon" || args[8].ParameterType != typeof(ThingDef))
            throw new InvalidOperationException("UFHI.Gear: Exosuit explosion weapon argument changed");

        code[weapon].opcode = OpCodes.Ldarg_0;
        code.Insert(weapon + 1, CodeInstruction.Call(typeof(DragoonSweep), nameof(SectorWeapon)));
        return code;
    }

    // Native Cut and the sector use fixed component AP and no DamageInfo.Tool.
    // CE's other sword attacks set Tool and retain all normal CE multipliers.
    private static bool IsNativeCut(DamageInfo hit) =>
        hit.Weapon == sword && hit.Def == DamageDefOf.Cut && hit.Tool == null;

    private static IEnumerable<CodeInstruction> SweepDeflection(
        IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var code = new List<CodeInstruction>(instructions);
        var last = AccessTools.PropertyGetter(typeof(Verb_MeleeAttackCE), nameof(Verb_MeleeAttackCE.LastAttackVerb));
        var blunt = AccessTools.PropertyGetter(typeof(Verb_MeleeAttackCE), nameof(Verb_MeleeAttackCE.ArmorPenetrationBlunt));
        int read = UniqueIndex(code, op => op.Calls(blunt), "CE melee blunt penetration");
        int start = read - 3;
        if (start < 0 || !code[start].Calls(last) || !code[read - 1].Calls(last) ||
            (code[start + 1].opcode != OpCodes.Brfalse_S && code[start + 1].opcode != OpCodes.Brfalse) ||
            read + 1 >= code.Count || !code[read + 1].IsStloc())
            throw new InvalidOperationException("UFHI.Gear: CE LastAttackVerb branch changed");

        // Join the very same float store as CE's melee branch. Neither the
        // global LastAttackVerb nor CE's projectile/partial deflection logic changes.
        var original = generator.DefineLabel();
        var store = generator.DefineLabel();
        var first = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[start]);
        code[start].labels.Add(original);
        code[read + 1].labels.Add(store);
        code.InsertRange(start, new[]
        {
            first,
            CodeInstruction.Call(typeof(DragoonSweep), nameof(IsNativeCut)),
            new CodeInstruction(OpCodes.Brfalse, original),
            CodeInstruction.LoadField(typeof(DragoonSweep), nameof(sweepTool)),
            CodeInstruction.LoadField(typeof(ToolCE), nameof(ToolCE.armorPenetrationBlunt)),
            new CodeInstruction(OpCodes.Br, store)
        });
        return code;
    }

    private static IEnumerable<CodeInstruction> Riposte(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var select = AccessTools.Method(typeof(Pawn_MeleeVerbs), nameof(Pawn_MeleeVerbs.TryGetMeleeVerb),
            new[] { typeof(Thing) });
        int call = UniqueIndex(code, op => op.Calls(select), "CE riposte selection");
        if (call + 2 >= code.Count || code[call + 1].opcode != OpCodes.Dup ||
            !code[call + 2].Is(OpCodes.Isinst, typeof(Verb_MeleeAttackCE)))
            throw new InvalidOperationException("UFHI.Gear: CE riposte cast changed");
        code.Insert(call + 1, CodeInstruction.Call(typeof(DragoonSweep), nameof(AdaptRiposte)));
        return code;
    }

    private static int UniqueIndex(List<CodeInstruction> code, Predicate<CodeInstruction> match, string site)
    {
        int index = code.FindIndex(match);
        if (index < 0 || code.FindIndex(index + 1, match) >= 0)
            throw new InvalidOperationException($"UFHI.Gear expected exactly one {site}");
        return index;
    }

    private static Verb AdaptRiposte(Verb selected) =>
        IsSwordSweep(selected) ? new SweepRiposte(selected) : selected;

    // Exists solely on DoParry's evaluation stack. CE still owns sound, parry
    // registration and target selection. Exosuit performs the original hit once.
    private sealed class SweepRiposte : Verb_MeleeAttackCE
    {
        private readonly Func<LocalTargetInfo, DamageWorker.DamageResult> apply;

        internal SweepRiposte(Verb native)
        {
            caster = native.caster;
            verbTracker = native.verbTracker;
            verbProps = native.verbProps;
            maneuver = native.maneuver;
            tool = native.tool;
            apply = applyNative.CreateDelegate<Func<LocalTargetInfo, DamageWorker.DamageResult>>(native);
        }

        public override DamageWorker.DamageResult ApplyMeleeDamageToTarget(LocalTargetInfo target) => apply(target);
    }
}
