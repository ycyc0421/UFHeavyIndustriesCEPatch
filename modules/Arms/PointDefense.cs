using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using TurbojetBackpack;
using Verse;

namespace UFHI.Arms;

// Run inside the backpack's own scan, after CompTick checks the wearer,
// toggle, drafted state and hash interval. Both lists share one launch sound.
[HarmonyPatch(typeof(CompInterceptorSystem), "TryFindAndIntercept")]
internal static class BackpackScan
{
    private static readonly AccessTools.FieldRef<CompInterceptorSystem, List<Thing>> Engaged =
        AccessTools.FieldRefAccess<CompInterceptorSystem, List<Thing>>("engagedTargets");

    private static readonly Func<ProjectileCE, Faction, bool> ReturnedBy =
        GenTypes.GetTypeInAnyAssembly("UFHI.Shields.ReturnFlight")
            ?.GetMethod("ReturnedBy", BindingFlags.Static | BindingFlags.Public,
                null, new[] { typeof(ProjectileCE), typeof(Faction) }, null)
            ?.CreateDelegate<Func<ProjectileCE, Faction, bool>>();

    internal static bool Airborne(ProjectileCE shot, Map map) =>
        shot is { Spawned: true, Destroyed: false, landed: false } && shot.Map == map &&
        shot.def.projectile is ProjectilePropertiesCE { flyOverhead: true, isInstant: false } &&
        shot is not ProjectileCE_Explosive { ticksToDetonation: > 0 } &&
        shot.Height > 0 && shot.ExactPosition.InBounds(map) && shot.Position.InBounds(map);

    private static bool HostileLauncher(ProjectileCE shot, Pawn wearer) =>
        shot.launcher != null ? shot.launcher.HostileTo(wearer)
            : shot.LauncherFaction != null && wearer.HostileTo(shot.LauncherFaction);

    internal static bool Hostile(ProjectileCE shot, Pawn wearer) =>
        ReturnedBy?.Invoke(shot, wearer.Faction) != true && HostileLauncher(shot, wearer);

    private static int Collect(int nativeCount, CompInterceptorSystem system, Pawn wearer,
        out List<ProjectileCE> incoming)
    {
        incoming = null;
        if (system.parent.def.defName is not ("TurbojetBackpack_Armed" or "TurbojetBackpack_kindseal") ||
            system.Props.interceptorProjectileDef?.defName != "Projectile_InterceptorMissile" ||
            system.Props.burstCount <= 0)
            return nativeCount;

        var map = wearer.Map;
        var engaged = Engaged(system);
        HashSet<Thing> inFlight = null;
        foreach (var thing in map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile))
        {
            if (thing is Projectile_ActiveInterceptor missile && missile.Spawned &&
                missile.def == system.Props.interceptorProjectileDef &&
                missile.intendedTarget.Thing is ProjectileCE tracked &&
                ReturnedBy?.Invoke(tracked, missile.Launcher?.Faction) != true)
            {
                inFlight ??= new HashSet<Thing>();
                inFlight.Add(tracked);
            }
            if (thing is not ProjectileCE shot || !Airborne(shot, map))
                continue;
            if (ReturnedBy?.Invoke(shot, wearer.Faction) == true)
            {
                // A later return by another shield can make the same Thing hostile again.
                engaged.Remove(shot);
                continue;
            }
            if (engaged.Contains(shot) || !HostileLauncher(shot, wearer) ||
                map.roofGrid.Roofed(shot.ExactPosition.ToIntVec3()))
                continue;

            incoming ??= new List<ProjectileCE>();
            incoming.Add(shot);
        }
        if (incoming != null && inFlight != null)
            incoming.RemoveAll(inFlight.Contains);
        return nativeCount + (incoming?.Count ?? 0);
    }

    private static void Fire(CompInterceptorSystem system, Pawn wearer, List<ProjectileCE> incoming)
    {
        if (incoming == null)
            return;

        var engaged = Engaged(system);
        foreach (var shot in incoming)
        {
            if (!Airborne(shot, wearer.Map) || engaged.Contains(shot) || !Hostile(shot, wearer))
                continue;
            BackpackLaunch.FireAt(system, wearer, shot);
            engaged.Add(shot);
        }
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator)
    {
        var count = AccessTools.PropertyGetter(typeof(List<Projectile>), nameof(List<Projectile>.Count));
        var enumerate = AccessTools.Method(typeof(List<Projectile>), nameof(List<Projectile>.GetEnumerator),
            Type.EmptyTypes);
        var incoming = generator.DeclareLocal(typeof(List<ProjectileCE>));
        int scans = 0;
        int volleys = 0;
        foreach (var code in instructions)
        {
            if (code.Calls(enumerate))
            {
                volleys++;
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code);
                yield return new CodeInstruction(OpCodes.Ldarg_1);
                yield return new CodeInstruction(OpCodes.Ldloc, incoming);
                yield return CodeInstruction.Call(typeof(BackpackScan), nameof(Fire));
            }
            yield return code;
            if (code.Calls(count))
            {
                scans++;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldarg_1);
                yield return new CodeInstruction(OpCodes.Ldloca, incoming);
                yield return CodeInstruction.Call(typeof(BackpackScan), nameof(Collect));
            }
        }
        if (scans != 1 || volleys != 1)
            throw new InvalidOperationException("UFHI.Arms unexpected CompInterceptorSystem scan");
    }
}

