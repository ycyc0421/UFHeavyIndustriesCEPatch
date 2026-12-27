using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace UFHIWeaponQA;

internal sealed partial class Observers
{
    private void InstallShoulder() => Observe(AccessTools.DeclaredMethod(typeof(CompApparelReloadable),
        "UsedOnce"), nameof(ChargeBefore), nameof(ChargeUsed));

    private static void ChargeBefore(CompApparelReloadable __instance, out int __state)
        => __state = __instance.RemainingCharges;

    private static void ChargeUsed(CompApparelReloadable __instance, int __state)
        => Current?.ShoulderDebit(__instance, __state);
}

internal sealed partial class Trial
{
    private bool ShoulderCycle => row.DefName == "KTMD_Apparel_ShoulderCannon" && row.Scenario == "basic";
    private int? depletedCharges;
    private float orderBombDamage;
    private int debits203;

    internal void ShoulderDebit(CompApparelReloadable source, int before)
    {
        if (!ShoulderCycle || source != charges) return;
        if (!InShot || before - source.RemainingCharges != 1) Problem("unexpected 203mm charge debit");
        debits203++;
    }

    private void ReloadShoulder()
    {
        int need = charges.MaxAmmoNeeded(true);
        if (charges.AmmoDef?.defName != "ComponentSpacer" || need != 4 - ChargeCount ||
            need <= 0 || need > charges.AmmoDef.stackLimit)
            throw new Unavailable("invalid shoulder cannon reload requirements");
        var parts = ThingMaker.MakeThing(charges.AmmoDef);
        parts.stackCount = need;
        charges.ReloadFrom(parts);
        bindingEvidence += $" reloadParts={need} consumed={parts.Destroyed}";
        if (!parts.Destroyed || ChargeCount != 4) Problem("incomplete shoulder cannon reload");
    }

    private IEnumerable<int> FireShoulder()
    {
        var pilot = (Pawn)caster;
        // JobMaker recycles Job objects. The load ID identifies each command.
        var jobs = new HashSet<int>();
        var firstCell = end;
        measuring = true;
        for (int i = 1; i <= 4; i++)
        {
            phase = "shoulder-order-" + i;
            if (i > 1)
            {
                end = firstCell + IntVec3.North * (16 * (i - 1));
                if (!Clear(end)) throw new Unavailable("next shoulder lane occupied");
                target = Wall(end);
                aim = new LocalTargetInfo(end);
            }
            int start = elapsed;
            int initial = ChargeCount;
            orderBombDamage = 0;
            if (!pilot.Spawned || pilot.Position != origin || Action.EquipmentSource != weapon ||
                !Action.CanHitTarget(aim) || !Action.Available() || !charges.CanBeUsed(out _))
                throw new Unavailable("worn shoulder order unavailable");
            Action.OrderForceTarget(aim);
            var job = pilot.CurJob;
            int orderId = job?.loadID ?? -1;
            accepted = job?.def == JobDefOf.UseVerbOnThingStatic && job.verbToUse == Action &&
                job.targetA == aim && orderId >= 0 && jobs.Add(orderId);
            if (accepted != true) throw new Unavailable("no fresh native shoulder job");
            int quietTicks = 0;
            do
            {
                yield return 0;
                flightTicks++;
                if (errors > 0) yield break;
                bool busy = pilot.CurJob?.loadID == orderId || pilot.stances.FullBodyBusy || Action.WarmingUp ||
                    Action.state == VerbState.Bursting || Flights.Any(t => t.Spawned) || blasts.Any(b => b.Spawned);
                quietTicks = busy ? 0 : quietTicks + 1;
            } while (quietTicks < 5);
            bindingEvidence += $" job{i}={orderId} order{i}={start}-{elapsed}/{initial}>{ChargeCount}/" +
                $"{flightOrder.LastOrDefault()?.thingIDNumber}/{blasts.LastOrDefault()?.thingIDNumber}/" +
                $"{target.thingIDNumber}/{orderBombDamage:0.###}";
            if (Attempts != i || Successes != i || debits203 != i || primaryShots != i || flightOrder.Count != i ||
                flightOrder[i-1] is not Projectile_Explosive || flightOrder[i-1].def != expected ||
                initial != 5 - i || ChargeCount != initial - 1 || blasts.Count != i ||
                detonations.Count != i || !detonations.Contains(blasts[i-1]) ||
                blasts[i-1].damType != DamageDefOf.Bomb || blasts[i-1].radius != 12 ||
                orderBombDamage <= 0 || !damaged.Contains(target))
            {
                Problem("shoulder order must pay one, launch one 203mm and damage fresh target by one blast");
                yield break;
            }
        }
        phase = "shoulder-dry";
        depletedCharges = ChargeCount;
        // The GUI validator reads Event.current. Drive the verb itself through
        // warmup and its native Available() check at the burst boundary.
        bool dry = ChargeCount == 0 && Action.CanHitTarget(aim) && !charges.CanBeUsed(out _) && !Action.Available();
        bool startedDry = Action.TryStartCastOn(aim);
        while (pilot.stances.FullBodyBusy || Action.WarmingUp || Action.state == VerbState.Bursting)
            yield return 0;
        bindingEvidence += $" dryStart={startedDry}";
        for (int i = 0; i < 5; i++) yield return 0;
        if (!dry || ChargeCount != 0 || Attempts != 4 || debits203 != 4 || Flights.Count != 4 || blasts.Count != 4)
            Problem("empty shoulder command not rejected");
        phase = "shoulder-reload";
        ReloadShoulder();
        bool ready = Action.Available() && Action.CanHitTarget(aim) && charges.CanBeUsed(out _);
        bindingEvidence += $" shoulderJobs={jobs.Count} dryRejected={dry} reloaded={ChargeCount} readyAgain={ready}";
        if (!ready) Problem("shoulder reload failed to restore valid command");
    }
}
