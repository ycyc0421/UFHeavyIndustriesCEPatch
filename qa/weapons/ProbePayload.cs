using System;
using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using TurbojetBackpack;
using Verse;

namespace UFHIWeaponQA;

internal sealed partial class Observers
{
    private void InstallPayload()
    {
        Observe(AccessTools.DeclaredMethod(typeof(Thing), "DoTick"), nameof(Ticking), nameof(Ticked));
        Observe(AccessTools.DeclaredMethod(typeof(Projectile_MultiExplosive), "LaunchAdditionalBullets"),
            nameof(Split), nameof(EndSplit));
        Observe(AccessTools.DeclaredMethod(typeof(Projectile_MultiExplosive_Beam), "ExecuteExplosion"), nameof(BeamStage));
        Observe(AccessTools.DeclaredMethod(typeof(Projectile_MultiExplosive_Beam), "AddExtraHitCells"), after: nameof(Cells));
        Observe(AccessTools.DeclaredMethod(typeof(CompShipArtillery), "ExecuteVolley"), nameof(Mount), nameof(LeaveMount));
        Observe(AccessTools.DeclaredMethod(typeof(Skyfaller), "Impact"), nameof(Impact));
        Observe(AccessTools.DeclaredMethod(typeof(CompLaserADS), "ProcessAntiAirTick"), nameof(Defense), nameof(Intercepted));
        Observe(AccessTools.DeclaredMethod(typeof(Projectile_ActiveInterceptor), "DoIntercept"), nameof(Defense), nameof(Intercepted));
        foreach (var type in new[] { typeof(CompLaserADS), typeof(CompPulseElectrode), typeof(CompExplosive) })
            Observe(AccessTools.Method(type, "CompTick"), nameof(Discharge), nameof(Discharged));
        Observe(AccessTools.DeclaredMethod(typeof(Verb), "VerbTick"), nameof(VerbStep));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PawnFlyer_Turbojet), "ApplyToolDamage"),
            prefix: new HarmonyMethod(typeof(Observers), nameof(Jet)) { priority = Priority.First },
            postfix: new HarmonyMethod(typeof(Observers), nameof(JetEnd)));
        var shield = AccessTools.DeclaredMethod(typeof(CompShield), "PostPreApplyDamage");
        harmony.Patch(shield, prefix: new HarmonyMethod(typeof(Observers), nameof(Belt)) { priority = Priority.First },
            postfix: new HarmonyMethod(typeof(Observers), nameof(BeltAfter)));
    }

    private static void VerbStep(Verb __instance)
    {
        if (Current?.Action == __instance && __instance.state == VerbState.Bursting) Current.VerbStep();
    }

    private static void Jet(PawnFlyer_Turbojet __instance, Pawn victim)
    {
        if (Current?.payload.Contains(__instance) == true && Current.Targets.Contains(victim))
        {
            Current.jetTools++;
            Current.jetVictim = victim;
        }
    }

    private static void JetEnd()
    {
        if (Current != null) Current.jetVictim = null;
    }

    private static void Discharge(ThingComp __instance, out bool __state)
    {
        __state = Current?.InComponent == true;
        if (Current != null) Current.ComponentTick(__instance);
    }

    private static void Discharged(bool __state)
    {
        if (Current != null) Current.InComponent = __state;
    }

    private static void Ticking(Thing __instance, out bool __state)
    {
        __state = Current?.InPayload == true;
        if (Current != null) Current.InPayload = Current.payload.Contains(__instance);
    }

    private static void Ticked(bool __state)
    {
        if (Current != null) Current.InPayload = __state;
    }

    private static void Defense(object __instance, out Thing __state) =>
        __state = Current?.InterceptTarget(__instance);

    private static void Intercepted(Thing __state)
    {
        if (__state?.Destroyed == true) Current?.Stopped();
    }

    private static void Impact(Skyfaller __instance)
    {
        if (Current?.payload.Contains(__instance) == true) Current.skyImpacts++;
    }

    private static void Split(Projectile_MultiExplosive __instance, out Thing __state)
    {
        __state = Current?.ParentShot;
        if (Current?.Flights.Contains(__instance) != true) return;
        Current.ParentShot = __instance;
        Current.children.TryAdd(__instance, new List<ThingDef>());
    }

    private static void EndSplit(Thing __state)
    {
        if (Current != null) Current.ParentShot = __state;
    }

    private static void Cells(Projectile_MultiExplosive_Beam __instance, MultiExplosive_BeamExtension __0,
        IntVec3 ___center, HashSet<IntVec3> ___extraHitCellsThisImpact)
    {
        if (Current?.Flights.Contains(__instance) != true) return;
        var cells = new HashSet<IntVec3> { ___center };
        if (__0.applyExplosionToExtraHitCells)
            cells.UnionWith(___extraHitCellsThisImpact.Where(c => c.InBounds(__instance.Map)));
        Current.beamCells[__instance] = cells;
    }

    private static void BeamStage(Projectile_MultiExplosive_Beam __instance, MultiExplosive_BeamProperties __0, IntVec3 __1)
    {
        if (Current?.Flights.Contains(__instance) != true) return;
        var key = (__instance, __1);
        if (!Current.beamStages.TryGetValue(key, out var stages))
            Current.beamStages[key] = stages = new List<MultiExplosive_BeamProperties>();
        stages.Add(__0);
        Current.Stages.Add(__0.damageDef?.defName ?? "?");
    }

    private static void Belt(CompShield __instance, DamageInfo dinfo, out float __state) =>
        __state = Current?.ActiveBelt(__instance, dinfo) == true ? __instance.Energy : -1f;

    private static void BeltAfter(CompShield __instance, DamageInfo dinfo, bool absorbed, float __state)
    {
        if (__state >= 0) Current?.BeltResult(dinfo, absorbed, __state - __instance.Energy);
    }

    private static void Penetrated(bool __state, bool __result)
    {
        if (__state && Current != null)
        {
            Current.highAP++;
            if (!__result) Current.Problem("superior sharp AP rejected by test plate");
        }
    }
}

