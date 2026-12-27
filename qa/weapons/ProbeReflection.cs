using System;
using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace UFHIWeaponQA;

internal sealed partial class Observers
{
    internal void WatchNetwork(bool patched)
    {
        foreach (var method in new[] { "HitSurface", "HitDome" })
            Observe(AccessTools.DeclaredMethod("DeflectorShields.ShieldNetwork:" + method), nameof(NetworkHit));
        Observe(AccessTools.DeclaredMethod("DeflectorShields.ShieldNetwork:SpendOnHit"), nameof(Paying), nameof(PaidHit));
        Observe(AccessTools.DeclaredMethod("DeflectorShields.ProjectileReflection:TryReturn"), after: nameof(Returned));
        if (patched)
            Observe(AccessTools.DeclaredMethod("UFHI.Shields.ReturnFlight:Redirect"), after: nameof(Redirected));
    }

    private static void NetworkHit(object __instance) => Current?.NetworkHit(__instance);
    private static void Paying(object __instance, float ___energy, out float __state) => __state = ___energy;
    private static void PaidHit(object __instance, float __0, float ___energy, float __state)
        => Current?.Debit(__instance, __state, ___energy, __0);
    private static void Returned(Projectile __0, Thing __1, bool __result)
    {
        if (__result) Current?.ReturnPlanned(__0, __1);
    }

    private static void Redirected(ProjectileCE __0, Thing __3, bool __result)
    {
        if (__result) Current?.Redirected(__0, __3);
    }
}

internal sealed partial class Trial
{
    private object network;
    private Building controller;
    private Pawn gunner;
    private int surfaceHits, plans, crossed, radius;
    private float energy;
    private bool Exposed => row.Mode == "reflect" && row.Scenario == "exposed";
    private int targetHP, debits;
    private readonly List<string> ledger = new();
    private readonly Dictionary<Thing, float> reversed = new();
    private readonly HashSet<Thing> travelledBack = new();
    private readonly HashSet<Thing> fragmentReturns = new();
    private readonly HashSet<Thing> inside = new();

    private void PrepareNetwork()
    {
        var grid = map.components.SingleOrDefault(c => c.GetType().FullName == "DeflectorShields.ShieldGrid")
            ?? throw new Unavailable("no shield grid");
        end = map.Center;
        origin = end + IntVec3.East * 3;
        var def = Require<ThingDef>(row.DefName);
        var type = AccessTools.TypeByName("DeflectorShields.DeflectorShieldController");
        if (type == null || !type.IsAssignableFrom(def.thingClass))
            throw new Unavailable("incompatible loaded controller " + def.thingClass?.FullName);
        controller = SpawnBuilding(def);
        Set(controller, "Enabled", !Exposed);
        Set(controller, "ReflectionEnabled", true);
        Set(controller, "BlastSuppressionEnabled", false);
        Set(controller, "Mode", Enum.Parse(Read(controller, "Mode").GetType(), "Strict"));
        radius = row.DefName switch
        {
            "DeflectorShieldController" => 5,
            "KT_ATFieldGenerator" => 30,
            "UFC_Shield_AT" => 35,
            _ => throw new Unavailable("unknown network geometry")
        };
        if (radius == 5)
        {
            int order = 0;
            foreach (var offset in new[] { new IntVec3(-5, 0, -5), new IntVec3(-5, 0, 5),
                new IntVec3(5, 0, 5), new IntVec3(5, 0, -5) })
            {
                origin = end + offset;
                var projector = SpawnBuilding(Require<ThingDef>("DeflectorShieldProjector"));
                Set(projector, "Order", ++order);
            }
        }
        network = Call(grid, "Group", controller) ?? throw new Unavailable("network not registered");
        observers.WatchNetwork(patched);
    }

    private bool NetworkReady()
    {
        if (elapsed > 1600) throw new Unavailable("network startup timeout, power=" + supplies.All(c => c.PowerOn));
        return elapsed >= 650 && (bool)Read(network, "Active") == !Exposed && (bool)Read(controller, "ReflectionEnabled");
    }

    private void PrepareIncoming()
    {
        energy = (float)Read(network, "energy");
        distance = repetition == 2 ? 60 : 51;
        origin = end - IntVec3.North * distance;
        actorStart = Coord(origin);
        target = Wall(end);
        targetHP = target.HitPoints;
        target.SetFaction(Faction.OfPlayer);
        aim = target;
        if (repetition == 2)
        {
            var mortar = SpawnBuilding(Require<ThingDef>("Turret_Mortar")) as Building_TurretGunCE
                ?? throw new Unavailable("CE mortar absent");
            mortar.SetFaction(Faction.OfAncientsHostile);
            gunner = PawnAt(mortar.InteractionCell, enemy: true);
            if (mortar.MannableComp == null || gunner.Position != mortar.InteractionCell)
                throw new Unavailable("no mortar operator");
            mortar.MannableComp.ManForATick(gunner);
            weapon = mortar.Gun;
            Action = mortar.AttackVerb;
            var feed = mortar.CompAmmo ?? throw new Unavailable("no mortar ammunition");
            feed.CurrentAmmo = feed.SelectedAmmo = Require<AmmoDef>("Shell_HighExplosive");
            expected = Require<ThingDef>("Bullet_81mmMortarShell_HE");
            aim = end;
        }
        else
        {
            var shooter = PawnAt(origin, enemy: true);
            caster = shooter;
            Equip(shooter, Require<ThingDef>(repetition == 0 ? "KT_BoltgunP" : "Gun_AssaultRifle"));
            Action = shooter.equipment.PrimaryEq.PrimaryVerb;
            expected = Require<ThingDef>(repetition == 0 ? "Bullet_KT_BoltgunP" : "Bullet_556x45mmNATO_FMJ");
        }
        if (Action.Caster != caster || !caster.HostileTo(controller)) throw new Unavailable("hostile shooter required");
        carrier = controller.def.defName;
        binding = "reflect/" + weapon.def.defName;
        observers.Watch(Action, expected);
        PrepareFeed();
        if (Action is Verb_LaunchProjectileCE ce && ce.Projectile != expected)
            throw new Unavailable("unexpected CE control ammo " + ce.Projectile?.defName);
    }

