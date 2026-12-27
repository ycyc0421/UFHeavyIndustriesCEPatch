using System;
using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using TurbojetBackpack;
using UnityEngine;
using Verse;
using static ToolProbe;

internal static class DomeProbe
{
    const string HE = "Bullet_81mmMortarShell_HE";
    static ProjectileCE current;
    static Vector3 contact;
    static int launchedLarge, launchedSmall, started, suppressed;
    static readonly HashSet<Thing> fragmentSources = new();
    static readonly Dictionary<ProjectileCE, (int source, IntVec3 cell)> testFragments = new();
    static int hits, input, fuses, impacts, throws, large, small, blasts, redirects, interceptions;

    internal static void Install()
    {
        var h = new Harmony("rimdev.ufhi.qa.dome");
        HarmonyMethod Hook(string method) => new HarmonyMethod(typeof(DomeProbe), method);
        h.Patch(AccessTools.DeclaredMethod("DeflectorShields.ShieldNetwork:HitDome"), prefix: Hook(nameof(Dome)));
        h.Patch(AccessTools.DeclaredMethod(typeof(ProjectileCE_HeightFuse), "HeightFuseAirBurst"), prefix: Hook(nameof(Fuse)));
        h.Patch(AccessTools.DeclaredMethod(typeof(ProjectileCE), "Impact"), prefix: Hook(nameof(Impact)));
        h.Patch(AccessTools.DeclaredMethod(typeof(ProjectileCE), "Tick"), postfix: Hook(nameof(AfterTick)));
        h.Patch(AccessTools.DeclaredMethod(typeof(CompFragments), "Throw"), prefix: Hook(nameof(Throw)));
        h.Patch(AccessTools.DeclaredMethod(typeof(CompFragments), "FragRoutine"), prefix: Hook(nameof(Fragments)));
        h.Patch(AccessTools.DeclaredMethod(typeof(ProjectileCE), "Launch", new[] {
            typeof(Thing), typeof(Vector2), typeof(float), typeof(float), typeof(float), typeof(float),
            typeof(Thing), typeof(float) }), postfix: Hook(nameof(Launched)));
        h.Patch(AccessTools.DeclaredMethod(typeof(ExplosionCE), "StartExplosionCE"),
            prefix: Hook(nameof(Blast)), postfix: Hook(nameof(AfterBlast)));
        h.Patch(AccessTools.DeclaredMethod(typeof(ProjectileCE), "InterceptProjectile",
            new[] { typeof(object), typeof(Vector3), typeof(bool) }), prefix: Hook(nameof(Intercept)));
        if (UFHICheck.Patched)
            h.Patch(AccessTools.DeclaredMethod("UFHI.Shields.ReturnFlight:Redirect"), postfix: Hook(nameof(Returned)));
    }

    static void Dome(object __instance, int rawDamage)
    {
        if (current == null || !DeflectorProbe.Owns(__instance)) return;
        hits++;
        input += rawDamage;
        contact = current.ExactPosition;
    }

    static void Fuse(ProjectileCE __instance) { if (__instance == current) fuses++; }
    static void Impact(ProjectileCE __instance)
    {
        if (__instance != current) return;
        impacts++;
        contact = current.ExactPosition;
    }
    static void Throw(CompFragments __instance) { if (__instance.parent == current) throws++; }

    // Count the fragments requested by CE at coroutine creation. Actual flight is asynchronous.
    static void Fragments(Thing instigator, ThingDefCountClass frag)
    {
        if (current == null || instigator != current.launcher) return;
        if (frag.thingDef.defName == "Fragment_Large") large += frag.count;
        if (frag.thingDef.defName == "Fragment_Small") small += frag.count;
    }

    // StartCoroutine runs through the first yield synchronously. Count those real launches only.
    static void Launched(ProjectileCE __instance, Thing launcher)
    {
        if (fragmentSources.Contains(launcher) && __instance.def.defName is "Fragment_Large" or "Fragment_Small")
            testFragments.Add(__instance, (launcher.thingIDNumber, __instance.Position));
        if (current == null || launcher != current.launcher || !__instance.Spawned) return;
        if (__instance.def.defName == "Fragment_Large") launchedLarge++;
        if (__instance.def.defName == "Fragment_Small") launchedSmall++;
    }

