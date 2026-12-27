using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using Verse;
using Point = System.Numerics.Vector2;

namespace UFHI.Shields;

internal sealed partial class DeflectorBridge<TGrid, TSpan, TNetwork, TController, TRim>
{
    private void RegisterExplosions(Harmony harmony)
    {
        var interception = typeof(TGrid).Assembly.GetType("DeflectorShields.ProjectileInterception", true);
        var impact = interception.GetNestedType("ShieldImpact", BindingFlags.NonPublic)
            ?? throw new TypeLoadException("ProjectileInterception.ShieldImpact");
        GetType().GetMethod(nameof(BindExplosions), Members).MakeGenericMethod(impact)
            .Invoke(this, new object[] { harmony });
    }

    private void BindExplosions<TImpact>(Harmony harmony) where TImpact : struct
    {
        var takeImpact = Bind<Func<Map, IntVec3, Thing, ThingDef, TImpact>>(
            typeof(TImpact).DeclaringType, "TakeImpactBlast", BindingFlags.Static);
        var begin = Bind<Action<TGrid, Explosion, TImpact>>(typeof(TGrid), "BeginExplosion");
        var covering = Bind<Func<TGrid, Point, Faction, bool, int, IEnumerable<TNetwork>>>(
            typeof(TGrid), "CoveringShields");
        var blastDamage = Bind<Func<DamageDef, int, int>>(
            typeof(TGrid).Assembly.GetType("DeflectorShields.ExplosionSuppression", true),
            "BlastDamage", BindingFlags.Static);
        var shot = AccessTools.StructFieldRefAccess<TImpact, Projectile>("<Shot>k__BackingField");
        var contact = AccessTools.StructFieldRefAccess<TImpact, Point>("<Contact>k__BackingField");
        var controllerId = AccessTools.StructFieldRefAccess<TImpact, int>("<ControllerId>k__BackingField");

        // Mirror TryPayForExplosion's single lowest-ID payer, with the same
        // controller allowlist as projectile hits. UFHI owns all coverage tests.
        TNetwork Payer(TGrid grid, Point point, Faction source, int exempt)
        {
            TNetwork payer = null;
            int lowest = int.MaxValue;
            foreach (var network in covering(grid, point, source, true, exempt))
            {
                var console = Controller(network);
                if (console != null && console.thingIDNumber < lowest)
                {
                    payer = network;
                    lowest = console.thingIDNumber;
                }
            }
            return payer;
        }

        ExplosionBridge.Install(harmony, blast =>
        {
            var grid = blast.Map.GetComponent<TGrid>();
            if (grid == null)
                return false;

            var cell = blast.Position;
            var impact = takeImpact(blast.Map, cell, blast.instigator, blast.projectile);
            var point = new Point(cell.x + 0.5f, cell.z + 0.5f);
            int exempt = -1;
            if (shot(ref impact) != null)
            {
                point = contact(ref impact);
                exempt = controllerId(ref impact);
            }

            var payer = Payer(grid, point, blast.instigator?.Faction, exempt);
            if (payer != null)
            {
                hitDome(payer, point, blastDamage(blast.damType, blast.damAmount));
                return true;
            }

            begin(grid, blast, impact);
            return false;
        });

        // Only delay a pre-blast Throw if suppression is possible. This probe
        // neither consumes an impact exemption nor hits a shield.
        FragmentBurst.Install(harmony, (map, cell, source) =>
            map.GetComponent<TGrid>() is { } grid &&
            Payer(grid, new Point(cell.x + 0.5f, cell.z + 0.5f), source, -1) != null);
    }
}

internal static class ExplosionBridge
{
    private static readonly ConditionalWeakTable<ExplosionCE, object> Started = new();
    private static Func<ExplosionCE, bool> suppress;

    internal static void Install(Harmony harmony, Func<ExplosionCE, bool> trySuppress)
    {
        suppress = trySuppress;
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ExplosionCE), nameof(ExplosionCE.ExposeData)),
            postfix: new HarmonyMethod(typeof(ExplosionBridge), nameof(OnLoad)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ExplosionCE), nameof(ExplosionCE.StartExplosionCE)),
            prefix: new HarmonyMethod(typeof(ExplosionBridge), nameof(BeforeStart)) { priority = Priority.Last });
    }

    private static void OnLoad(ExplosionCE __instance)
    {
        if (Scribe.mode == LoadSaveMode.LoadingVars)
            Started.TryAdd(__instance, suppress);
    }

    private static bool BeforeStart(ExplosionCE __instance, bool __runOriginal, ref List<Thing> __1)
    {
        var burst = __1 as FragmentBurst;
        if (burst != null)
            __1 = burst.Original;

        // CE can restart the same explosion recursively during a merge, even on tick zero.
        if (!__runOriginal || __instance.GetType() != typeof(ExplosionCE) || !__instance.Spawned ||
            !Startup.AllowsAreaCheck(__instance.damType) || !Started.TryAdd(__instance, suppress) ||
            !suppress(__instance))
        {
            burst?.Release();
            return true;
        }

        burst?.Suppress();
        // Skip worker, sound, cell list and merge. Return to GenExplosionCE so
        // destroyAfterwards still handles the original explosive stack.
        __instance.Destroy(DestroyMode.Vanish);
        return false;
    }
}
