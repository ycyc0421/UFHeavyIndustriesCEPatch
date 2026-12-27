using System;
using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using CombatExtended.CombatExtended.Jobs.Utils;
using CombatExtended.Compatibility;
using HarmonyLib;
using RimWorld;
using SRA;
using Verse;
using Verse.AI;

namespace UFHI.Turrets;

// The SRA building owns the gun and the verb tracker. Only the gun owns rounds.
public sealed class CompTurretFeed : ThingComp
{
    private bool initialized;
    private float legacyFuel = -1f;
    internal bool Reloading;
    private Building_TurretGunHasSpeed Turret => (Building_TurretGunHasSpeed)parent;
    internal CompAmmoUser Ammo => Turret.gun?.TryGetComp<CompAmmoUser>();
    internal bool Active => Turret.Active && (Turret.GetComp<CompFlickable>()?.SwitchIsOn ?? true);
    internal bool HasShot => Ammo is { } ammo && ammo.CurMagCount >= Math.Max(1, ammo.CurAmmoSet.ammoConsumedPerShot);

    public override void PostExposeData()
    {
        Scribe_Values.Look(ref Reloading, "ufhiCEReloading");
        Scribe_Values.Look(ref initialized, "ufhiCEInitialized");
        // SRA deep-loads the gun after its building comps. Defer transfer until spawn,
        // including for old minified turrets saved again before installation.
        if (!initialized)
            Scribe_Values.Look(ref legacyFuel, "fuel", 0f);
    }

    internal void Bind()
    {
        CompAmmoUser ammo = Ammo;
        ammo.turret = Turret;
        // Every feed has exactly one CE cartridge, including in generic mode.
        // The SRA alternate payload remains a separate, serialized verb selection.
        AmmoDef cartridge = ammo.CurAmmoSet.ammoTypes[0].ammo;
        ammo.CurrentAmmo = cartridge;
        ammo.SelectedAmmo = cartridge;
        if (!initialized)
        {
            if (legacyFuel >= 0f)
                ammo.CurMagCount = Math.Min((int)legacyFuel, ammo.MagSize);
            else if (parent.Faction != Faction.OfPlayer || !parent.Map.IsPlayerHome)
                ammo.ResetAmmoCount();
            initialized = true;
        }
        parent.Map.GetComponent<TurretTracker>().Register(Turret);
    }

    public override void PostDeSpawn(Map map, DestroyMode mode)
    {
        map.GetComponent<TurretTracker>().Unregister(Turret);
        Reloading = false;
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        if (parent.Spawned && Ammo is { } ammo)
            foreach (Gizmo gizmo in ammo.CompGetGizmosExtra())
                yield return gizmo;
    }
}

[StaticConstructorOnStartup]
internal static class Bootstrap
{
    static Bootstrap()
    {
        new Harmony("rimdev.ufhi.ce17.turrets").PatchAll(typeof(Bootstrap).Assembly);
        TurretSettings.Sync();
    }
}

[HarmonyPatch]
internal static class ReloadBridge
{
    // TurretRegistry registers by runtime type. Registering the shared SRA class
    // there would take over unrelated turrets. Resolve only opted-in instances.
    private static CompTurretFeed Feed(Building_Turret turret) =>
        turret is Building_TurretGunHasSpeed sra ? sra.GetComp<CompTurretFeed>() : null;

    [HarmonyPostfix, HarmonyPatch(typeof(WorkGiver_ReloadTurret), "GetThingPriority")]
    private static void PriorityForFeed(Thing t, ref float __result)
    {
        if (t is not Building_TurretGunHasSpeed turret || Feed(turret) is not { } feed)
            return;
        if (!feed.Active)
            __result = 1f;
        else if (!feed.HasShot)
            __result = 9f;
    }

    // CE's selector casts the closest result to Building_TurretGunCE. If a
    // disabled SRA gun blocked that cast, a CE gun behind it is still eligible.
    [HarmonyPostfix, HarmonyPatch(typeof(JobGiver_DefenderReloadTurret), "TryGiveJob")]
    private static void Defender(Pawn pawn, ref Job __result)
    {
        if (__result != null)
            return;
        var tracker = pawn.Map.GetComponent<TurretTracker>();
        const float threshold = JobGiver_DefenderReloadTurret.AmmoReloadThreshold;
        if (!tracker.Turrets.Any(t => Feed(t) != null && t.ShouldReload(threshold)))
            return;
        var target = tracker.ClosestTurret(pawn.Position, PathEndMode.Touch, TraverseParms.For(pawn),
            100f, Eligible) as Building_Turret;
        if (target != null)
            __result = JobGiverUtils_Reload.MakeReloadJob(pawn, target);

        bool Eligible(Thing thing)
        {
            if (thing is not Building_Turret candidate)
                return false;
            if (candidate is not Building_TurretGunCE && Feed(candidate) is not { Active: true })
                return false;
            return candidate.ShouldReload(threshold) &&
                JobGiverUtils_Reload.CanReload(pawn, candidate, forced: false, emergency: true);
        }
    }