    // CE continues the burst over several frames. Dispose only our launched fragments,
    // after CE has run its real first collision tick, before they reach unrelated plants.
    static void AfterTick(ProjectileCE __instance)
    {
        if (!testFragments.Remove(__instance, out var site)) return;
        Log.Message($"QA fragment source={site.source} cell={site.cell} id={__instance.thingIDNumber} def={__instance.def}");
        if (__instance.Spawned) __instance.DeSpawn();
    }

    static void PrepareBurst(Pawn pawn, IntVec3 cell)
    {
        fragmentSources.Add(pawn);
        // Keep the first tick clear of headless CE's uncached plant bounds.
        foreach (var pos in CellRect.CenteredOn(cell, 3))
            foreach (var plant in pos.GetThingList(pawn.Map).OfType<Plant>().ToArray())
                plant.DeSpawn();
        Log.Message($"QA burstsite source={pawn.thingIDNumber} cell={cell}");
    }

    static void Blast(ExplosionCE __instance)
    {
        if (current != null && __instance.projectile == current.def) blasts++;
    }

    static void AfterBlast(ExplosionCE __instance, bool __runOriginal)
    {
        if (current == null || __instance.projectile != current.def || __instance.instigator != current.launcher) return;
        if (__runOriginal) started++;
        else if (__instance.Destroyed) suppressed++;
    }

    static void Intercept(ProjectileCE __instance, bool destroyCompletely)
    {
        if (__instance == current && destroyCompletely) interceptions++;
    }

    static void Returned(ProjectileCE __0, bool __result)
    {
        if (__0 == current && __result) redirects++;
    }

    static ProjectileCE Shell(Pawn pawn, IntVec3 target, bool fuse)
    {
        var shot = (ProjectileCE)GenSpawn.Spawn(ThingDef.Named(fuse ? HE + "_HFuzed" : HE), pawn.Position, pawn.Map);
        shot.intendedTarget = target;
        shot.Launch(pawn, pawn.Position.ToIntVec2.ToVector2Shifted(), 0.5f, 0f, 1f, 100f);
        shot.ExactPosition = target.ToVector3Shifted().Yto0() + Vector3.up * 2f;
        return shot;
    }

    static void Observe(ProjectileCE shot)
    {
        current = shot;
        contact = Vector3.zero;
        launchedLarge = launchedSmall = started = suppressed = 0;
        hits = input = fuses = impacts = throws = large = small = blasts = redirects = interceptions = 0;
    }

    static void Resolve(Pawn source, IntVec3 center, string name, bool fuse)
    {
        Observe(Shell(source, center, fuse));
        try
        {
            float before = DeflectorProbe.Energy;
            Check(current.DamageAmount == (fuse ? 0 : 156) && before > 156, "Dome fixture input");
            if (fuse)
            {
                // Cross the 8 m threshold from 9 to 7 m. CE interpolates back to the center cell.
                var shell = (ProjectileCE_HeightFuse)current;
                Check(shell.Props.aimHeightOffset == 8 && shell.DamageDef == DamageDefOf.Smoke, "Height fuse settings");
                var point = center.ToVector3Shifted().Yto0();
                shell.LastPos = point + new Vector3(0, 9, -1);
                shell.ExactPosition = point + new Vector3(0, 7, 1);
                AccessTools.Field(typeof(ProjectileCE_HeightFuse), "armed").SetValue(shell, true);
                shell.Impact(null);
            }
            else current.ImpactSomething();
            float after = DeflectorProbe.Energy;
            Log.Message($"QA dome {name} type={(fuse ? "fuse" : "he")} id={current.thingIDNumber} center={contact.ToIntVec3() == center} height={contact.y} fuses={fuses} hits={hits} raw={input} energy={before}/{after} absorb={interceptions} returns={redirects} impact={impacts} blasts={blasts} throws={throws} large={large} small={small} launched={launchedLarge}/{launchedSmall} destroyed={current.Destroyed}");
            Check(current.Destroyed && contact.ToIntVec3() == center && contact.y == (fuse ? 8 : 2) &&
                fuses == (fuse ? 1 : 0) && redirects == 0,
                "Dome resolution " + name);
            if (UFHICheck.Patched)
                Check(hits == 1 && interceptions == 1 && impacts == 0 && throws == 0 &&
                    large == 0 && small == 0 && blasts == 0 && launchedLarge == 0 && launchedSmall == 0,
                    "Dome absorption " + name);
            else
                Check(fuse && hits == 0 && before == after && interceptions == 0 && impacts == 1 &&
                    throws == 1 && large == 23 && small == 38 && blasts == 1 && launchedLarge == 3 &&
                    launchedSmall == 4 && started == 1, "Unbridged fuse " + name);
        }
        finally
        {
            if (current.Spawned) current.DeSpawn();
            current = null;
        }
    }

