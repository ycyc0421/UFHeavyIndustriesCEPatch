using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CombatExtended;
using CombatExtended.AI;
using HarmonyLib;
using RimWorld;
using SRA;
using UnityEngine;
using Verse;

namespace UFHIWeaponQA;

// Observers never change the original call, its return value or its arguments.
internal sealed partial class Observers
{
    [ThreadStatic] internal static Trial Current;
    private readonly Harmony harmony = new Harmony("rimdev.ufhi.qa.weaponmatrix");
    private readonly HashSet<MethodBase> seen = new();

    private void Observe(MethodInfo method, string before = null, string after = null)
    {
        if (method == null) throw new MissingMethodException(before ?? after);
        // Harmony needs the actual declaration when a verb inherits its implementation.
        if (method.ReflectedType != method.DeclaringType)
            method = AccessTools.DeclaredMethod(method.DeclaringType, method.Name,
                method.GetParameters().Select(p => p.ParameterType).ToArray())
                ?? throw new MissingMethodException(method.Name);
        if (seen.Contains(method)) return;
        HarmonyMethod Hook(string name) => name == null ? null : new HarmonyMethod(typeof(Observers), name);
        harmony.Patch(method, prefix: Hook(before), postfix: Hook(after));
        seen.Add(method);
    }

    internal void Install()
    {
        Observe(AccessTools.DeclaredMethod(typeof(Log), "Error", new[] { typeof(string) }), nameof(Logged));
        Observe(AccessTools.DeclaredMethod(typeof(Log), "Warning", new[] { typeof(string) }), nameof(Warned));
        InstallPayload();
        InstallTiming();
        InstallSweep();
        InstallShoulder();
        Observe(AccessTools.DeclaredMethod(typeof(StunHandler), "Notify_DamageApplied"), after: nameof(StunApplied));
        Observe(AccessTools.DeclaredMethod(typeof(CompAbilityEffect_GiveMentalState), "Apply",
            new[] { typeof(LocalTargetInfo), typeof(LocalTargetInfo) }), after: nameof(MentalApplied));
        Observe(AccessTools.DeclaredMethod(typeof(Thing), "Destroy"), nameof(Destroying));
        Observe(AccessTools.DeclaredMethod(typeof(Thing), "SpawnSetup"), nameof(Spawn));
        Observe(AccessTools.DeclaredMethod(typeof(Thing), "TakeDamage"), nameof(Hit), nameof(Dealt));
        Observe(AccessTools.DeclaredMethod(typeof(Projectile), "Launch", new[] {
            typeof(Thing), typeof(Vector3), typeof(LocalTargetInfo), typeof(LocalTargetInfo),
            typeof(ProjectileHitFlags), typeof(bool), typeof(Thing), typeof(ThingDef) }), after: nameof(Launch));
        Observe(AccessTools.DeclaredMethod(typeof(ProjectileCE), "Launch", new[] {
            typeof(Thing), typeof(Vector2), typeof(Thing) }), after: nameof(CeLaunch));
        Observe(AccessTools.DeclaredMethod(typeof(Projectile_MultiExplosive), "ExecuteExplosion"), nameof(Stage), nameof(StageEnd));
        Observe(AccessTools.DeclaredMethod(typeof(Projectile_SRA_Railgun), "ProcessImpact"), nameof(Rail));
        Observe(AccessTools.DeclaredMethod(typeof(CompAmmoUser), "Notify_ShotFired"), nameof(Paid));
        Observe(AccessTools.DeclaredMethod(typeof(CompAmmoUser), "DoOutOfAmmoAction"), nameof(Dry));
        Observe(AccessTools.DeclaredMethod(typeof(CompTacticalManager), "TryStartCastChecks"), nameof(Tactical));
        foreach (var type in new[] { typeof(CompGroundStrafing), typeof(CompSectorSurveillance) })
            Observe(AccessTools.DeclaredMethod(type, "LaunchProjectileAt"), nameof(Mount), nameof(LeaveMount));
        Observe(AccessTools.DeclaredMethod(typeof(ArmorUtilityCE), "GetAfterArmorDamage"), nameof(Armor), nameof(AfterArmor));
        Observe(AccessTools.DeclaredMethod(typeof(ArmorUtilityCE), "TryPenetrateArmor"), nameof(Layer), nameof(Penetrated));
        Observe(AccessTools.DeclaredMethod(typeof(Projectile_BeamWithEffect), "Impact"), nameof(BeamHit));
        Observe(AccessTools.Method(typeof(Effecter), "Trigger"), after: nameof(Effect));
        if (ModsConfig.IsActive("rimdev.ufhi.ce17"))
            Observe(AccessTools.DeclaredMethod(AccessTools.TypeByName("UFHI.Turrets.NativeImpacts"),
                "AttachBeamFire", new[] { typeof(Thing), typeof(float), typeof(Thing) }),
                nameof(GuardEnter), nameof(GuardExit));
        Observe(AccessTools.DeclaredMethod(typeof(Verb_SRAShootBeam), "TryApplyBeamFire"), nameof(Ignite), nameof(EndIgnite));
        Observe(AccessTools.DeclaredMethod(typeof(Verb_SRAShootBeam), "HitCell"), nameof(Sweep));
        Observe(AccessTools.DeclaredMethod(typeof(FireUtility), "TryStartFireIn"), nameof(GroundFire), nameof(FireEnd));
        Observe(AccessTools.DeclaredMethod(typeof(FireUtility), "TryAttachFire"), nameof(AttachFire), nameof(FireEnd));
        Observe(AccessTools.DeclaredMethod(typeof(GenSpawn), "Spawn", new[] {
            typeof(Thing), typeof(IntVec3), typeof(Map), typeof(Rot4), typeof(WipeMode),
            typeof(bool), typeof(bool) }), nameof(SpawnFire), nameof(StartedFire));
    }

