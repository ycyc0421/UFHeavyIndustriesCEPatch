using System;
using System.Runtime.CompilerServices;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace UFHI.Shields;

// A scratch argument for UFHI's ProjectileReflection.TryReturn. It is never
// spawned, launched or ticked. The only live projectile is the incoming CE one.
internal sealed class ReturnPlan : Projectile
{
    internal Vector3 Start => origin;
    internal Vector3 Target => destination;

    internal ReturnPlan(ProjectileCE shot)
    {
        origin = new Vector3(shot.origin.x, 0f, shot.origin.y);
        launcher = shot.launcher;
        def = shot.def;
        // Mortar shells can specify zero speed and take a charge-dependent
        // velocity at launch. Vanilla SpeedTilesPerTick divides speed by 100.
        if (def.projectile.speed == 0f)
        {
            def = new ThingDef
            {
                projectile = new ProjectileProperties
                {
                    speed = shot.shotSpeed * 100f / GenTicks.TicksPerRealSecond,
                    flyOverhead = shot.def.projectile.flyOverhead
                }
            };
        }
    }
}

internal sealed class ReturnFlight
{
    private const int MaxReturns = 2;
    private static readonly ConditionalWeakTable<ProjectileCE, ReturnFlight> Flights = new();
    private static readonly AccessTools.FieldRef<ProjectileCE, int> LastShotLine;
    private static readonly AccessTools.FieldRef<ProjectileCE, Quaternion?> DrawRotation;
    private static readonly AccessTools.FieldRef<ProjectileCE, bool> IgnoreRoof;

    private const int LegacyFaction = -2;
    private int lastController = -1;
    private int reflectorFactionId = -1;
    private int returns;
    private int lastHitTick = -1;

