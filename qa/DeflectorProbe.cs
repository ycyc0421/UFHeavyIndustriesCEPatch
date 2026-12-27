using System;
using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using Verse;
using static ToolProbe;

// Use UFHI's real span index and CE's live collision loop. Only supply power,
// choose a mode and advance the isolated network's startup clock.
internal static class DeflectorProbe
{
    static object network;
    static Building controller;
    static ProjectileCE incoming;
    static int hits, plans, returns;

    static void Hit(object __instance)
    {
        if (network != null && __instance == network) hits++;
    }

    static void Plan(Thing __1, bool __result)
    {
        if (controller != null && __1 == controller && __result) plans++;
    }

    static void Redirect(ProjectileCE __0, object[] __args, bool __result)
    {
        if (incoming == null || __0 != incoming || !__result) return;
        Check(__args[3] is int id ? id == controller.thingIDNumber : ReferenceEquals(__args[3], controller),
            "Unexpected redirect controller");
        returns++;
    }

    static readonly IntVec3[] offsets = {
        new(-5, 0, -5), new(-5, 0, 5), new(5, 0, 5), new(5, 0, -5)
    };

    static bool Space(Map map, IntVec3 start)
    {
        var center = start + IntVec3.North * 22;
        return offsets.All(o => CombatProbe.Free(map, center + o))
            && CellRect.CenteredOn(center + IntVec3.East * 2, 1).All(c => CombatProbe.Free(map, c))
            && Enumerable.Range(13, 10).All(i => CombatProbe.Free(map, start + IntVec3.North * i));
    }

    internal static void Run(Map map)
    {
        var harmony = new Harmony("rimdev.ufhi.qa.deflector");
        HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(DeflectorProbe), name);
        harmony.Patch(AccessTools.DeclaredMethod("DeflectorShields.ShieldNetwork:HitSurface"), postfix: Hook(nameof(Hit)));
        harmony.Patch(AccessTools.DeclaredMethod("DeflectorShields.ProjectileReflection:TryReturn"), postfix: Hook(nameof(Plan)));
        if (UFHICheck.Patched)
            harmony.Patch(AccessTools.DeclaredMethod("UFHI.Shields.ReturnFlight:Redirect"), postfix: Hook(nameof(Redirect)));

        WithNetwork(map, false, true, (start, center) => Surface(map, start, center));
    }

    internal static float Energy => (float)AccessTools.Field(network.GetType(), "energy").GetValue(network);
    internal static bool Owns(object instance) => network != null && instance == network;
    internal static void SuppressBlast(bool enabled) =>
        AccessTools.Field(controller.GetType(), "BlastSuppressionEnabled").SetValue(controller, enabled);

    internal static void WithNetwork(Map map, bool integrated, bool reflect, Action<IntVec3, IntVec3> run,
        Func<IntVec3, bool> extra = null)
    {
        var grid = map.components.Single(c => c.GetType().FullName == "DeflectorShields.ShieldGrid");
        var start = CombatProbe.Lane(map, c => Space(map, c) && (extra == null || extra(c)));
        var center = start + IntVec3.North * 22;
        var devices = new List<Building>();
        try
        {
            string name = integrated ? "KT_ATFieldGenerator" : "DeflectorShieldController";
            controller = CombatProbe.Powered(map, name, center + IntVec3.East * 2);
            devices.Add(controller);
            var type = controller.GetType();
            AccessTools.Field(type, "Enabled").SetValue(controller, true);
            AccessTools.Field(type, "ReflectionEnabled").SetValue(controller, reflect);
            SuppressBlast(false);
            var mode = AccessTools.Field(type, "Mode");
            mode.SetValue(controller, Enum.Parse(mode.FieldType, "Strict"));
            foreach (var offset in integrated ? Array.Empty<IntVec3>() : offsets)
            {
                var projector = CombatProbe.Powered(map, "DeflectorShieldProjector", center + offset);
                devices.Add(projector);
                AccessTools.Field(projector.GetType(), "Order").SetValue(projector, devices.Count - 1);
            }
            network = AccessTools.DeclaredMethod(grid.GetType(), "Group").Invoke(grid, new object[] { controller });
            var refresh = AccessTools.DeclaredMethod(grid.GetType(), "Refresh");
            for (int tick = 1; tick <= 650; tick++)
                refresh.Invoke(grid, new object[] { network, true, tick % 30 == 0 });
            Check((bool)AccessTools.Property(network.GetType(), "Active").GetValue(network), "Inactive " + name);
            run(start, center);
        }
        finally
        {
            network = null;
            controller = null;
            devices.Reverse();
            foreach (var device in devices) CombatProbe.Remove(device);
        }
    }

    static void Surface(Map map, IntVec3 start, IntVec3 center)
    {
        float before = Energy;
        var pawn = UFHIEquipmentProbe.Spawn(map, start, Faction.OfPlayer);
        try
        {
            hits = plans = returns = 0;
            incoming = CombatProbe.Bullet(map, start, pawn, center);
            int id = incoming.thingIDNumber;
            for (int tick = 0; tick < 30 && incoming.Spawned && hits == 0 && incoming.ExactPosition.z < center.z; tick++)
                incoming.DoTick();
            float contact = incoming.ExactPosition.z;
            bool reverse = incoming.Spawned && incoming.canTargetSelf && incoming.Destination.y < contact;
            if (reverse) incoming.DoTick();
            Log.Message($"QA split Bullet_556x45mmNATO_FMJ id={id} hits={hits} plans={plans} returns={returns} reverse={reverse} z={contact}/{incoming.ExactPosition.z} energy={before}/{Energy}");
            Check(incoming.thingIDNumber == id && incoming.launcher == pawn, "Split projectile identity");
            if (UFHICheck.Patched)
                Check(hits == 1 && plans == 1 && returns == 1 && reverse && incoming.ExactPosition.z < contact,
                    "Split shield expected one surface hit and one redirected flight");
            else
                Check(hits == 0 && plans == 0 && returns == 0 && !reverse && contact >= center.z,
                    "Baseline CE did not cross the split shield");
        }
        finally
        {
            if (incoming?.Spawned == true) incoming.DeSpawn();
            incoming = null;
            if (pawn?.Spawned == true) pawn.DeSpawn();
        }
    }
}