    internal void NetworkHit(object group)
    {
        if (measuring && group == network) surfaceHits++;
    }

    internal void Debit(object group, float beforeHit, float afterHit, float cost)
    {
        if (!measuring || group != network) return;
        debits++;
        if (ledger.Count < 8) ledger.Add($"{elapsed}:{beforeHit}/{afterHit}/{cost}");
        if (!float.IsFinite(beforeHit + afterHit + cost) || !(beforeHit > afterHit) || cost <= 0 ||
            Math.Abs(afterHit - Math.Max(0f, beforeHit - cost)) > 0.01f)
            Problem("missing or inconsistent shield debit");
    }

    internal void ReturnPlanned(Projectile shot, Thing device)
    {
        if (!measuring || device != controller) return;
        plans++;
        if (!Flights.Contains(shot)) return; // CE supplies a transient plan to the native worker.
        var start = (Vector3)Read(shot, "origin");
        var dest = (Vector3)Read(shot, "destination");
        if (shot.Launcher != caster || dest.z >= start.z || !reversed.TryAdd(shot, start.z))
            Problem("native return identity or direction");
    }

    internal void Redirected(ProjectileCE shot, Thing device)
    {
        if (!measuring || device != controller || !Flights.Contains(shot)) return;
        if (MortarControl && shot.def.defName is ("Fragment_Large" or "Fragment_Small"))
        {
            if (shot.launcher != fragmentSource || throwFrame < 0 || !fragmentReturns.Add(shot))
                Problem("unattributed or repeated fragment return");
            Stamp("returnFrag#" + shot.thingIDNumber);
        }
        else if (shot.def != expected) Problem("unexpected reflected projectile");
        if (shot.launcher != (gunner ?? caster) || !shot.canTargetSelf || shot.Destination.y >= shot.origin.y ||
            !reversed.TryAdd(shot, shot.origin.y) ||
            !(bool)Call("UFHI.Shields.ReturnFlight", "ReturnedBy", shot, Faction.OfPlayer))
            Problem("CE return attribution or direction");
    }

    private void ObserveReturn()
    {
        foreach (var shot in flightOrder.Where(t => t.Spawned && (t.def == expected || fragmentReturns.Contains(t))))
        {
            float z = shot is ProjectileCE ce ? ce.ExactPosition.z : ((Projectile)shot).ExactPosition.z;
            if (reversed.TryGetValue(shot, out float contact))
            {
                if (z < contact - 0.05f) travelledBack.Add(shot);
            }
            else if (repetition != 2 && z > end.z - radius + 1 && z <= end.z + 1 &&
                Math.Abs(shot.Position.x - end.x) <= 3 && (bool)Read(network, "Active"))
                inside.Add(shot);
        }
        crossed = inside.Count;
    }

    private string ReturnEvidence()
    {
        if (row.Mode != "reflect" || network == null) return "";
        return $"control={repetition} exposed={Exposed} contacts={surfaceHits} plans={plans} redirected={reversed.Count} " +
            $"traversed={travelledBack.Count} crossed={crossed} energy={energy}/{Read(network, "energy")} " +
            $"primaryReturns={reversed.Keys.Count(t => t.def == expected)} fragmentReturns={fragmentReturns.Count} " +
            $"fragmentTravel={travelledBack.Count(fragmentReturns.Contains)} " +
            $"debits={debits} debitLedger={string.Join(",", ledger)} insideHP={targetHP}/{target?.HitPoints}";
    }

    private string JudgeReturn()
    {
        CheckFeed();
        if (debits != surfaceHits) Problem("shield contact/debit count mismatch");
        if (accepted != true || Successes == 0 || primaryShots == 0 || wrongProjectile > 0)
            throw new Unavailable("no confirmed hostile control launch");
        bool landedInside = targetDamage > 0 || target.Destroyed || target.HitPoints < targetHP ||
            blasts.Any(b => b.Position.DistanceTo(end) <= radius - (radius == 5 ? 1 : 4));
        bool nativeCrossing = repetition != 0 && !patched && surfaceHits == 0 && (crossed > 0 || landedInside);
        if (!Exposed && !nativeCrossing && (crossed > 0 || landedInside))
            Problem("active network penetration");
        if (repetition == 2) CheckFragments();
        if (Exposed)
        {
            if ((bool)Read(network, "Active") || surfaceHits + plans + reversed.Count + debits > 0)
                Problem("disabled network intervened");
            if (targetDamage <= 0 || !hitThings.Contains(target) || target.HitPoints >= targetHP && !target.Destroyed)
                throw new Unavailable("unshielded control lacks positive damage on inner target");
            return "exposed-target-damage";
        }
        if (repetition == 2 && !landedInside && surfaceHits == 0)
            throw new Unavailable("no in-dome impact or contact");
        if (nativeCrossing) return "baseline-ce-crossing";
        if (surfaceHits == 0) throw new Unavailable("no observed network contact");
        if (plans != surfaceHits || reversed.Count != plans || surfaceHits != primaryShots + fragmentReturns.Count ||
            reversed.Keys.Count(t => t.def == expected) != primaryShots)
            Problem("not exactly one contact and return per shot");
        if (travelledBack.Count == 0 || travelledBack.Count != reversed.Count)
            throw new Unavailable("return displacement not confirmed");
        return "reflected-flight";
    }
}