    private static void StunApplied(StunHandler __instance, DamageInfo __0)
    {
        if (__0.Def == DamageDefOf.EMP && Current != null)
            Current.ObserveEmp(__instance);
    }

    private static void MentalApplied(CompAbilityEffect_GiveMentalState __instance, LocalTargetInfo __0)
    {
        if (Current?.Action == __instance.parent.verb && __0.Pawn != null && Current.Targets.Contains(__0.Pawn))
            Current.mentalApplications++;
    }

    private static void Destroying(Thing __instance)
    {
        if (__instance is Projectile p && Current?.Flights.Contains(p) == true)
            Current.BeforeDestroy(p);
    }

    internal void Watch(Verb verb, ThingDef projectile)
    {
        // Another row may have installed an observer on a base implementation
        // also reached by this override (e.g. Verb_ShootOneUse -> Verb_Shoot).
        var owner = AccessTools.Method(verb.GetType(), "TryCastShot", Type.EmptyTypes)?.DeclaringType
            ?? throw new Unavailable("missing TryCastShot implementation");
        var method = AccessTools.DeclaredMethod(owner, "TryCastShot", Type.EmptyTypes);
        Current.ShotOwner = owner;
        Observe(method, nameof(Attempt), nameof(Shot));
        if (projectile?.thingClass?.FullName is "ECT.Projectile_GuidedCartridge" or "ECT.Projectile_HeavyArmourPiercer")
        {
            Observe(AccessTools.DeclaredMethod(projectile.thingClass, "DoFinalExplosion"), nameof(Terminal));
            if (projectile.thingClass.Name == "Projectile_HeavyArmourPiercer")
                Observe(AccessTools.DeclaredMethod(projectile.thingClass, "ApplyDamage"), nameof(Rail));
        }
    }

    internal void Remove()
    {
        Current = null;
        harmony.UnpatchAll(harmony.Id);
    }

    private static void Logged(string __0) => Current?.Problem(__0);
    private static void Warned(string __0)
    {
        if (Current == null) return;
        Current.Warnings++;
        if (__0.Contains("has null verb, overriding AP") || __0.Contains("could not play an inter-map fake burst"))
            Current.Problem(__0);
        Current.FirstWarning ??= __0;
    }

