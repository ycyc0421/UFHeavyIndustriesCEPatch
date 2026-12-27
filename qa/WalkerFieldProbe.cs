using System;
using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using UnityEngine;
using Verse;
using static ToolProbe;

// An independent, fully charged pawn for each primary. Child flights keep
// the original launcher, target, equipment, order and shield left by the parent.
internal static class WalkerFieldProbe
{
    const string Child = "KT_Bullet_shield_overloader";
    const string Pistol = "KT_Plasma_Pistol";
    const string Rifle = "KT_Plasmagun";
    const string Cannon = "Gun_KTPLASMACANNON";
    static Pawn shooter, walker;
    static CompProjectileInterceptor field;
    static StunHandler shieldStun;
    static readonly List<(Projectile shot, Projectile parent)> flights = new();
    static readonly List<Explosion> explosions = new();
    static Thing current;
    static int checks, inward, crossingsOn, intercepted, blocked, breaks, notifications;
    static int impacts, resolves, stages, empStages, requests, starts, electrical;
    static float empInput, electricInput, remaining, dealt;
    static string segment;

    internal static bool TrackLaunch(Projectile shot, Projectile parent)
    {
        if (shooter == null || shot.Launcher != shooter) return false;
        flights.Add((shot, parent));
        return true;
    }

    internal static bool Impact(Projectile shot, bool byShield)
    {
        if (shot != current) return false;
        impacts++;
        if (byShield) blocked++;
        return true;
    }

    internal static void Resolve(Projectile shot)
    {
        if (shot == current) resolves++;
    }

    internal static bool Stage(Projectile shot, MultiExplosionProperties properties)
    {
        if (shot != current) return false;
        stages++;
        if (properties.damageDef == DamageDefOf.EMP)
        {
            empStages++;
            Log.Message($"QA perimeteremp id={shot.thingIDNumber} amount={properties.damageAmount}");
        }
        return true;
    }

    internal static void Blast()
    {
        if (current != null) requests++;
    }

    internal static void Start(Explosion explosion)
    {
        if (current == null || explosion.instigator != shooter || explosions.Contains(explosion)) return;
        explosions.Add(explosion);
        starts++;
        Log.Message($"QA perimeterblast id={current.thingIDNumber} explosion={explosion.thingIDNumber} damage={explosion.damType} amount={explosion.damAmount}");
    }

    static float Radius(Vector3 p) => (p - walker.Position.ToVector3Shifted()).Yto0().magnitude;

    static void Segment(Vector3 from, Vector3 to)
    {
        checks++;
        float a = Radius(from), b = Radius(to);
        bool crosses = a > field.Props.radius && b < field.Props.radius;
        if (crosses)
        {
            inward++;
            if (field.Active) crossingsOn++;
        }
        if (crosses || inward == 0) segment = $"{a:R}/{b:R}";
    }

    static void Native(CompProjectileInterceptor __instance, Projectile projectile,
        Vector3 lastExactPos, Vector3 newExactPos)
    {
        if (current == projectile && __instance == field) Segment(lastExactPos, newExactPos);
    }

    static void NativeResult(CompProjectileInterceptor __instance, Projectile projectile, bool __result)
    {
        if (current == projectile && __instance == field && __result) intercepted++;
    }

    static void Control(ProjectileCE __instance, CompProjectileInterceptor interceptorComp)
    {
        if (current == __instance && interceptorComp == field) Segment(__instance.LastPos, __instance.ExactPosition);
    }

    static void ControlResult(ProjectileCE __instance, CompProjectileInterceptor interceptorComp, bool __result)
    {
        if (current == __instance && interceptorComp == field && __result) intercepted++;
    }

    static void Break(CompProjectileInterceptor __instance)
    {
        if (current != null && __instance == field) breaks++;
    }

    static void Notify(StunHandler __instance, DamageInfo dinfo)
    {
        if (current == null || __instance != shieldStun || dinfo.Def != DamageDefOf.EMP) return;
        notifications++;
        empInput += dinfo.Amount;
    }

    static void BeforeDamage(Thing __instance, DamageInfo dinfo)
    {
        if (current == null || __instance != walker || dinfo.Def != CE_DamageDefOf.Electrical) return;
        electrical++;
        electricInput += dinfo.Amount;
    }

    static void Damage(Thing __instance, DamageInfo dinfo, DamageWorker.DamageResult __result)
    {
        if (current == null || __instance != walker || dinfo.Def != CE_DamageDefOf.Electrical) return;
        remaining += dinfo.Amount;
        dealt += __result.totalDamageDealt;
    }