[HarmonyPatch(typeof(CompInterceptorSystem), "LaunchInterceptor")]
internal static class BackpackLaunch
{
    // The signature accepts only Verse.Projectile. Pass the real CE Thing
    // to both LocalTargetInfo constructors within this one synchronous call.
    // Verse.Projectile.ExposeData persists intendedTarget across save/load.
    [ThreadStatic] private static ProjectileCE launchTarget;
    private static readonly MethodInfo Launch =
        AccessTools.DeclaredMethod(typeof(CompInterceptorSystem), "LaunchInterceptor");

    internal static void FireAt(CompInterceptorSystem system, Pawn wearer, ProjectileCE shot)
    {
        var previous = launchTarget;
        try
        {
            launchTarget = shot;
            Launch.Invoke(system, new object[] { wearer, null });
        }
        finally
        {
            launchTarget = previous;
        }
    }

    private static Thing Target(Projectile native) => (Thing)native ?? launchTarget;

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var target = AccessTools.Constructor(typeof(LocalTargetInfo), new[] { typeof(Thing) });
        int found = 0;
        foreach (var code in instructions)
        {
            if (code.Is(OpCodes.Newobj, target))
            {
                found++;
                yield return CodeInstruction.Call(typeof(BackpackLaunch), nameof(Target)).MoveLabelsFrom(code);
            }
            yield return code;
        }
        if (found != 2)
            throw new InvalidOperationException("UFHI.Arms unexpected interceptor target construction");
    }
}

[HarmonyPatch]
internal static class BackpackTracking
{
    private static readonly FieldInfo TargetField =
        AccessTools.Field(typeof(Projectile_ActiveInterceptor), "targetProjectile");
    private static readonly AccessTools.FieldRef<Projectile_ActiveInterceptor, Projectile> NativeTarget =
        AccessTools.FieldRefAccess<Projectile_ActiveInterceptor, Projectile>(TargetField);

    private static Thing Target(Projectile_ActiveInterceptor missile)
    {
        if (NativeTarget(missile) is { } native)
            return native;
        if (missile.def.defName != "Projectile_InterceptorMissile" ||
            missile.intendedTarget.Thing is not ProjectileCE shot || !BackpackScan.Airborne(shot, missile.Map) ||
            (missile.Launcher is Pawn wearer && !BackpackScan.Hostile(shot, wearer)))
            return null;
        return shot;
    }

    private static void Intercept(Thing target, DestroyMode mode, Projectile_ActiveInterceptor missile)
    {
        if (target is Projectile)
        {
            target.Destroy(mode);
            return;
        }
        if (target is not ProjectileCE shot || !BackpackScan.Airborne(shot, missile.Map) ||
            (missile.Launcher is Pawn wearer && !BackpackScan.Hostile(shot, wearer)))
            return;

        // Vanish bypasses CE Impact, but a vanilla CompExplosive can still
        // detonate in PostDestroy. Disarm only the shell won by this missile.
        foreach (var comp in shot.AllComps)
            if (comp is CompExplosive explosive)
                explosive.destroyedThroughDetonation = true;
        shot.InterceptProjectile(missile, shot.ExactPosition, destroyCompletely: true);
    }

    private static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (string name in new[] { "SetInterceptTarget", "InitializeBezier", "Tick", "DoIntercept" })
            yield return AccessTools.DeclaredMethod(typeof(Projectile_ActiveInterceptor), name);
    }

    // Keep the original field and its save key for vanilla targets. Downstream
    // reads use only Thing members. All motion, contact checks, trails, audio
    // and sparks remain in the native missile. Only the final CE removal differs.
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        MethodBase original)
    {
        bool assigning = original.Name == "SetInterceptTarget";
        bool stored = false;
        var destroy = AccessTools.Method(typeof(Thing), nameof(Thing.Destroy), new[] { typeof(DestroyMode) });
        int reads = 0;
        int intercepts = 0;
        var codeList = new List<CodeInstruction>(instructions);
        for (int i = 0; i < codeList.Count; i++)
        {
            var code = codeList[i];
            if (assigning && code.StoresField(TargetField))
                stored = true;
            if (assigning && stored && code.IsLdarg(1))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code);
                yield return CodeInstruction.Call(typeof(BackpackTracking), nameof(Target));
                reads++;
            }
            else if (code.LoadsField(TargetField))
            {
                yield return CodeInstruction.Call(typeof(BackpackTracking), nameof(Target)).MoveLabelsFrom(code);
                reads++;
            }
            else if (original.Name == "DoIntercept" && code.Calls(destroy) &&
                     i >= 2 && codeList[i - 2].LoadsField(TargetField))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code);
                yield return CodeInstruction.Call(typeof(BackpackTracking), nameof(Intercept));
                intercepts++;
            }
            else
                yield return code;
        }
        if (reads == 0 || (original.Name == "DoIntercept" && intercepts != 1))
            throw new InvalidOperationException($"UFHI.Arms unexpected interceptor method {original.Name}");
    }
}