    private static void Spawn(Thing __instance, Map map) => Current?.Spawned(__instance, map);

    private static void Attempt(Verb __instance, MethodBase __originalMethod)
    {
        if (Current?.Action == __instance && Current.ShotOwner == __originalMethod.DeclaringType)
        {
            Current.Attempts++;
            Current.InShot = true;
        }
    }

    private static void Shot(Verb __instance, MethodBase __originalMethod, bool __result)
    {
        if (Current?.Action != __instance || Current.ShotOwner != __originalMethod.DeclaringType) return;
        Current.InShot = false;
        if (!__result) return;
        Current.Successes++;
        if (Current.DestroyedAt > 0 && Current.Attempts > Current.DestroyedAt) Current.FollowUps++;
        if (Current.PawnOffAt > 0 && Current.Attempts > Current.PawnOffAt) Current.PawnFollowUps++;
    }

    private static void Launch(Projectile __instance, Thing launcher, LocalTargetInfo intendedTarget)
        => Current?.Launched(__instance, launcher, intendedTarget);

    private static void CeLaunch(ProjectileCE __instance, Thing launcher)
        => Current?.Launched(__instance, launcher, __instance.intendedTarget);

    private static void Stage(Projectile_MultiExplosive __instance, MultiExplosionProperties __0)
    {
        if (Current != null && Current.Flights.Contains(__instance))
            Current.Stage(__instance, __0);
    }

    private static void Mount(ThingComp __instance, out bool __state)
    {
        __state = Current?.InPayload == true;
        Current?.EnterMount(__instance);
    }

    private static void LeaveMount(bool __state)
    {
        if (Current != null)
        {
            Current.InPayload = __state;
            Current.InMount = false;
        }
    }

    private static void Rail(Projectile __instance)
    {
        if (Current?.Flights.Contains(__instance) == true) Current.RailEvents++;
    }

    private static void Terminal(Projectile __instance)
    {
        if (Current?.Flights.Contains(__instance) == true && !Current.Terminals.Add(__instance))
            Current.Problem("duplicate ECT final explosion");
    }

    private static void Hit(Thing __instance, DamageInfo __0, out (int plate, bool belt) __state)
    {
        __state = Current != null && Current.Hit(__instance, __0)
            ? (Current.PlateChecks, Current.MustAbsorb(__0)) : (-1, false);
    }

    private static void Dealt(Thing __instance, DamageInfo __0, (int plate, bool belt) __state,
        DamageWorker.DamageResult __result)
    {
        if (__state.plate < 0 || Current == null) return;
        float damage = __result?.totalDamageDealt ?? 0;
        if (__state.belt && damage > 0) Current.Problem("active belt admitted positive damage");
        Current.Damage(__instance, damage, __0, Current.PlateChecks > __state.plate);
    }

    private static void Paid(CompAmmoUser __instance, int __0)
    {
        if (Current?.Ammo == __instance)
        {
            Current.Payments++;
            Current.Paid += Math.Max(1, __0);
        }
    }

    private static void Dry(CompAmmoUser __instance)
    {
        if (Current?.Ammo == __instance) Current.OutOfAmmo++;
    }

    private static void Tactical(Verb verb)
    {
        if (verb != null && Current?.Action == verb) Current.TacticalChecks++;
    }

    private static void Sweep(Verb_SRAShootBeam __instance)
    {
        if (Current?.Action == __instance) Current.SweepSteps.Add(Current.Attempts);
    }

    private static void Armor(Pawn pawn, DamageInfo originalDinfo, out int __state)
    {
        __state = -1;
        if (Current == null || !Current.Credits(pawn, originalDinfo)) return;
        __state = Current.PlateChecks;
        Current.SweepArmor(pawn, originalDinfo);
        Current.AreaArmor(pawn, originalDinfo);
        Current.ArmorCalls++;
        Current.FirstArmor ??= $"{originalDinfo.Def?.defName}/{originalDinfo.Amount:0.##}/{originalDinfo.ArmorPenetrationInt:0.##}";
    }

