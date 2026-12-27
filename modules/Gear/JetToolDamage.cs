using CombatExtended;
using HarmonyLib;
using RimWorld;
using TurbojetBackpack;
using Verse;

namespace UFHI.Gear;

[StaticConstructorOnStartup]
internal static class Startup
{
    static Startup()
    {
        var harmony = new Harmony("rimdev.ufhi.ce17.gear");
        harmony.PatchAll(typeof(Startup).Assembly);
        DragoonSweep.Install(harmony);
    }
}

// Landing and dash share this one tool hit. The flyer selects the victim and
// strongest tool separately for the pawn and its melee weapon.
[HarmonyPatch(typeof(PawnFlyer_Turbojet), "ApplyToolDamage")]
internal static class JetToolDamage
{
    private static bool Prefix(Pawn attacker, Pawn victim, Tool tool, Thing weapon)
    {
        if (tool is not ToolCE || tool.capacities.NullOrEmpty())
            return true;

        var verbs = weapon == null
            ? attacker.VerbTracker?.AllVerbs
            : weapon.TryGetComp<CompEquippable>()?.AllVerbs;
        if (verbs == null)
            return true;

        foreach (var verb in verbs)
        {
            if (verb is not Verb_MeleeAttackCE attack || attack.tool != tool ||
                attack.maneuver?.requiredCapacity != tool.capacities[0])
                continue;

            // Match the flyer's damage formula. Casting the verb here would cause
            // another attack, including a second cone on area weapons.
            var damage = attack.verbProps.meleeDamageDef ?? DamageDefOf.Blunt;
            float penetration = damage.armorCategory == DamageArmorCategoryDefOf.Sharp
                ? attack.ArmorPenetrationSharp
                : attack.ArmorPenetrationBlunt;
            float amount = tool.power * attacker.GetStatValue(StatDefOf.MeleeDamageFactor);
            var hit = new DamageInfo(damage, amount, penetration, -1f, attacker, null, weapon?.def);
            hit.SetBodyRegion(BodyPartHeight.Undefined, BodyPartDepth.Outside);
            hit.SetTool(tool);
            Verb_MeleeAreaCE.ApplyHit(attack, victim, hit);
            return false;
        }
        return true;
    }
}
