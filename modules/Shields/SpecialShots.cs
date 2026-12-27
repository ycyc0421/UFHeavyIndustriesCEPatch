using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using CombatExtended;
using CombatExtended.Lasers;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace UFHI.Shields;

internal sealed partial class DeflectorBridge<TGrid, TSpan, TNetwork, TController, TRim>
{
    private delegate bool BeamTrace(Map map, Faction source, Vector3 from, Vector3 to, IntVec3 nativeHit,
                                    out TSpan span, out Vector3 contact);

    private void RegisterBeams(Harmony harmony)
    {
        var beamTrace = Bind<BeamTrace>(typeof(TGrid).Assembly.GetType("DeflectorShields.BeamInterception", true),
            "Trace", BindingFlags.Static);
        SpecialShots.InstallBeam(harmony, (beam, muzzle, from, to) =>
        {
            if (!beamTrace(beam.Map, beam.LauncherFaction, from, to, to.ToIntVec3(), out var span, out var contact))
                return false;

            // UFHI traces in the ground plane. Keep the height on CE's actual ray.
            var distance = (to - from).MagnitudeHorizontal();
            if (distance > 0f)
                contact.y = Mathf.Lerp(from.y, to.y, (contact - from).MagnitudeHorizontal() / distance);
            return ResolveHit(beam, (TNetwork)networkField.GetValue(span), span, contact, muzzle);
        });
    }
}

internal static class SpecialShots
{
    private static AccessTools.FieldRef<ProjectileCE_HeightFuse, bool> armed;
    private static Func<ProjectileCE, bool> checkDome;
    private static Func<LaserBeamCE, Vector3, Vector3, Vector3, bool> checkBeam;
    private static Action<ProjectileCE, IntVec3, IntVec3, Map> suppress;

    internal static bool FuseInstalled { get; private set; }