    private static void AfterArmor(int __state, bool armorDeflected, bool armorReduced, DamageInfo __result)
    {
        if (__state < 0 || Current == null) return;
        Current.EndSweepArmor();
        Current.FirstPostArmor ??= $"{__result.Def?.defName}/{__result.Amount:0.##}/{__result.ArmorPenetrationInt:0.##}";
        if (Current.PlateChecks > __state)
        {
            Current.PlateDeflected |= armorDeflected;
            Current.PlateReduced |= armorReduced;
        }
    }

    private static void Layer(Thing armor, float armorAmount, float penAmount, DamageDef def, out bool __state)
    {
        Current?.SweepLayer(armor, armorAmount, penAmount, def);
        __state = armor != null && Current?.Plate == armor && penAmount > armorAmount &&
            def.armorCategory == DamageArmorCategoryDefOf.Sharp;
        if (armor != null && Current?.Plate == armor)
        {
            Current.PlateChecks++;
            Current.PlateRating ??= armorAmount;
        }
    }

    private static void BeamHit(Projectile_BeamWithEffect __instance, Thing hitThing, bool blockedByShield)
    {
        if (Current == null || !Current.Flights.Contains(__instance)) return;
        Current.BeamImpacts++;
        if (blockedByShield) Current.Intercepts++;
        else if (Current.Targets.Contains(hitThing)) Current.BeamHits++;
    }

    private static void Effect(Effecter __instance)
    {
        if (Current != null && (Current.InShot || Current.InPayload) && __instance.def != null && Current.ImpactEffect == __instance.def)
            Current.Effects++;
    }

    private static void Ignite(Verb_SRAShootBeam __instance, Thing __0)
    {
        if (Current?.Action != __instance || !Current.Targets.Contains(__0)) return;
        Current.ignition = __0;
        Current.FireChecks++;
        Current.CheckRemovedPawn(__0);
        if (__0.Destroyed || !__0.Spawned)
        {
            Current.AfterRemoval = true;
            Current.FireAfterDestruction++;
            if (Current.DestroyedAt == 0) Current.DestroyedAt = Current.Attempts;
        }
    }

    private static void EndIgnite()
    {
        if (Current == null) return;
        Current.ignition = null;
        Current.AfterRemoval = false;
    }

    private static void GroundFire(IntVec3 __0, Map map, Thing instigator)
    {
        if (Current?.FiringBeam(instigator) != true) return;
        Current.fireCell = __0;
        Current.GroundCalls++;
        if (Current.AfterRemoval) Current.PostFireCalls++;
        if (map == null) Current.NullFire("TryStartFireIn");
    }

    private static void AttachFire(Thing t, Thing instigator)
    {
        if (Current?.FiringBeam(instigator) != true) return;
        Current.fireCell = t.Position;
        Current.AttachCalls++;
        Current.AttachAttempt(t);
        if (Current.AfterRemoval) Current.PostFireCalls++;
        if (t.Map == null) Current.DetachedCalls++;
    }

    private static void FireEnd()
    {
        if (Current == null) return;
        Current.fireCell = null;
        Current.attaching = null;
    }

    private static void SpawnFire(Thing newThing, Map map)
    {
        if (Current != null && newThing is Fire && map == null) Current.NullFire("GenSpawn.Spawn");
    }

    private static void StartedFire(Thing __result)
    {
        if (__result is Fire fire && fire.Spawned && Current?.FiringBeam(fire.instigator) == true)
            Current.ConfirmFire(fire);
    }
}

