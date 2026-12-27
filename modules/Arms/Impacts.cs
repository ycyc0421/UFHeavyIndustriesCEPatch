using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using TurbojetBackpack;
using Verse;

namespace UFHI.Arms;

// These methods have a fixed Blunt hit, separate from Stun and the pawn's
// melee tool. The landing explosion already excludes directly hit pawns.
[HarmonyPatch]
internal static class JetImpact
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(PawnFlyer_Turbojet), "DoLandingImpact");
        yield return AccessTools.DeclaredMethod(typeof(PawnFlyer_TurbojetFlat), "ApplyKnockback");
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        MethodBase original)
    {
        var code = new List<CodeInstruction>(instructions);
        var blunt = AccessTools.Field(typeof(DamageDefOf), nameof(DamageDefOf.Blunt));
        bool landing = original.DeclaringType == typeof(PawnFlyer_Turbojet);
        int direct = 0;
        int area = 0;
        for (int i = 0; i + 4 < code.Count; i++)
        {
            if (!code[i].LoadsField(blunt))
                continue;

            // Blunt, amount, conv.r4, penetration, angle
            var ap = code[i + 3];
            if (code[i + 2].opcode == OpCodes.Conv_R4 && ap.Is(OpCodes.Ldc_R4, 0f) &&
                code[i + 4].Is(OpCodes.Ldc_R4, -1f))
            {
                ap.operand = 16f;
                direct++;
            }
            // Blunt, instigator, amount, penetration, sound
            else if (landing && code[i + 1].opcode == OpCodes.Ldarg_1 && ap.Is(OpCodes.Ldc_R4, 0.5f))
            {
                ap.operand = 10f;
                area++;
            }
        }
        if (direct != 1 || area != (landing ? 1 : 0))
            throw new InvalidOperationException($"UFHI.Arms unexpected Blunt calls in {original.Name}");
        return code;
    }
}

[HarmonyPatch]
internal static class Danger
{
    [HarmonyPrefix, HarmonyPatch(typeof(Bullet), "Impact")]
    private static void Impact(Bullet __instance, bool blockedByShield)
    {
        if (!blockedByShield && __instance.Spawned && __instance.def.projectile is NativeRound)
            __instance.Map.GetComponent<DangerTracker>()?.Notify_BulletAt(__instance.Position, __instance.DamageAmount);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Explosion), nameof(Explosion.StartExplosion))]
    private static void Start(Explosion __instance) => Report(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(ExplosionWithProcessing), nameof(Explosion.StartExplosion))]
    private static void Process(ExplosionWithProcessing __instance) => Report(__instance);

    private static void Report(Explosion blast)
    {
        if (!blast.Spawned || blast.damAmount <= 0 || !blast.damType.harmsHealth)
            return;

        if (blast.projectile?.projectile is not NativeRound && !Blast.IsBeam(blast) && !Blast.IsShipShell(blast)
            && !Blast.IsOrbitalBomb(blast) && !Blast.IsSplinter(blast.weapon, blast.projectile, blast.damType)
            && !Blast.IsOrbitalNarcotic(blast))
            return;

        var map = blast.Map;
        var tracker = map.GetComponent<DangerTracker>();
        var center = blast.Position;
        float radius = blast.radius;
        // The radius API indexes its own radial pattern. Keep it inside the
        // map even for orbital strikes or a detonation on a map edge.
        if (radius > 0 && radius < GenRadial.MaxRadialPatternRadius &&
            center.x >= radius && center.z >= radius &&
            center.x + radius < map.Size.x && center.z + radius < map.Size.z)
            tracker?.Notify_DangerRadiusAt(center, radius, blast.damAmount, reduceOverDistance: false);
        else
            tracker?.Notify_BulletAt(center, blast.damAmount);
    }
}