    // Keep SRA's acquired target for turret rotation and TickCoaxialWeapon.
    // BeginBurst also covers zero warmup and a saved, interrupted warmup.
    [HarmonyPostfix, HarmonyPatch(typeof(Building_TurretGunHasSpeed), "TryStartShootSomething")]
    private static void CoaxialAim(Building_TurretGunHasSpeed __instance, ref int ___burstWarmupTicksLeft)
    {
        if (___burstWarmupTicksLeft > 0 && !MainGunReady(__instance))
            ___burstWarmupTicksLeft = 0;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Building_TurretGunHasSpeed), "BeginBurst")]
    private static bool MainGunReady(Building_TurretGunHasSpeed __instance) =>
        Feed(__instance) is not { } feed || (!feed.Reloading && feed.HasShot);

    [HarmonyPostfix, HarmonyPatch(typeof(Building_TurretGunHasSpeed), nameof(Building_TurretGunHasSpeed.SpawnSetup))]
    private static void Spawned(Building_TurretGunHasSpeed __instance) => Feed(__instance)?.Bind();

    [HarmonyPrefix, HarmonyPatch(typeof(Building_TurretGunHasSpeed), nameof(Building_TurretGunHasSpeed.DeSpawn))]
    private static void Unload(Building_TurretGunHasSpeed __instance, DestroyMode mode)
    {
        if (mode == DestroyMode.Deconstruct)
            Feed(__instance)?.Ammo?.TryUnload();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(TurretRegistry), nameof(TurretRegistry.GetAmmo))]
    private static bool GetAmmo(Building_Turret turret, ref CompAmmoUser __result)
    {
        if (Feed(turret) is not { } feed)
            return true;
        __result = feed.Ammo;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(TurretRegistry), nameof(TurretRegistry.GetGun))]
    private static bool GetGun(Building_Turret turret, ref Thing __result)
    {
        if (Feed(turret) == null)
            return true;
        __result = ((Building_TurretGunHasSpeed)turret).gun;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(TurretRegistry), nameof(TurretRegistry.GetReloading))]
    private static bool GetReloading(Building_Turret turret, ref bool __result)
    {
        if (Feed(turret) is not { } feed)
            return true;
        __result = feed.Reloading;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(TurretRegistry), nameof(TurretRegistry.SetReloading))]
    private static bool SetReloading(Building_Turret turret, bool reloading)
    {
        if (Feed(turret) is not { } feed)
            return true;
        feed.Reloading = reloading;
        return false;
    }
}

[HarmonyPatch]
internal static class NativeShot
{
    private static CompTurretFeed Feed(Verb_ShootWithOffset verb) =>
        verb.Caster is Building_TurretGunHasSpeed turret && turret.gun == verb.EquipmentSource
            ? turret.GetComp<CompTurretFeed>() : null;

    private static readonly Func<Verb_ShootWithOffset, int> Cost =
        AccessTools.MethodDelegate<Func<Verb_ShootWithOffset, int>>(
            AccessTools.DeclaredMethod(typeof(Verb_ShootWithOffset), "GetAmmoConsumptionCount"));

    [HarmonyPostfix, HarmonyPatch(typeof(Verb_LaunchProjectile), nameof(Verb_LaunchProjectile.Available))]
    private static void Available(Verb_LaunchProjectile __instance, ref bool __result)
    {
        if (__result && __instance is Verb_ShootWithOffset verb && Feed(verb) is { } feed)
            __result = !feed.Reloading && feed.Ammo.CurMagCount >= Cost(verb);
    }

    // Harmony also invokes a method named Prepare during PatchAll, before a verb exists.
    [HarmonyPrefix, HarmonyPatch(typeof(Verb_ShootWithOffset), "TryCastShot")]
    private static bool BeforeCastShot(Verb_ShootWithOffset __instance, out CompAmmoUser __state)
    {
        __state = null;
        if (Feed(__instance) is not { } feed)
            return true;
        CompAmmoUser ammo = feed.Ammo;
        if (feed.Reloading || !ammo.HasMagazine || ammo.CurMagCount < Cost(__instance) ||
            !ammo.TryPrepareShot())
            return false;
        __state = ammo;
        return true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Verb_ShootWithOffset), "TryCastShot")]
    private static void Fired(Verb_ShootWithOffset __instance, CompAmmoUser __state,
        bool __result, bool __runOriginal)
    {
        if (__runOriginal && __result && __state != null)
            __state.Notify_ShotFired(Cost(__instance));
    }

    // CE reads the count from AmmoSetDef but its tooltip assumes VerbPropertiesCE.
    [HarmonyPostfix, HarmonyPatch(typeof(StatWorker_AmmoConsumedPerShotCount),
        nameof(StatWorker_AmmoConsumedPerShotCount.GetExplanationUnfinalized))]
    private static void ShotgunCost(StatRequest req, ref string __result)
    {
        if (req.Def is not ThingDef def)
            return;
        ThingDef gun = def.building?.turretGunDef ?? def;
        if (gun.defName == "Gun_KTSHOTGUN" &&
            gun.GetCompProperties<CompProperties_AmmoUser>()?.ammoSet is { } set)
            __result = $"{set.ammoTypes[0].ammo.LabelCap} × {set.ammoConsumedPerShot}";
    }

    // The 510 has consumeFuelPerShot=1, so Verse already checks fuel in Available
    // and debits it after success. Only suppress SRA's extra remote debit here.
    [HarmonyPostfix, HarmonyPatch(typeof(Verb_ShootWithOffset), "GetRemoteArtilleryFuelComp")]
    private static void RemoteFuel(Verb_ShootWithOffset __instance, ref CompRefuelable __result)
    {
        if (__result != null && __instance.Caster.def.defName == "KT_510MMCannon"
            && __instance.verbProps.consumeFuelPerShot == 1f)
            __result = null;
    }
}