internal sealed partial class Trial
{
    internal Verb Action;
    internal Type ShotOwner;
    internal CompAmmoUser Ammo;
    internal EffecterDef ImpactEffect;
    internal readonly HashSet<Thing> Targets = new();
    internal readonly HashSet<Thing> Flights = new();
    internal readonly List<string> Stages = new();
    private readonly Dictionary<Thing, List<string>> stagesByShot = new();
    internal Apparel Plate;
    internal float? PlateRating;
    internal int PlateChecks;
    internal bool PlateDeflected, PlateReduced;
    internal int Attempts, Successes, Payments, Paid, ArmorCalls, BeamImpacts, BeamHits, Intercepts, Effects;
    internal int TacticalChecks, OutOfAmmo;
    internal readonly HashSet<int> SweepSteps = new();
    internal int RailEvents;
    internal readonly HashSet<Thing> Terminals = new();
    internal int FireChecks, FireAfterDestruction, Warnings;
    internal int GroundCalls, AttachCalls, DetachedCalls, FireStarts, DestroyedAt, FollowUps;
    internal int PostFireCalls;
    internal int PawnOffAt, PawnFollowUps;
    private int removedPawnId;

    internal void CheckRemovedPawn(Thing victim)
    {
        if (victim is Pawn && !victim.Spawned && victim.Map == null && damaged.Contains(victim) &&
            InShot && PawnOffAt == 0)
        {
            PawnOffAt = Attempts;
            removedPawnId = victim.thingIDNumber;
        }
    }
    internal bool AfterRemoval;
    internal IntVec3? fireCell;
    private int postFires, groundFires;
    private string firstFire;

    internal void ConfirmFire(Fire fire)
    {
        if (fireCell != fire.Position || fire.Map != map || !BeamCall || fire.fireSize <= 0 ||
            !fire.Position.GetThingList(map).Contains(fire)) return;
        FireStarts++;
        if (fire.parent == null) groundFires++;
        if (fire.parent is Pawn pawn && pawn == attaching && pawn == ignition && pawn.Spawned &&
            pawn.Map == map && (!patched || guarded == pawn))
        {
            attachedPawns++;
            firstAttachedFire ??= $"{fire.thingIDNumber}/{pawn.thingIDNumber}@{Attempts}";
        }
        if (AfterRemoval) postFires++;
        firstFire ??= $"{fire.thingIDNumber}@{Coord(fire.Position)}/{elapsed}/{Attempts}/{fire.fireSize:0.##}";
    }
    private int nullMap;
    internal string FirstWarning, FirstArmor, FirstPostArmor;

    private readonly List<Thing> moving = new();
    private readonly List<Thing> flightOrder = new();
    private readonly List<Explosion> blasts = new();
    private readonly HashSet<Thing> hitThings = new();
    private readonly HashSet<Thing> areaArmorVictims = new();
    private int areaArmorCalls;

    internal void AreaArmor(Pawn pawn, DamageInfo hit)
    {
        if (!melee || hit.Def?.defName != "UFC_SA_cut" || Action?.tool == null ||
            hit.Tool != Action.tool || hit.Instigator != caster || !InShot) return;
        areaArmorCalls++;
        areaArmorVictims.Add(pawn);
    }
    private readonly List<string> inputs = new();
    private readonly Dictionary<string, int> projectiles = new();
    private int primaryShots, wrongProjectile, hits, laserInputs, errors;
    private float dealt, targetDamage, plateDamage;
    private int sustainedTicks;
    private string firstError;
    private bool measuring;
    internal int mentalApplications;
    private int empTicks;
    private string missingStageStack;
    private readonly List<string> terminalCells = new();

    internal void ObserveEmp(StunHandler handler)
    {
        if (empInput && handler != null && handler.parent == target && handler.Stunned && handler.StunFromEMP &&
            handler.StunTicksLeft > 0)
        {
            if (!empStun) empStunTick = elapsed;
            empStun = true;
            empTicks = Math.Max(empTicks, handler.StunTicksLeft);
        }
    }

