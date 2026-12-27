using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using SRA;
using Verse;
using static ToolProbe;

// FamilyProbe already drives the three parents and all eight children.
// Attribute events to the child Impact call, never to the parent's EMP.
[StaticConstructorOnStartup]
internal static class PayloadProbe
{
    const string Child = "KT_Bullet_shield_overloader";
    static readonly Dictionary<int, Projectile> parents = new();
    static Projectile sample, active, parent;
    static Pawn victim;
    static int stages, explosions, starts, damage, resolved, contacts;

    static PayloadProbe()
    {
        try
        {
            var h = new Harmony("rimdev.ufhi.qa.payload");
            HarmonyMethod Hook(string method) => new HarmonyMethod(typeof(PayloadProbe), method);
            var multi = typeof(Projectile_MultiExplosive);
            h.Patch(AccessTools.DeclaredMethod(multi, "LaunchAdditionalBullets"), Hook(nameof(Enter)), Hook(nameof(Leave)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "Launch", new[] {
                typeof(Thing), typeof(UnityEngine.Vector3), typeof(LocalTargetInfo), typeof(LocalTargetInfo),
                typeof(ProjectileHitFlags), typeof(bool), typeof(Thing), typeof(ThingDef) }), postfix: Hook(nameof(Launch)));
            h.Patch(AccessTools.DeclaredMethod(multi, "Impact"), Hook(nameof(Begin)), Hook(nameof(End)));
            h.Patch(AccessTools.DeclaredMethod(multi, "Explode"), prefix: Hook(nameof(Resolve)));
            h.Patch(AccessTools.DeclaredMethod(multi, "ExecuteExplosion"), prefix: Hook(nameof(Stage)));
            h.Patch(AccessTools.DeclaredMethod(typeof(GenExplosion), "DoExplosion"), prefix: Hook(nameof(Blast)));
            foreach (var type in new[] { typeof(Explosion), typeof(ExplosionWithProcessing) })
                h.Patch(AccessTools.DeclaredMethod(type, "StartExplosion"), prefix: Hook(nameof(Start)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Thing), "TakeDamage"), prefix: Hook(nameof(Damage)));
        }
        catch (Exception error) { Log.Error("QA failed payloadHooks " + error); }
    }

    static void Enter(Projectile __instance) => parent = __instance;
    static void Leave() => parent = null;
    static void Launch(Projectile __instance)
    {
        if (WalkerFieldProbe.TrackLaunch(__instance, parent)) return;
        if (parent != null && __instance.def.defName == Child)
            parents.Add(__instance.thingIDNumber, parent);
    }

    static void Begin(Projectile __instance, Thing hitThing, bool blockedByShield)
    {
        if (WalkerFieldProbe.Impact(__instance, blockedByShield)) return;
        if (__instance.def.defName != Child) return;
        active = __instance;
        stages = explosions = starts = damage = resolved = 0;
        if (active == sample && hitThing == victim) contacts++;
    }

    static void Resolve(Projectile __instance)
    {
        WalkerFieldProbe.Resolve(__instance);
        if (active == __instance) resolved++;
    }

    static void Stage(Projectile __instance, MultiExplosionProperties properties)
    {
        if (WalkerFieldProbe.Stage(__instance, properties)) return;
        if (active == __instance) stages++;
        if (properties.damageDef == DamageDefOf.EMP && __instance.def.defName is
            "Bullet_KT_Plasma_Pistol" or "Bullet_KT_Plasmagun" or "Bullet_KTPLASMACANNON")
            Log.Message($"QA parentemp {__instance.def} id={__instance.thingIDNumber} amount={properties.damageAmount}");
    }

    static void Blast()
    {
        WalkerFieldProbe.Blast();
        if (active != null) explosions++;
    }

    static void Start(Explosion __instance)
    {
        WalkerFieldProbe.Start(__instance);
        if (active != null && __instance.projectile == active.def) starts++;
    }

    static void Damage()
    {
        if (active != null) damage++;
    }

    static void End(Projectile __instance)
    {
        if (__instance != active) return;
        int id = active.thingIDNumber;
        parents.TryGetValue(id, out var origin);
        string source = active == sample ? "direct" : active.EquipmentDef?.defName;
        Log.Message($"QA payload {source} id={id} parent={origin?.thingIDNumber ?? -1} resolved={resolved} stages={stages} blasts={explosions} starts={starts} damage={damage} destroyed={active.Destroyed}");
        parents.Remove(id);
        active = null;
    }

    static CompShield ChargedBelt(Pawn pawn)
    {
        var belt = (Apparel)ThingMaker.MakeThing(ThingDef.Named("Apparel_ShieldBelt"));
        pawn.apparel.Wear(belt);
        var shield = belt.TryGetComp<CompShield>();
        for (int i = 0; i < 600; i++) shield.CompTick();
        Check(shield.Energy > 0 && shield.ShieldState == ShieldState.Active, "Overload belt inactive");
        return shield;
    }

    internal static void Run(Pawn shooter)
    {
        var cell = shooter.Position + IntVec3.North * 10;
        victim = UFHIEquipmentProbe.Spawn(shooter.Map, cell, Faction.OfAncientsHostile);
        try
        {
            var shield = ChargedBelt(victim);
            float before = shield.Energy;
            contacts = 0;
            sample = (Projectile)GenSpawn.Spawn(ThingDef.Named(Child), shooter.Position, shooter.Map);
            Check(sample.DamageDef == DamageDefOf.EMP && sample.DamageAmount == 640 &&
                sample.def.projectile.explosionRadius == 1, "Overloader input");
            sample.Launch(shooter, victim, victim, ProjectileHitFlags.IntendedTarget);
            for (int i = 0; i < 90 && sample.Spawned; i++) sample.DoTick();
            float after = shield.Energy;
            // An independent belt remains sensitive even if the child depleted the first one.
            var control = ChargedBelt(shooter);
            float charged = control.Energy;
            var emp = new DamageInfo(DamageDefOf.EMP, 640, 1, 0, shooter, null, sample.def);
            control.PostPreApplyDamage(ref emp, out bool absorbed);
            Log.Message($"QA overload id={sample.thingIDNumber} contacts={contacts} energy={before}/{after} positive={charged}/{control.Energy} control={absorbed}");
            Check(contacts == 1 && sample.Destroyed && absorbed && control.Energy < charged,
                "Overloader contact or EMP positive control");
        }
        finally
        {
            if (sample?.Spawned == true) sample.DeSpawn();
            if (victim?.Spawned == true) victim.DeSpawn();
            victim = null;
            active = sample = null;
        }
    }
}
