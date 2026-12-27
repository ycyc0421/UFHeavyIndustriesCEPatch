using System;
using System.Collections.Generic;
using CombatExtended;
using HarmonyLib;
using SRA;
using Verse;

// Disposable fixture. Track native projectile objects by identity, including
// children launched synchronously from SRA's own Explode().
internal static class FamilyProbe
{
    private static readonly List<Projectile> shots = new();
    private static readonly Dictionary<Projectile, string> stages = new();
    private static Thing caster;
    private static int effects;
    private static int railImpacts;
    private static int endExplosions;
    private static int dangerCalls;
    private static int sweeps;
    private static int blasts;
    private static readonly Dictionary<string, Explosion> samples = new();
    private static Explosion sample;
    private static Pawn victim;
    private static int selectedParts;
    private static int vanillaArmor;
    private static int ceArmor;
    private static DamageInfo entry;

    internal static void Observe(Harmony harmony)
    {
        HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(FamilyProbe), name);
        var launch = AccessTools.DeclaredMethod(typeof(Projectile), "Launch", new[]
        {
            typeof(Thing), typeof(UnityEngine.Vector3), typeof(LocalTargetInfo), typeof(LocalTargetInfo),
            typeof(ProjectileHitFlags), typeof(bool), typeof(Thing), typeof(ThingDef)
        });
        harmony.Patch(launch, prefix: Hook(nameof(Launched)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Projectile_MultiExplosive), "ExecuteExplosion"),
            prefix: Hook(nameof(Stage)));
        harmony.Patch(AccessTools.Method(typeof(Effecter), "Trigger"), postfix: Hook(nameof(Effect)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Projectile_SRA_Railgun), "ProcessImpact"),
            prefix: Hook(nameof(RailImpact)));
        foreach (var shot in new[] { "Bullet_KTRAILGUN", "Bullet_KTMEGARAILCANNON" })
            harmony.Patch(AccessTools.DeclaredMethod(ThingDef.Named(shot).thingClass, "DoFinalExplosion"),
                prefix: Hook(nameof(EndExplosion)));
        harmony.Patch(AccessTools.DeclaredMethod(ThingDef.Named("Bullet_KTMEGARAILCANNON").thingClass, "ApplyDamage"),
            prefix: Hook(nameof(Sweep)));
        foreach (var type in new[] { typeof(Explosion), typeof(ExplosionWithProcessing) })
            harmony.Patch(AccessTools.DeclaredMethod(type, "StartExplosion"), prefix: Hook(nameof(Blast)));
        foreach (var method in new[] { "Notify_BulletAt", "Notify_DangerRadiusAt" })
            harmony.Patch(AccessTools.DeclaredMethod(typeof(DangerTracker), method), prefix: Hook(nameof(Danger)));
        if (!UFHICheck.Patched) return;
        harmony.Patch(AccessTools.DeclaredMethod(typeof(DamageWorker_AddInjury_NoDamageFactor), "GetExactPartFromDamageInfo"),
            postfix: Hook(nameof(Selected)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ArmorUtility), "GetPostArmorDamage"), prefix: Hook(nameof(Vanilla)));
        var observe = Hook(nameof(AfterArmor));
        observe.priority = Priority.Last;
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ArmorUtilityCE), "GetAfterArmorDamage"), postfix: observe);
    }

    private static void Sweep(Projectile __instance)
    {
        if (caster != null && shots.Contains(__instance)) sweeps++;
    }

    private static void Danger()
    {
        if (caster != null) dangerCalls++;
    }

    private static void Blast(Explosion __instance)
    {
        if (caster == null || __instance.instigator != caster || __instance.damType == RimWorld.DamageDefOf.EMP ||
            !__instance.damType.harmsHealth || __instance.damAmount <= 0) return;
        blasts++;
        if (UFHICheck.Patched && __instance.projectile != null)
            samples[__instance.projectile.defName] = __instance;
    }

    private static void Selected(Pawn pawn, DamageInfo dinfo, BodyPartRecord __result)
    {
        if (victim != null && pawn == victim && dinfo.Def == sample.damType && __result != null)
            selectedParts++;
    }

    private static void Vanilla(Pawn pawn, DamageDef damageDef)
    {
        if (victim != null && pawn == victim && damageDef == sample.damType) vanillaArmor++;
    }

    private static void AfterArmor(Pawn pawn, DamageInfo originalDinfo, DamageInfo __result)
    {
        // CE's own secondary blunt injury is a separate damage type.
        if (victim == null || pawn != victim || originalDinfo.Def != sample.damType) return;
        ceArmor++;
        entry = originalDinfo;
        if (entry.Weapon != sample.projectile || __result.Weapon != sample.weapon ||
            entry.ArmorPenetrationInt != sample.armorPenetration)
            throw new InvalidOperationException($"Incorrect armor source or penetration for {sample.projectile}");
    }

    // Separate from projectile counts. Use actual launch records and the
    // original damage worker on fresh targets at center-cell penetration.
    internal static void CheckArmor(Func<Pawn> spawn)
    {
        var damage = AccessTools.DeclaredMethod(typeof(DamageWorker), "ExplosionDamageThing");
        var convert = AccessTools.DeclaredMethod(typeof(ArmorUtilityCE), "GetDeflectDamageInfo");
        foreach (var (name, blunt) in new (string, int)[] {
            ("KT_Bullet_BIO_CATGIRL_Railgun", 160),
            ("KT_Bullet_Splitter_Gun", 120), ("KT_Bullet_Splitter_Gun_bulletLaunches", 80),
            ("KT_HPLASMA_Bullet_II", 80), ("KT_HPLASMA_Bullet_II_bulletLaunches", 50) })
        {
            sample = samples[name];
            selectedParts = vanillaArmor = ceArmor = 0;
            victim = spawn();
            try
            {
                damage.Invoke(sample.damType.Worker, new object[] {
                    sample, victim, new List<Thing>(), null, sample.Position });
                if (vanillaArmor != 0 || ceArmor == 0 ||
                    (sample.damType.Worker is DamageWorker_AddInjury_NoDamageFactor && ceArmor != selectedParts))
                    throw new InvalidOperationException($"{name} parts={selectedParts} CE={ceArmor} vanilla={vanillaArmor}");
                object[] args = { entry, entry.HitPart, entry.Amount, entry.ArmorPenetrationInt, false };
                var result = (DamageInfo)convert.Invoke(null, args);
                if (result.Def != RimWorld.DamageDefOf.Blunt || result.ArmorPenetrationInt != blunt)
                    throw new InvalidOperationException($"Incorrect {name} blunt AP {result.ArmorPenetrationInt}");
                Log.Message($"UFHI native {name} parts={selectedParts} CE={ceArmor} vanilla={vanillaArmor} bluntAP={blunt}");
            }
            finally
            {
                if (victim.Spawned) victim.DeSpawn();
                victim = null;
                sample = null;
            }
        }
        samples.Clear();
    }

    private static void RailImpact(Projectile __instance)
    {
        if (caster != null && shots.Contains(__instance)) railImpacts++;
    }

    private static void EndExplosion(Projectile __instance)
    {
        if (caster != null && shots.Contains(__instance)) endExplosions++;
    }

    private static void Launched(Projectile __instance, Thing launcher)
    {
        if (caster != null && launcher == caster) shots.Add(__instance);
    }

    private static void Stage(Projectile_MultiExplosive __instance, MultiExplosionProperties properties)
    {
        if (caster == null || !shots.Contains(__instance)) return;
        stages.TryGetValue(__instance, out string previous);
        stages[__instance] = previous + "/" + properties.damageDef.defName;
        Log.Message($"UFHI map stage {__instance.def} {properties.damageDef} damage={properties.damageAmount} ap={properties.armorPenetration}");
    }

    private static void Effect(Effecter __instance)
    {
        if (caster != null && __instance.def.defName == "KT_Energy_halo_Hit") effects++;
    }

    internal static void FirstShot(Pawn pawn, Thing target, CompAmmoUser ammo)
    {
        var verb = pawn.equipment.PrimaryEq.PrimaryVerb;
        int before = ammo?.CurMagCount ?? 0;
        Check(pawn, pawn.equipment.Primary.def, () =>
        {
            if (!verb.TryStartCastOn(target)) throw new InvalidOperationException("Cannot fire " + verb);
            verb.WarmupComplete();
            if (ammo != null && ammo.CurMagCount != before - 1)
                throw new InvalidOperationException("Unexpected first-shot ammo cost");
            verb.Reset();
        });
    }

    internal static void DirectedShot(Pawn pawn, Thing target, ThingDef gun)
    {
        var equipment = ThingMaker.MakeThing(gun);
        Check(pawn, gun, () =>
        {
            var shot = (Projectile)GenSpawn.Spawn(gun.Verbs[0].defaultProjectile, pawn.Position, pawn.Map);
            shot.Launch(pawn, target, target, ProjectileHitFlags.IntendedTarget, equipment: equipment);
        });
        equipment.Destroy();
    }

    private static void Check(Pawn shooter, ThingDef gun, Action fire)
    {
        shots.Clear();
        stages.Clear();
        effects = 0;
        railImpacts = 0;
        endExplosions = 0;
        dangerCalls = sweeps = blasts = 0;
        caster = shooter;
        try
        {
            fire();
            if (shots.Count != 1 || shots[0].def != gun.Verbs[0].defaultProjectile)
                throw new InvalidOperationException("Expected one original primary projectile for " + gun);
            for (int i = 0; i < shots.Count; i++)
            {
                var shot = shots[i];
                for (int tick = 0; tick < 600 && shot.Spawned; tick++) shot.DoTick();
                if (!shot.Destroyed) throw new InvalidOperationException("Unresolved projectile " + shot.def);
                stages.TryGetValue(shot, out string order);
                bool multi = shot is Projectile_MultiExplosive && shot.def.defName != "KT_Bullet_shield_overloader";
                if (order != (multi ? "/KTBLUEBomb/EMP" : null))
                    throw new InvalidOperationException($"Unexpected stages {shot.def} {order}");
            }
            (string child, int count) = gun.defName switch
            {
                "KT_Plasma_Pistol" or "KT_Plasmagun" => ("KT_Bullet_shield_overloader", 2),
                "Gun_KTPLASMACANNON" => ("KT_Bullet_shield_overloader", 4),
                "KT_Splitter_Gun" => ("KT_Bullet_Splitter_Gun_bulletLaunches", 8),
                "KT_HPLASMA_Grenade" => ("KT_HPLASMA_Bullet_II_bulletLaunches", 3),
                _ => (null, 0)
            };
            if (shots.Count != count + 1 || shots.FindAll(s => s.def.defName == child).Count != count
                || effects != (shots[0] is Projectile_BulletWithEffect ? 1 : 0))
                throw new InvalidOperationException($"Unexpected child or effect count for {gun}");
            Log.Message($"UFHI map {gun} children={count} halo={effects} stagedProjectiles={stages.Count} railImpacts={railImpacts} finalExplosions={endExplosions}");
            if (shots[0] is Projectile_SRA_Railgun && railImpacts != 1)
                throw new InvalidOperationException("Expected one 80 mm impact in the clear single-wall lane");
            // ECT skimming shots may leave the map without a terminal collision.
            if (endExplosions > 1 || (shots[0].GetType().Name == "Projectile_GuidedCartridge" && endExplosions != 1))
                throw new InvalidOperationException("Unexpected ECT terminal explosion count");
            int expectedDanger = blasts + sweeps + (shots[0] is Projectile_BulletWithEffect ? 1 : 0);
            if (dangerCalls != (UFHICheck.Patched ? expectedDanger : 0))
                throw new InvalidOperationException($"Unexpected {gun} danger={dangerCalls}, physical events={expectedDanger}");
            Log.Message($"UFHI native {gun} danger={dangerCalls} blasts={blasts} sweeps={sweeps}");
            Log.Message($"UFHI map {gun} launch OK");
        }
        finally
        {
            caster = null;
        }
    }
}