    internal void BeforeDestroy(Projectile p)
    {
        if (!measuring || !p.Spawned) return;
        if (p is Projectile_MultiExplosive) destroyedAt[p] = elapsed;
        if (missingStageStack == null && p is Projectile_MultiExplosive &&
            p.def.GetModExtension<MultiExplosiveExtension>()?.multiexplosions?.Count > 0 &&
            !stagesByShot.ContainsKey(p))
            missingStageStack = $"{p.def.defName}#{p.thingIDNumber}@{Coord(p.Position)} " +
                Trim(Environment.StackTrace, 1500);
        if (reversed.TryGetValue(p, out var contact) && p.ExactPosition.z < contact - 0.05f)
            travelledBack.Add(p);
        if (terminalCells.Count < 24)
            terminalCells.Add($"{Coord(p.Position)}/{Coord(p.usedTarget.Cell)}/{p.Position.DistanceToEdge(p.Map)}");
    }

    internal void Problem(string text)
    {
        errors++;
        firstError ??= phase + ":" + text;
    }

    internal bool FiringBeam(Thing instigator) => measuring && row.IsLance && instigator == caster;

    internal void NullFire(string method)
    {
        nullMap++;
        Problem("fire null map at " + method + " shot=" + Attempts);
    }

    internal void Stage(Thing shot, MultiExplosionProperties stage)
    {
        executing = shot;
        if (!stagesByShot.TryGetValue(shot, out var entries))
            stagesByShot[shot] = entries = new List<string>();
        string name = stage.damageDef?.defName ?? "?";
        entries.Add(name);
        Stages.Add($"{name}/{stage.damageAmount}/{stage.armorPenetration:0.##}");
    }

    internal void Spawned(Thing thing, Map location)
    {
        if (!measuring || (location != map && location != remote) || thing.Spawned) return;
        if (thing is SRA.FlyOver aircraft && aircraft.caster == caster)
        {
            moving.Add(thing);
            flyovers++;
            if (mount >= 0) BindMount(aircraft);
        }
        if (thing is PawnFlyer flyer && flyer.FlyingPawn == caster)
        {
            jumped = true;
            flyers++;
            moving.Add(thing);
            payload.Add(thing);
        }
        if (thing is Explosion explosion && (InPayload || InShot || InComponent || inRiposte))
        {
            blasts.Add(explosion);
            BlastStarted(explosion);
            payload.Add(thing);
        }
        if (thing is Skyfaller && InPayload && selectedMount is CompShipArtillery &&
            thing.def.defName == "KT_Orbital_FirePower_Incoming")
        {
            shipShells++;
            mountShots++;
            moving.Add(thing);
            payload.Add(thing);
        }
        if (row.Kind == "strike") StrikeSpawn(thing, location);
    }

    internal void Launched(Thing shot, Thing launcher, LocalTargetInfo intended)
    {
        if (measuring && defense != null && launcher == target && shot is TurbojetBackpack.Projectile_ActiveInterceptor missile)
        {
            interceptors.Add(missile);
            return;
        }
        if (!measuring || !shot.Spawned || (shot.Map != map && shot.Map != remote)) return;
        if (mount >= 0 && !InPayload) return;
        if (remote != null && shot.Map == map)
        {
            if (launcher == caster && localVisual != null)
            {
                if (shot.def == localVisual) localShots++;
                else Problem("unexpected inter-map visual round " + shot.def.defName);
            }
            return;
        }
        bool fragment = Fragment(shot, launcher);
        if (!fragment && !InPayload && !InShot && !InComponent && !coaxial && !(row.Kind == "strike" && Ours(launcher))) return;
        if (!fragment && !Ours(launcher) && !InPayload && !InShot) return;
        if (!Flights.Add(shot))
        {
            Problem("duplicate Launch for " + shot.def.defName + "#" + shot.thingIDNumber);
            return;
        }
        flightOrder.Add(shot);
        if (shot is Projectile_MultiExplosive) firedAt[shot] = elapsed;
        if (!fragment && (Emp || row.Mode == "reflect")) Stamp("launch#" + shot.thingIDNumber);
        if (row.Kind == "strike" && firstLaunch < 0) firstLaunch = Find.TickManager.TicksGame - orderTick;
        payload.Add(shot);
        if (ParentShot != null) children[ParentShot].Add(shot.def);
        if (mount >= 0 && ParentShot == null && InMount)
        {
            mountShots++;
            if (Read(selectedMount.props, "projectileDef") != shot.def) Problem("selected mount emitted wrong projectile");
        }
        string key = shot.def.defName;
        projectiles.TryGetValue(key, out int count);
        projectiles[key] = count + 1;
        if (ParentShot != null || !InShot && !coaxial) return;
        primaryShots++;
        if (expected != null && shot.def != expected) wrongProjectile++;
        if (!intended.IsValid) Problem("missing intended target: " + key);
    }

