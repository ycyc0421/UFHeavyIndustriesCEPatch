using System;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using Verse;

namespace UFHI.Gear
{
    // CE calls ApplyMeleeDamageToTarget directly for single-target ripostes.
    public sealed class Verb_MeleeAreaCE : Verb_MeleeAttackCE
    {
        public override bool TryCastShot()
        {
            return new AreaSwing(this, surpriseAttack).Cast();
        }

        public override DamageWorker.DamageResult ApplyMeleeDamageToTarget(LocalTargetInfo target)
        {
            // CE reads CurrentTarget for hit height, even when the hit is on a secondary pawn.
            var primary = currentTarget;
            try
            {
                currentTarget = target;
                DamageWorker.DamageResult primaryHit = null;
                foreach (var hit in DamageInfosToApply(target, isCrit))
                {
                    if (target.ThingDestroyed)
                        break;

                    var result = ApplyHit(this, target.Thing, hit);
                    // SRA discards stun-only entries. Preserve the main hit's parts and
                    // deflection even when CE yields a subsequent EMP on the same pawn.
                    if (primaryHit == null)
                        primaryHit = result;
                    else
                        primaryHit.totalDamageDealt += result.totalDamageDealt;
                }
                return primaryHit ?? new DamageWorker.DamageResult();
            }
            finally
            {
                currentTarget = primary;
                isCrit = false;
            }
        }

        internal static DamageWorker.DamageResult ApplyHit(Verb_MeleeAttackCE verb, Thing victim, DamageInfo hit)
        {
            var previousAttack = LastAttackVerb;
            try
            {
                LastAttackVerb = verb;
                return victim.TakeDamage(hit);
            }
            finally
            {
                LastAttackVerb = previousAttack;
            }
        }

        // Keep SRA's selection, roll order, extension modifiers, effects and XP.
        // Only the transient UFHI swing uses CE's per-target chance calculations.
        [HarmonyPatch]
        private static class AreaChances
        {
            private static readonly Func<Verb_MeleeAttackCE, LocalTargetInfo, float> Hit =
                AccessTools.DeclaredMethod(typeof(Verb_MeleeAttackCE), "GetHitChance")
                    .CreateDelegate<Func<Verb_MeleeAttackCE, LocalTargetInfo, float>>();

            private static readonly Func<Verb_MeleeAttackCE, Pawn, float> Dodge =
                AccessTools.DeclaredMethod(typeof(Verb_MeleeAttackCE), "GetDodgeChance")
                    .CreateDelegate<Func<Verb_MeleeAttackCE, Pawn, float>>();

            [HarmonyPrefix, HarmonyPatch(typeof(Verb_MeleeAttackDamage_AOE), "GetNonMissChance")]
            private static bool HitChance(Verb_MeleeAttackDamage_AOE __instance, LocalTargetInfo target, ref float __result)
            {
                if (__instance is not AreaSwing swing)
                    return true;

                __result = Hit(swing.Attack, target);
                return false;
            }

            [HarmonyPrefix, HarmonyPatch(typeof(Verb_MeleeAttackDamage_AOE), "GetDodgeChance")]
            private static bool DodgeChance(Verb_MeleeAttackDamage_AOE __instance, LocalTargetInfo target, ref float __result)
            {
                if (__instance is not AreaSwing swing)
                    return true;

                __result = 0f;
                if (!swing.Attack.surpriseAttack && target.Thing is Pawn pawn &&
                    !pawn.Downed && pawn.GetPosture() == PawnPosture.Standing)
                    __result = Dodge(swing.Attack, pawn);
                return false;
            }
        }

        // Only the registered CE verb owns damage and participates in saving.
        private sealed class AreaSwing : Verb_MeleeAttackDamage_AOE
        {
            public readonly Verb_MeleeAreaCE Attack;

            public AreaSwing(Verb_MeleeAreaCE attack, bool surprise)
            {
                Attack = attack;
                caster = attack.caster;
                verbTracker = attack.verbTracker;
                verbProps = attack.verbProps;
                maneuver = attack.maneuver;
                tool = attack.tool;
                currentTarget = attack.CurrentTarget;
                surpriseAttack = surprise;
            }

            public bool Cast() => base.TryCastShot();

            protected override DamageWorker.DamageResult ApplyMeleeDamageToTarget(LocalTargetInfo target)
                => Attack.ApplyMeleeDamageToTarget(target);
        }
    }
}