internal sealed partial class Trial
{
    internal bool InShot, InComponent, InMount;
    internal int skyImpacts, highAP;
    internal Thing ParentShot;
    internal readonly Dictionary<Thing, List<ThingDef>> children = new();
    internal readonly Dictionary<Thing, HashSet<IntVec3>> beamCells = new();
    internal readonly Dictionary<(Thing, IntVec3), List<MultiExplosive_BeamProperties>> beamStages = new();
    private readonly HashSet<Thing> damaged = new();
    private int beltChecks, shieldInputs, absorbedHits, bypasses, empBreaks, shipShells, shipHits, volleys;
    private float beltSpent;
    private string fixture;
    private IntVec3? landing;
    private bool jetCombat;
    internal int jetTools;
    internal Pawn jetVictim;
    private float jetDamage, bypassDamage;

    internal void VerbStep() => verbTicks++;

    internal void EnterMount(ThingComp source)
    {
        InMount = InPayload = source == selectedMount;
        if (InMount && source is CompShipArtillery) volleys++;
    }

    internal void ComponentTick(ThingComp source) => InComponent = source == component;

    internal Thing InterceptTarget(object source)
    {
        Thing incoming = source switch
        {
            CompLaserADS ads when ads == defense => ads.currentTarget,
            Projectile_ActiveInterceptor missile when interceptors.Contains(missile) => missile.intendedTarget.Thing,
            _ => null
        };
        if (incoming?.Spawned != true || !Flights.Contains(incoming)) return null;
        locked = true;
        return incoming;
    }

    internal void Stopped() => stopped = true;

    private void ObserveDefense()
    {
        if (defense is CompLaserADS ads) InterceptTarget(ads);
        if (defense is CompInterceptorSystem backpack && interceptors.Count > backpack.Props.burstCount)
            Problem("extra interceptor launch");
    }