    static void Install()
    {
        var h = new Harmony("rimdev.ufhi.qa.walkerfield");
        HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(WalkerFieldProbe), name);
        var type = typeof(CompProjectileInterceptor);
        h.Patch(AccessTools.DeclaredMethod(type, "CheckIntercept"), Hook(nameof(Native)), Hook(nameof(NativeResult)));
        h.Patch(AccessTools.DeclaredMethod(typeof(ProjectileCE), "CheckIntercept"),
            Hook(nameof(Control)), Hook(nameof(ControlResult)));
        h.Patch(AccessTools.DeclaredMethod(type, "BreakShieldEmp"), prefix: Hook(nameof(Break)));
        h.Patch(AccessTools.DeclaredMethod(typeof(StunHandler), "Notify_DamageApplied"), prefix: Hook(nameof(Notify)));
        var beforeDamage = Hook(nameof(BeforeDamage));
        beforeDamage.priority = Priority.First;
        h.Patch(AccessTools.DeclaredMethod(typeof(Thing), "TakeDamage"), beforeDamage, Hook(nameof(Damage)));
    }

    static string Burns()
    {
        var burns = walker.health.hediffSet.hediffs.Where(h => h.def.defName == "ElectricalBurn").ToArray();
        return $"{burns.Length}:{burns.Sum(h => h.Severity):R}";
    }

    static void Fly(Thing shot, string path, int seed, string role, int parentId)
    {
        current = shot;
        checks = inward = crossingsOn = intercepted = blocked = breaks = notifications = 0;
        impacts = resolves = stages = empStages = requests = starts = electrical = 0;
        empInput = electricInput = remaining = dealt = 0;
        segment = "none";
        int hp = field.currentHitPoints;
        bool active = field.Active;
        int stun = shieldStun.StunTicksLeft;
        int body = walker.stances.stunner.StunTicksLeft;
        string burns = Burns();
        var barrier = walker.health.hediffSet.GetFirstHediffOfDef(HediffDef.Named("KT_battlewalker_Hediff"))
            .TryGetComp<HediffComp_SRABarrier>();
        float inner = barrier.CurrentBarrier;
        var native = shot as Projectile;
        float origin = Radius(native?.ExactPosition ?? ((ProjectileCE)shot).ExactPosition);
        float damage = native?.DamageAmount ?? ((ProjectileCE)shot).DamageAmount;
        int ticks = 0;
        try
        {
            while (shot.Spawned && ticks < 120)
            {
                shot.DoTick();
                ticks++;
            }
            Log.Message($"QA perimeter path={path} seed={seed} pawn={walker.thingIDNumber} role={role} id={shot.thingIDNumber} " +
                $"def={shot.def} gun={native?.EquipmentDef?.defName ?? "none"} parent={parentId} damage={damage} " +
                $"radius={field.Props.radius} origin={origin:R} segment={segment} checks={checks} inward={inward} live={crossingsOn} " +
                $"intercept={intercepted} impact={impacts} blocked={blocked} break={breaks} notify={notifications} emp={empInput} " +
                $"active={active}/{field.Active} hp={hp}/{field.currentHitPoints} shieldTicks={stun}/{shieldStun.StunTicksLeft} " +
                $"fromEMP={shieldStun.StunFromEMP} pawnTicks={body}/{walker.stances.stunner.StunTicksLeft} " +
                $"electrical={electrical} input={electricInput} remaining={remaining} dealt={dealt} burns={burns}/{Burns()} " +
                $"barrier={inner}/{barrier.CurrentBarrier} resolves={resolves} stages={stages} empStages={empStages} " +
                $"requests={requests} starts={starts} ticks={ticks} destroyed={shot.Destroyed}");
            Check(shot.Destroyed && intercepted <= 1 && breaks <= 1, "Walker field flight " + shot.def);
            if (role == "control")
                Check(intercepted == 1 && field.currentHitPoints < hp && field.Active && breaks == 0,
                    "FMJ walker positive control");
            if (role == "direct")
                Check(native.DamageDef == DamageDefOf.EMP && damage == 640 && crossingsOn == 1 &&
                    intercepted == 1 && blocked == 1 && breaks == 1 && notifications == 1 &&
                    hp - field.currentHitPoints == 640, "Direct overloader field contact");
            if (role == "child" || role == "direct")
                Check(impacts == 1 && resolves == 1 && blocked == intercepted && stages == 0 &&
                    requests == 0 && starts == 0, "Overloader impact or explosion");
        }
        finally { current = null; }
    }

    static void Primary(string path, string gunName, IntVec3 edge)
    {
        if (path == "direct")
        {
            var child = (Projectile)GenSpawn.Spawn(ThingDef.Named(Child), shooter.Position, shooter.Map);
            child.Launch(shooter, walker, walker, ProjectileHitFlags.IntendedTarget);
            return;
        }
        var gun = (ThingWithComps)ThingMaker.MakeThing(ThingDef.Named(gunName));
        gun.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
        shooter.equipment.AddEquipment(gun);
        var verb = shooter.equipment.PrimaryEq.PrimaryVerb;
        if (path == "verb" || path == "verbEdge")
        {
            var mag = gun.TryGetComp<CompAmmoUser>();
            if (mag != null) mag.CurMagCount = mag.MagSize;
            Thing aim = path == "verb" ? walker : edge.GetEdifice(shooter.Map);
            Check(aim != null && verb.TryStartCastOn(aim), "Walker cast " + gunName);
            if (verb.WarmupTime > 0) verb.WarmupComplete();
            verb.Reset();
        }
        else
        {
            var parent = (Projectile)GenSpawn.Spawn(verb.verbProps.defaultProjectile, shooter.Position, shooter.Map);
            parent.Launch(shooter, edge, edge, ProjectileHitFlags.IntendedTarget, equipment: gun);
        }
        Check(flights.Count == 1 && flights[0].shot.def == verb.verbProps.defaultProjectile &&
            flights[0].shot.EquipmentDef == gun.def, "Walker primary " + gunName);
    }

    static void Trial(Map map, IntVec3 origin, string path, string gun, int seed)
    {
        var center = origin + IntVec3.North * 12;
        var edge = center + IntVec3.South * 6 + IntVec3.East;
        ProjectileCE fmj = null;
        Thing wall = null;
        try
        {
            shooter = UFHIEquipmentProbe.Spawn(map, origin, Faction.OfPlayer);
            walker = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDef.Named("KT_Main_battlewalker"),
                Faction.OfMechanoids, forceGenerateNewPawn: true));
            GenSpawn.Spawn(walker, center, map);
            field = walker.GetComp<CompProjectileInterceptor>();
            Check(field != null && field.parent == walker && field.Active && walker.HostileTo(shooter) &&
                map.listerThings.ThingsInGroup(ThingRequestGroup.ProjectileInterceptor).Contains(walker) &&
                field.Props.radius == 6 && field.Props.interceptGroundProjectiles &&
                field.Props.disarmedByEmpForTicks == 900 && field.currentHitPoints == 6400 &&
                field.HitPointsMax == 6400, "Walker interceptor not charged or registered");
            shieldStun = (StunHandler)AccessTools.Field(typeof(CompProjectileInterceptor), "stunner").GetValue(field);
            Check(!shieldStun.Stunned && !walker.stances.stunner.Stunned, "Preexisting walker stun");
            Rand.PushState(seed);
            try
            {
                if (path == "fmj")
                {
                    // Same center line. CE samples an intended Pawn's uncached
                    // sprite bounds even on flight segments well outside R6.
                    fmj = CombatProbe.Bullet(map, origin, shooter, center);
                    Fly(fmj, path, seed, "control", -1);
                    return;
                }
                if (path == "verbEdge")
                    wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), edge, map);
                Primary(path, gun, edge);
                var primary = flights.Single().shot;
                Fly(primary, path, seed, path == "direct" ? "direct" : "mother", -1);
                int expected = path == "direct" ? 0 : gun == Cannon ? 4 : 2;
                Check(flights.Count == expected + 1, "Natural child count " + gun);
                for (int i = 1; i <= expected; i++)
                {
                    var (shot, parent) = flights[i];
                    Check(parent == primary && shot.Launcher == shooter && shot.def.defName == Child &&
                        shot.EquipmentDef == primary.EquipmentDef, "Walker child lineage");
                    Fly(shot, path, seed, "child", parent.thingIDNumber);
                }
            }
            finally { Rand.PopState(); }
        }
        finally
        {
            foreach (var flight in flights)
                if (flight.shot.Spawned) flight.shot.DeSpawn();
            flights.Clear();
            if (fmj?.Spawned == true) fmj.DeSpawn();
            // End each synchronous trial before any pending blast wave can enter a later trial.
            foreach (var blast in explosions)
                if (blast.Spawned) blast.DeSpawn();
            explosions.Clear();
            if (wall?.Spawned == true) wall.Destroy();
            if (walker?.Spawned == true) walker.DeSpawn();
            if (shooter?.Spawned == true) shooter.DeSpawn();
            walker = shooter = null;
            field = null;
            shieldStun = null;
        }
    }

    internal static void Run(Map map)
    {
        Install();
        var origin = CombatProbe.Lane(map, c =>
        {
            // A cannon blast notifies wildlife within R4 + 7. Avoid repeated
            // flee jobs during the synchronous batch without altering wildlife.
            var edge = c + IntVec3.North * 6 + IntVec3.East;
            return CombatProbe.Free(map, edge) && map.mapPawns.AllPawnsSpawned.All(p =>
                p.Faction != null || !p.Position.InHorDistOf(edge, 12f));
        });
        Trial(map, origin, "fmj", null, 1460);
        Trial(map, origin, "direct", null, 1461);
        // Near-edge aim is controlled. SRA chooses all child positions and targets.
        foreach (var gun in new[] { Pistol, Rifle, Cannon })
            for (int seed = 1462; seed < 1466; seed++)
                Trial(map, origin, "edge", gun, seed);
        Trial(map, origin, "verb", Pistol, 1466);
        Trial(map, origin, "verb", Rifle, 1467);
        foreach (var gun in new[] { Pistol, Rifle })
            for (int seed = 1468; seed < 1471; seed++)
                Trial(map, origin, "verbEdge", gun, seed);
    }
}