    internal static void Airburst(Map map, bool integrated)
    {
        DeflectorProbe.WithNetwork(map, integrated, false, (start, center) =>
        {
            var pawn = UFHIEquipmentProbe.Spawn(map, start, Faction.OfAncientsHostile);
            string name = integrated ? "at" : "split";
            try
            {
                PrepareBurst(pawn, center);
                Resolve(pawn, center, name, true);
                // Evaluate both energy deltas together in evidence.py, keeping both samples on failure.
                if (UFHICheck.Patched) Resolve(pawn, center, name, false);
            }
            finally { if (pawn.Spawned) pawn.DeSpawn(); }
        }, start => ClearBlast(map, start + IntVec3.North * 22));
    }

    // CE may restart a nearby existing blast when merging. Keep these probes out of that radius.
    static bool ClearBlast(Map map, IntVec3 center) => CombatProbe.Free(map, center) &&
        CellRect.CenteredOn(center, 3).All(c => c.InBounds(map) && !c.GetThingList(map).Any(t => t is ExplosionCE));

    internal static void Ground(Map map)
    {
        DeflectorProbe.WithNetwork(map, false, false, (start, center) =>
        {
            var pawn = UFHIEquipmentProbe.Spawn(map, start, Faction.OfAncientsHostile);
            try
            {
                // Bypass the flight callback only for this independent test of paired CE bursts.
                foreach (bool enabled in new[] { true, false })
                {
                    var cell = center + IntVec3.North * (enabled ? -3 : 3);
                    PrepareBurst(pawn, cell);
                    DeflectorProbe.SuppressBlast(enabled);
                    Observe(Shell(pawn, cell, false));
                    current.ExactPosition = cell.ToVector3Shifted().Yto0();
                    float before = DeflectorProbe.Energy;
                    current.Impact(null);
                    Log.Message($"QA ground enabled={enabled} id={current.thingIDNumber} impact={impacts} blasts={blasts} started={started} suppressed={suppressed} hits={hits} raw={input} energy={before}/{DeflectorProbe.Energy} throws={throws} large={large} small={small} launched={launchedLarge}/{launchedSmall} absorb={interceptions} returns={redirects} destroyed={current.Destroyed}");
                    Check(current.Destroyed && impacts == 1 && blasts == 1 && started + suppressed == 1 &&
                        interceptions == 0 && redirects == 0, "Ground HE path " + enabled);
                    current = null;
                }
            }
            finally
            {
                if (current?.Spawned == true) current.DeSpawn();
                current = null;
                if (pawn.Spawned) pawn.DeSpawn();
            }
        }, start => ClearBlast(map, start + IntVec3.North * 19) && ClearBlast(map, start + IntVec3.North * 25));
    }