    internal static void InstallFuse(Harmony harmony, Func<ProjectileCE, bool> check)
    {
        armed = AccessTools.FieldRefAccess<ProjectileCE_HeightFuse, bool>("armed");
        checkDome = check;
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ProjectileCE_HeightFuse), "HeightFuseAirBurst"),
            prefix: new HarmonyMethod(typeof(SpecialShots), nameof(LiveFuse)),
            transpiler: new HarmonyMethod(typeof(SpecialShots), nameof(AtBurstPosition)));
        FuseInstalled = true;
    }

    internal static bool WillBurst(ProjectileCE_HeightFuse shot) =>
        armed(shot) && shot.ExactPosition.y <= shot.Props.aimHeightOffset;

    // Tick continues after base.Tick, including CE high-shield destruction or an earlier Impact.
    private static bool LiveFuse(ProjectileCE_HeightFuse __instance) =>
        __instance.GetType() != typeof(ProjectileCE_HeightFuse) || !__instance.Destroyed;

    private static bool CheckBurst(ProjectileCE_HeightFuse shot) =>
        shot.GetType() == typeof(ProjectileCE_HeightFuse) && shot.Spawned &&
        shot.def.projectile is ProjectilePropertiesCE { flyOverhead: true, isInstant: false } &&
        shot.ExactPosition.InBounds(shot.Map) && checkDome(shot);

    private static IEnumerable<CodeInstruction> AtBurstPosition(IEnumerable<CodeInstruction> instructions,
                                                                ILGenerator generator)
    {
        // Use CE's own interpolated point, including its exact rounding, before base.Impact.
        var code = instructions.ToList();
        var setter = AccessTools.PropertySetter(typeof(ProjectileCE), nameof(ProjectileCE.ExactPosition));
        int index = code.FindIndex(i => i.Calls(setter));
        if (index < 0 || code.Count(i => i.Calls(setter)) != 1)
            throw new InvalidOperationException("Unexpected CE height fuse position update");
        InsertCheck(code, index + 1, generator, nameof(CheckBurst), new CodeInstruction(OpCodes.Ldarg_0));
        return code;
    }

    internal static void InstallBeam(Harmony harmony, Func<LaserBeamCE, Vector3, Vector3, Vector3, bool> check)
    {
        checkBeam = check;
        suppress = AccessTools.DeclaredMethod(typeof(ProjectileCE), "RayCastSuppression")
            .CreateDelegate<Action<ProjectileCE, IntVec3, IntVec3, Map>>();
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ProjectileCE), nameof(ProjectileCE.RayCast)),
            transpiler: new HarmonyMethod(typeof(SpecialShots), nameof(AtRaySample)));
    }

    internal static void DrawToContact(LaserBeamCE beam, Vector3 muzzle, Vector3 contact)
    {
        beam.ExactPosition = beam.LastPos = contact;
        var start = new Vector3(beam.origin.x, beam.shotHeight, beam.origin.y);
        if ((contact - start).sqrMagnitude <= (muzzle - start).sqrMagnitude)
            muzzle = start;
        if (muzzle == contact)
            return;
        beam.SpawnBeam(muzzle, contact);
        suppress(beam, muzzle.ToIntVec3(), contact.ToIntVec3(), beam.Map);
    }

    private static bool CheckSample(ProjectileCE shot, Vector3 muzzle, Ray ray, int step, Vector3 sample,
                                    bool useSameHeight)
    {
        // TravelingRaycast sets useSameHeight. A delayed BeamGraphic can independently explode.
        if (useSameHeight || shot.GetType() != typeof(LaserBeamCE) || !shot.Spawned || shot.landed ||
            shot.launcher?.Map != shot.Map || !sample.InBounds(shot.Map) ||
            shot.def is not LaserBeamDefCE { beamGraphic: not null } ||
            shot.def.projectile is not ProjectilePropertiesCE { isInstant: true, flyOverhead: false, explosionDelay: 0 })
            return false;

        return checkBeam((LaserBeamCE)shot, muzzle, ray.GetPoint(step - 1), sample);
    }

    private static IEnumerable<CodeInstruction> AtRaySample(IEnumerable<CodeInstruction> instructions,
                                                           ILGenerator generator, MethodBase original)
    {
        // CE evaluates damage falloff, samples Ray.GetPoint(i), then tests terrain and things.
        // Insert at the empty stack before the enumerator's try/finally, leaving all miss paths intact.
        var code = instructions.ToList();
        var getPoint = AccessTools.DeclaredMethod(typeof(Ray), nameof(Ray.GetPoint));
        var points = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(getPoint)).ToArray();
        int sameHeight = original.GetParameters().Single(p => p.Name == "useSameHeight").Position + 1;
        if (points.Length != 3 || !code[points[0] + 1].IsStloc() || !code[points[1] + 1].IsStloc() ||
            code[points[1] - 1].opcode != OpCodes.Conv_R4 || !code[points[1] - 2].IsLdloc() ||
            (code[points[1] - 3].opcode != OpCodes.Ldloca_S && code[points[1] - 3].opcode != OpCodes.Ldloca))
            throw new InvalidOperationException("Unexpected CE RayCast sample sequence");

        int sample = points[1];
        InsertCheck(code, sample + 2, generator, nameof(CheckSample),
            new CodeInstruction(OpCodes.Ldarg_0),
            CodeInstruction.LoadLocal(code[points[0] + 1].LocalIndex()),
            CodeInstruction.LoadLocal(code[sample - 3].LocalIndex()),
            CodeInstruction.LoadLocal(code[sample - 2].LocalIndex()),
            CodeInstruction.LoadLocal(code[sample + 1].LocalIndex()),
            CodeInstruction.LoadArgument(sameHeight));
        return code;
    }

    private static void InsertCheck(List<CodeInstruction> code, int index, ILGenerator generator,
                                    string method, params CodeInstruction[] arguments)
    {
        var resume = generator.DefineLabel();
        code[index].labels.Add(resume);
        code.InsertRange(index, [.. arguments, CodeInstruction.Call(typeof(SpecialShots), method),
            new CodeInstruction(OpCodes.Brfalse, resume), new CodeInstruction(OpCodes.Ret)]);
    }
}