    // Resolve private CE fields before registering either callback.
    static ReturnFlight()
    {
        LastShotLine = AccessTools.FieldRefAccess<ProjectileCE, int>("lastShotLine");
        DrawRotation = AccessTools.FieldRefAccess<ProjectileCE, Quaternion?>("_drawRotation");
        IgnoreRoof = AccessTools.FieldRefAccess<ProjectileCE, bool>("ignoreRoof");
    }

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ProjectileCE), nameof(ProjectileCE.ExposeData)),
            postfix: new HarmonyMethod(typeof(ReturnFlight), nameof(ExposeReturn)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ProjectileCE), "CanCollideWith",
                new[] { typeof(Thing), typeof(float).MakeByRefType() }),
            prefix: new HarmonyMethod(typeof(ReturnFlight), nameof(AllowCollision)));
    }

    internal static bool IsStandardRound(ProjectileCE shot) =>
        shot.GetType() == typeof(BulletCE) || shot.GetType() == typeof(ProjectileCE_Explosive);

    internal bool CanReturn(ProjectileCE shot)
    {
        if (returns >= MaxReturns || !IsStandardRound(shot) ||
            shot.homingAcceleration != 0f || shot.fuelTicks != 0 ||
            shot.Props.armingDelay > 0 || shot.Props.fuelTicks > 0 || shot.Props.speedGain != 0f ||
            !float.IsFinite(shot.shotSpeed) || shot.shotSpeed <= 0f)
            return false;

        var worker = shot.TrajectoryWorker.GetType();
        return worker == typeof(LerpedTrajectoryWorker) || worker == typeof(LerpedTrajectoryWorker_ExactPosDrawing)
            || worker == typeof(BallisticsTrajectoryWorker);
    }

    internal static bool SafeToAbsorb(ProjectileCE shot)
    {
        if (shot.globalTargetInfo.IsValid || shot.OffMapOrigin || shot.globalSourceInfo.IsValid ||
            shot.TrajectoryWorker.GetType().Assembly != typeof(ProjectileCE).Assembly ||
            shot.TrajectoryWorker is LegacyTrajectoryWorker)
            return false;

        foreach (var comp in shot.AllComps)
        {
            var type = comp.GetType();
            if (type == typeof(CompExplosive) && !((CompExplosive)comp).wickStarted)
                continue;
            if (type != typeof(CompFragments) && type != typeof(CompExplosiveCE) &&
                type != typeof(CompCIWSImpactHandler_Projectile) && type != typeof(CompProjectileFleck))
                return false;
        }
        return true;
    }

    internal static ReturnFlight For(ProjectileCE shot) => Flights.GetOrCreateValue(shot);

    internal static int LastReflector(ProjectileCE shot, Thing controllerLauncher) =>
        Flights.TryGetValue(shot, out var flight) ? flight.lastController : controllerLauncher?.thingIDNumber ?? -1;

    // Optional read-only entry for active defenses. Credit and CE collision
    // attribution still belong to the original launcher.
    public static bool ReturnedBy(ProjectileCE shot, Faction observer)
    {
        if (observer == null || observer.loadID < 0 || shot == null ||
            !Flights.TryGetValue(shot, out var flight) || flight.returns == 0)
            return false;

        if (flight.reflectorFactionId == LegacyFaction && shot.Spawned)
        {
            // Older saves only recorded the controller's Thing ID.
            flight.reflectorFactionId = -1;
            foreach (var thing in shot.Map.listerThings.AllThings)
            {
                if (thing.thingIDNumber != flight.lastController ||
                    thing.def.defName is not ("KT_ATFieldGenerator" or "DeflectorShieldController"))
                    continue;
                flight.reflectorFactionId = thing.Faction?.loadID ?? -1;
                break;
            }
        }
        return flight.reflectorFactionId == observer.loadID;
    }

    internal bool BeginHit()
    {
        int tick = Find.TickManager.TicksGame;
        if (lastHitTick == tick)
            return false;
        lastHitTick = tick;
        return true;
    }

    // Mirror UFHI's collision exception for the last reflecting building.
    // CE's canTargetSelf handles the original shooter independently.
    private static bool AllowCollision(ProjectileCE __instance, Thing __0, ref float __1, ref bool __result)
    {
        if (__0?.def?.defName is not ("KT_ATFieldGenerator" or "DeflectorShieldController") ||
            !Flights.TryGetValue(__instance, out var flight) || flight.lastController != __0.thingIDNumber)
            return true;

        __1 = -1f;
        __result = false;
        return false;
    }

    private static void ExposeReturn(ProjectileCE __instance)
    {
        if (Scribe.mode is not (LoadSaveMode.Saving or LoadSaveMode.LoadingVars) || !IsStandardRound(__instance))
            return;

        if (!Flights.TryGetValue(__instance, out var flight) && Scribe.mode == LoadSaveMode.Saving)
            return;

        int id = flight?.lastController ?? -1;
        int count = flight?.returns ?? 0;
        int factionId = flight?.reflectorFactionId ?? LegacyFaction;
        Scribe_Values.Look(ref id, "ufhiShieldsLastReflector", -1);
        Scribe_Values.Look(ref count, "ufhiShieldsReturnCount", 0);
        if (id >= 0)
            Scribe_Values.Look(ref factionId, "ufhiShieldsReflectorFaction", LegacyFaction);
        if (Scribe.mode == LoadSaveMode.LoadingVars && id >= 0)
        {
            flight = For(__instance);
            flight.lastController = id;
            flight.reflectorFactionId = factionId;
            flight.returns = Math.Clamp(count, 1, MaxReturns);
        }
    }

    internal bool Redirect(ProjectileCE shot, ReturnPlan plan, float height, Thing controller)
    {
        var start = plan.Start;
        start.y = MathF.Max(0f, height);
        var target = plan.Target;
        var props = shot.Props;
        var worker = shot.TrajectoryWorker;
        float speed = worker is BallisticsTrajectoryWorker ? worker.GetSpeed(shot.velocity) : shot.shotSpeed;
        if (!start.InBounds(shot.Map) || !float.IsFinite(speed) || speed <= 0f ||
            (target.x == start.x && target.z == start.z) ||
            !worker.CanReachPos(props, speed, start, target, out _))
            return false;

        float angle = worker.ShotAngle(props, start, target, speed);
        float rotation = worker.ShotRotation(props, start, target);
        float ticks = worker.GetFlightTime(angle, speed, shot.GravityPerWidth, start.y) * GenTicks.TicksPerRealSecond;
        if (!float.IsFinite(rotation) || !float.IsFinite(ticks) || ticks <= 0f || ticks >= int.MaxValue)
            return false;

        // Launch() rerolls drag and mass, resets initialSpeed, equipmentDef and
        // sound. Redirect the same instance, keeping CE's damage and AP inputs.
        shot.origin = new Vector2(start.x, start.z);
        shot.OriginIV3 = start.ToIntVec3();
        shot.Destination = new Vector2(target.x, target.z);
        shot.intendedTarget = plan.intendedTarget;
        shot.intendedTargetHeight = 0f;
        shot.canTargetSelf = true;
        shot.minCollisionDistance = 0f;
        shot.shotHeight = start.y;
        shot.shotAngle = angle;
        shot.shotRotation = rotation;
        shot.velocity = worker.GetInitialVelocity(speed, rotation, angle);
        shot.FlightTicks = 0;
        shot.ticksToImpact = Mathf.CeilToInt(ticks);
        // LerpedTrajectoryWorker uses LerpUnclamped. End on the chosen cell
        // instead of stepping beyond it by up to one tick of horizontal travel.
        shot.startingTicksToImpact = shot.ticksToImpact;
        shot.cachedPredictedPositions = null;
        LastShotLine(shot) = -1;
        DrawRotation(shot) = null;
        IgnoreRoof(shot) = false;
        // CE's ExactPosition setter also moves Thing.Position for an in-bounds start.
        shot.ExactPosition = shot.LastPos = start;
        foreach (var comp in shot.AllComps)
        {
            if (comp is CompProjectileFleck trail)
                trail.lastPos = shot.DrawPos;
        }
        lastController = controller.thingIDNumber;
        reflectorFactionId = controller.Faction?.loadID ?? -1;
        returns++;
        return true;
    }
}