    internal static void Defense(Map map)
    {
        DeflectorProbe.WithNetwork(map, false, true, (start, center) =>
        {
            var enemy = UFHIEquipmentProbe.Spawn(map, start, Faction.OfAncientsHostile);
            Pawn wearer = null;
            Building tower = null;
            ProjectileCE friendly = null;
            Projectile_ActiveInterceptor[] Missiles() => map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile)
                .OfType<Projectile_ActiveInterceptor>().Where(p => p.Launcher == wearer).ToArray();
            try
            {
                wearer = UFHIEquipmentProbe.Spawn(map, start + IntVec3.North * 8, Faction.OfPlayer);
                wearer.drafter.Drafted = true;
                var pack = (Apparel)ThingMaker.MakeThing(ThingDef.Named("TurbojetBackpack_Armed"));
                wearer.apparel.Wear(pack);
                var defense = pack.TryGetComp<CompInterceptorSystem>();
                var scan = AccessTools.DeclaredMethod(typeof(CompInterceptorSystem), "TryFindAndIntercept");
                tower = CombatProbe.Powered(map, "KT_LaserADSTurret", TowerCell(start));
                var laser = tower.GetComp<CompLaserADS>();
                var acquire = AccessTools.DeclaredMethod(typeof(CompLaserADS), "TryFindTarget_AntiAir");
                var process = AccessTools.DeclaredMethod(typeof(CompLaserADS), "ProcessAntiAirTick");
                Check(enemy.HostileTo(wearer) && defense != null && pack.Wearer == wearer, "Defense factions");
                friendly = Shell(wearer, start + IntVec3.North * 11, false);
                Observe(Shell(enemy, center, false));
                int id = current.thingIDNumber;
                float before = DeflectorProbe.Energy;
                var returnedBy = UFHICheck.Patched
                    ? AccessTools.TypeByName("UFHI.Shields.ReturnFlight").GetMethod("ReturnedBy") : null;
                bool ReturnedBy(Faction faction) => returnedBy != null &&
                    (bool)returnedBy.Invoke(null, new object[] { current, faction });
                Check(!ReturnedBy(wearer.Faction) && !ReturnedBy(enemy.Faction), "Fresh shell marked as return");
                acquire.Invoke(laser, null);
                bool locked = laser.currentTarget == current;
                scan.Invoke(defense, new object[] { wearer });
                var missiles = Missiles();
                int aimed = missiles.Count(m => m.intendedTarget.Thing == current);
                int own = missiles.Count(m => m.intendedTarget.Thing == friendly);
                var engaged = (System.Collections.Generic.List<Thing>)AccessTools.Field(
                    typeof(CompInterceptorSystem), "engagedTargets").GetValue(defense);
                foreach (var missile in missiles) missile.DoTick();
                int flying = missiles.Count(m => m.Spawned && m.intendedTarget.Thing == current);
                Log.Message($"QA incoming id={id} locked={locked} shots={missiles.Length} aimed={aimed} own={own} flying={flying} engaged={engaged.Contains(current)}");
                int expected = UFHICheck.Patched ? 1 : 0;
                Check(locked == UFHICheck.Patched && aimed == expected && missiles.Length == expected &&
                    flying == expected && engaged.Contains(current) == UFHICheck.Patched &&
                    own == 0 && laser.currentTarget != friendly && current.Spawned, "Defense initial acquisition");
                if (UFHICheck.Patched)
                {
                    current.ImpactSomething();
                    Check(redirects == 1 && hits == 1 && current.canTargetSelf && current.Destination.y < center.z &&
                        current.LastPos == current.ExactPosition && current.Position == current.ExactPosition.ToIntVec3(),
                        "Return direction or synchronization");
                    var startOfReturn = current.ExactPosition;
                    current.DoTick();
                    Check(current.ExactPosition.z < startOfReturn.z, "No return motion");
                    process.Invoke(laser, null);
                }
                Check(current.Spawned && current.launcher == enemy && current.thingIDNumber == id &&
                    current.Height > 0 && !current.Position.Roofed(map) && !friendly.Position.Roofed(map),
                    "Return identity or scanner visibility");
                bool released = laser.currentTarget == null;
                acquire.Invoke(laser, null);
                foreach (var missile in missiles) missile.DoTick();
                scan.Invoke(defense, new object[] { wearer });
                int additional = Missiles().Length;
                bool tracked = engaged.Contains(current);
                bool ours = ReturnedBy(wearer.Faction);
                bool theirs = ReturnedBy(enemy.Faction);
                Log.Message($"QA defense id={id} hits={hits} raw={input} energy={before}/{DeflectorProbe.Energy} returns={redirects} ours={ours} theirs={theirs} tracked={tracked} released={released} clear={laser.currentTarget == null} additional={additional} intercepts={interceptions} alive={current.Spawned} friendly={friendly.Spawned} impact={impacts} blasts={blasts} throws={throws} launched={launchedLarge}/{launchedSmall}");
                Check(hits == expected && redirects == expected && released && laser.currentTarget == null &&
                    ours == UFHICheck.Patched && !theirs && !tracked && launchedLarge == 0 && launchedSmall == 0 &&
                    additional == 0 && friendly.Spawned && interceptions == 0 && current.Spawned &&
                    missiles.All(m => m.Destroyed) && impacts == 0 && blasts == 0 && throws == 0, "Backpack intercept");
            }
            finally
            {
                if (wearer != null)
                    foreach (var missile in Missiles()) missile.DeSpawn();
                if (current?.Spawned == true) current.DeSpawn();
                current = null;
                if (friendly?.Spawned == true) friendly.DeSpawn();
                CombatProbe.Remove(tower);
                if (wearer?.Spawned == true) wearer.DeSpawn();
                if (enemy.Spawned) enemy.DeSpawn();
            }
        }, start => CellRect.CenteredOn(TowerCell(start), 1).All(c => CombatProbe.Free(map, c)));
    }

    static IntVec3 TowerCell(IntVec3 start) => start + IntVec3.East * 4 + IntVec3.North * 8;
}