    internal bool MustAbsorb(DamageInfo input) => belt?.ShieldState == ShieldState.Active &&
        input.Def != DamageDefOf.EMP && !input.Def.ignoreShields && (input.Def.isRanged || input.Def.isExplosive);

    internal bool ActiveBelt(CompShield shield, DamageInfo input) => shield == belt &&
        shield.ShieldState == ShieldState.Active && Credits(target, input) &&
        (input.Def.ignoreShields || input.Def.isRanged || input.Def.isExplosive || input.Def == DamageDefOf.EMP);

    internal void BeltResult(DamageInfo input, bool absorbed, float loss)
    {
        beltChecks++;
        beltSpent += loss;
        if (input.Def == DamageDefOf.EMP)
        {
            // CompShield breaks on EMP before the ordinary ranged branch.
            if (absorbed || loss <= 0 || belt.Energy != 0 || belt.ShieldState != ShieldState.Resetting)
                Problem("EMP did not discharge and reset active belt");
            else empBreaks++;
            return;
        }
        if (input.Def.defName is "KT_Beamflashlight" or "KTBeamBypassShields" or "KT_Narcotic_gas" &&
            !input.Def.ignoreShields) Problem("lost native shield bypass flag");
        if (input.Def.ignoreShields)
        {
            bypasses++;
            if (absorbed || Math.Abs(loss) > 0.0001f) Problem("ignoreShields contact consumed belt");
        }
        else
        {
            if (!absorbed) Problem("active belt leaked ranged input");
            if (absorbed && loss > 0) absorbedHits++;
        }
    }

    // Independent structural expectations from the three packs' 1.7 definitions.
    // A missing extension must not turn an expected parent into an ordinary projectile.
    private static readonly Dictionary<string, (string child, int count)> ChainBaseline = new()
    {
        ["KT_WLL_Bullet"] = ("KTLM_BULLET_Splinter", 8),
        ["Bullet_KT_Plasma_Pistol"] = ("KT_Bullet_shield_overloader", 2),
        ["Bullet_KT_Plasmagun"] = ("KT_Bullet_shield_overloader", 2),
        ["KT_Bullet_Splitter_Gun"] = ("KT_Bullet_Splitter_Gun_bulletLaunches", 8),
        ["KT_HPLASMA_Bullet_II"] = ("KT_HPLASMA_Bullet_II_bulletLaunches", 3),
        ["KT_Bullet_Main_battlewalker_main_gun"] = ("KT_Bullet_AG_TANK_Turret", 5),
        ["Bullet_KT100MMCANNON_II"] = ("Bullet_KT100MMCANNON_II_bulletLaunches", 12),
        ["Bullet_KTDOOMCANNON_II"] = ("Bullet_KTDOOMCANNON_1_II", 1),
        ["Bullet_KTDOOMCANNON_1_II"] = ("Bullet_KTDOOMCANNON_2_II", 1),
        ["KT_Bullet_protontorpedo"] = ("KT_Bullet_Splitter_Gun_bulletLaunches", 8),
        ["KTLM_BULLET"] = ("KTLM_BULLET_Splinter", 6),
        ["KT_Bullet_Doom_missile"] = ("KT_Bullet_Doom_missile_bulletLaunches", 5),
        ["Bullet_KTPLASMACANNON"] = ("KT_Bullet_shield_overloader", 4),
        ["Bullet_TripletTurbolasers"] = ("KT_Bullet_TripletTurbolasers_EMP_bulletLaunches", 1),
        ["Bullet_TripletTurbolasers_II"] = ("KT_Bullet_TripletTurbolasers_EMP_bulletLaunches", 1),
        ["Bullet_Orbital_missile_Eden"] = ("Bullet_Orbital_missile_Eden_I", 1),
        ["Bullet_Orbital_missile_Eden_I"] = ("Bullet_Orbital_missile_Eden_II", 1),
        ["Bullet_Orbital_missile_Eden_II"] = ("Bullet_Orbital_missile_Eden_III", 1),
        ["UFC_BIO_Mugirl_Heavycannon_Bullet"] = ("KT_Bullet_AG_TANK_Turret", 3),
        ["UFC_LargeDropturret_missile_Bullet"] = ("KT_Bullet_Doom_missile_bulletLaunches", 8),
        ["UFC_GrenadeLauncher_Bullet"] = ("KTLM_BULLET_Splinter", 3),
        ["UFC_Missile_Bullet"] = ("KTLM_BULLET_Splinter", 4)
    };