    private bool Ours(Thing source) => source != null && (source == caster || source == gunner || Flights.Contains(source) ||
        payload.Contains(source) || source is SRA.FlyOver fly && fly.caster == caster && moving.Contains(fly));

    internal bool Credits(Thing victim, DamageInfo input) =>
        measuring && Targets.Contains(victim) && (mount < 0 || InPayload) &&
        (InShot || InPayload || InComponent || inRiposte || (coaxial && Ours(input.Instigator))) &&
        (Ours(input.Instigator) || InPayload && input.Instigator == null ||
         component is CompExplosive && input.Instigator == target);

    internal bool Hit(Thing victim, DamageInfo input)
    {
        RoundDamage(victim, input);
        if (!Credits(victim, input)) return false;
        SweepHit(victim, input);
        hits++;
        if (selectedMount is CompShipArtillery && input.Def.defName == "KTBlueBomb_50P") shipHits++;
        if (input.Def == DamageDefOf.EMP && input.Amount > 0)
        {
            Stamp($"EMP#{victim.thingIDNumber}/{input.Amount:0.##}/blast#{currentBlast?.thingIDNumber}");
            if (victim == target) primaryEmpHits++;
            else otherEmpHits++;
        }
        if (input.Def == DamageDefOf.EMP && victim == target && input.Amount > 0)
        {
            if (!empInput) empInputTick = elapsed;
            empInput = true;
        }
        if (row.Scenario == "shield" && belt.ShieldState == ShieldState.Active &&
            (input.Def.ignoreShields || input.Def.isRanged || input.Def.isExplosive || input.Def == DamageDefOf.EMP))
            shieldInputs++;
        if (IsLaser && patched && Math.Abs(input.ArmorPenetrationInt - (row.DefName switch
            { "KT_AR" => 90, "KT_HSMG" => 75, _ => 60 })) > 0.01f && input.Def == expected.projectile.damageDef)
            Problem("unexpected laser AP at QA default settings");
        if (IsLaser && input.Def == expected.projectile.damageDef)
        {
            laserInputs++;
            if (input.Amount != expected.projectile.GetDamageAmount(weapon) ||
                Math.Abs(input.ArmorPenetrationInt - expected.projectile.GetArmorPenetration(weapon)) > 0.001f)
                Problem("laser DamageInfo differs from live projectile");
        }
        if (inputs.Count < 5)
            inputs.Add($"{input.Def?.defName}/{input.Amount:0.##}/{input.ArmorPenetrationInt:0.##}");
        return true;
    }

    internal void Damage(Thing victim, float amount, DamageInfo input, bool throughPlate)
    {
        if (!float.IsFinite(amount) || amount < 0) Problem("invalid damage result " + amount);
        if (beam != null && input.Def.defName == "FreeElectronLaserFlame")
        {
            beamDamage += amount;
            if (patched && Math.Abs(input.ArmorPenetrationInt - 1.5f) > 0.001f) Problem("beam AP mismatch");
        }
        if (throughPlate && victim == target) plateDamage += amount;
        if (input.Def != DamageDefOf.EMP && input.Def.ignoreShields && victim == target) bypassDamage += amount;
        if (jetVictim == victim) jetDamage += amount;
        dealt += amount;
        if (victim == target) targetDamage += amount;
        if (ShoulderCycle && victim == target && InPayload && input.Def == DamageDefOf.Bomb)
            orderBombDamage += amount;
        if (amount > 0) damaged.Add(victim);
        hitThings.Add(victim);
    }
}