    private void CheckChains()
    {
        foreach (var shot in flightOrder)
        {
            var ext = shot.def.GetModExtension<MultiExplosiveExtension>();
            if (ChainBaseline.TryGetValue(shot.def.defName, out var baseline) &&
                (ext?.bulletLaunches?.Count != 1 || ext.bulletLaunches[0].projectileDef?.defName != baseline.child ||
                 ext.bulletLaunches[0].bulletCount != baseline.count || shot is not Projectile_MultiExplosive))
                Problem("lost native split configuration " + shot.def.defName);
            if (ext?.bulletLaunches?.Count > 0)
            {
                var configured = ext.bulletLaunches.SelectMany(p => Enumerable.Repeat(p.projectileDef, p.bulletCount));
                if (!children.TryGetValue(shot, out var actual))
                    throw new Unavailable("no child release " + shot.def.defName);
                if (!actual.SequenceEqual(configured)) Problem("child order/type/count mismatch " + shot.def.defName);
            }
            string beamSequence = shot.def.defName switch
            {
                "Bullet_KT_Sniper" or "Bullet_KT_HEAVYLASERCANNON" => "KTREDomb",
                "Bullet_KT_SPEAR" => "KTREDomb_20P",
                "Bullet_KTLASERTURRET" or "UFC_BIO_CATGIRL_Laser_Bullet" => "EMP,KTBLUEBomb_slow",
                _ => null
            };
            var stages = shot.def.GetModExtension<MultiExplosive_BeamExtension>()?.MultiExplosive_Beams;
            if (beamSequence != null && (shot is not Projectile_MultiExplosive_Beam || stages == null ||
                string.Join(",", stages.Select(x => x.damageDef?.defName)) != beamSequence))
                Problem("lost native beam configuration " + shot.def.defName);
            if (shot is Projectile_MultiExplosive_Beam)
            {
                if (stages == null || stages.Count == 0) continue;
                if (!beamCells.TryGetValue(shot, out var cells)) throw new Unavailable("missing beam impact");
                if (beamStages.Keys.Count(k => k.Item1 == shot) != cells.Count ||
                    cells.Any(c => !beamStages.TryGetValue((shot, c), out var actual) || !actual.SequenceEqual(stages)))
                    Problem("beam explosion cell/stage mismatch " + shot.def.defName);
            }
            if (shot is not Projectile_MultiExplosive) continue;
            stagesByShot.TryGetValue(shot, out var names);
            if (Salvo && shot.def.defName is "KT_FlyOver_Bomber_bullet" or "Bullet_OrbitalBombardment_Eden")
            {
                string sequence = shot.def.defName == "KT_FlyOver_Bomber_bullet"
                    ? "KTBlueBomb_50P,EMP" : "KT_SEALBomb_With_II_effect,Stun";
                if (ext?.multiexplosions == null ||
                    string.Join(",", ext.multiexplosions.Select(s => s.damageDef?.defName)) != sequence)
                    Problem("lost native stage configuration " + shot.def.defName);
            }
            if (ext?.multiexplosions == null || ext.multiexplosions.Count == 0)
            {
                if (names != null) Problem("unconfigured explosion " + shot.def.defName);
                continue;
            }
            if (names == null) throw new Unavailable("no multi-explosion stages for " + shot.def.defName);
            if (!names.SequenceEqual(ext.multiexplosions.Select(s => s.damageDef?.defName ?? "?")))
                Problem("stage sequence mismatch " + shot.def.defName);
            CheckStageDelivery(shot, names);
        }
    }
}
