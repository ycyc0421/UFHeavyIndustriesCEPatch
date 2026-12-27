using System;
using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using HarmonyLib;
using SRA;
using Verse;

namespace UFHIWeaponQA;

internal sealed partial class Observers
{
    private void InstallTiming()
    {
        Observe(AccessTools.DeclaredMethod(typeof(CompFragments), "Throw"), nameof(Throwing), nameof(Thrown));
        Observe(AccessTools.DeclaredMethod(typeof(CompFragments), "FragRoutine"), nameof(FragmentPlan));
        Observe(AccessTools.DeclaredMethod(typeof(DamageWorker), "ExplosionDamageThing"), nameof(BlastVictim), nameof(BlastDone));
        Observe(AccessTools.DeclaredMethod(typeof(Explosion), "StartExplosion"), after: nameof(Detonated));
        Observe(AccessTools.DeclaredMethod(typeof(ExplosionWithProcessing), "StartExplosion"), after: nameof(Detonated));
        Observe(AccessTools.DeclaredMethod(typeof(ExplosionCE), "StartExplosionCE"), after: nameof(Detonated));
    }

    private static void Throwing(CompFragments __instance, Thing instigator)
        => Current?.BeginThrow(__instance.parent, instigator);

    private static void Thrown()
    {
        if (Current != null) Current.throwing = false;
    }

    private static void FragmentPlan(Map map, Thing instigator, ThingDefCountClass frag)
        => Current?.Planned(map, instigator, frag);

    private static void BlastVictim(Explosion __0, Thing __1, out Explosion __state)
    {
        __state = Current?.currentBlast;
        if (Current != null) Current.currentBlast = __0;
        if (__1 is Projectile_MultiExplosive && Current?.Flights.Contains(__1) == true)
            Current.BlastOnRound(__0, __1);
    }

    private static void BlastDone(Explosion __state)
    {
        if (Current != null) Current.currentBlast = __state;
    }

    private static void Detonated(Explosion __instance) => Current?.Detonated(__instance);

    private static void StageEnd(Projectile_MultiExplosive __instance)
    {
        if (Current?.executing == __instance) Current.executing = null;
    }
}

internal sealed partial class Trial
{
    private readonly Dictionary<Thing, int> firedAt = new(), destroyedAt = new();
    private readonly Dictionary<Thing, string> damageSource = new(), hitRound = new();
    private readonly Dictionary<Thing, List<Explosion>> actualStages = new();
    private readonly Dictionary<Thing, Thing> blastParents = new();
    private readonly HashSet<Explosion> detonations = new();
    private readonly List<string> timing = new();
    private int frame, throwFrame = -1, throws, largePlan, smallPlan, largeActual, smallActual;
    private int empInputTick = -1, empStunTick = -1;
    private int primaryEmpHits, otherEmpHits;
    private Thing fragmentSource;
    internal bool throwing;
    internal Thing executing;
    private bool MortarControl => row.Mode == "reflect" && repetition == 2;
    private bool Salvo => row.Mode == "UFHICHE_Barrage_Area_heavy" ||
        row.Family == "flyover" && row.Mode == "cast" &&
        row.DefName is "KT_FlyOver_Bomber_Attack" or "KT_FlyOver_Supportship_Attack";
    internal void NextFrame() => frame++;

    // CE schedules fragments on rendered frames. Do not remove the test map
    // after the synchronous first burst while the coroutine still owns it.
    internal bool WaitingForFragments => throwFrame >= 0 && frame - throwFrame < 32 &&
        (frame - throwFrame < 12 || smallActual < smallPlan || largeActual < largePlan);

    private void Stamp(string name)
    {
        if (timing.Count < 14) timing.Add($"{elapsed}/{frame}:{name}");
    }

    internal void BeginThrow(Thing round, Thing source)
    {
        if (!MortarControl || !measuring || !Flights.Contains(round) || round.def != expected) return;
        throws++;
        throwing = true;
        fragmentSource = source;
        throwFrame = frame;
        Stamp("throw#" + round.thingIDNumber);
    }

    internal void Planned(Map arena, Thing source, ThingDefCountClass fragment)
    {
        if (!throwing || arena != map || source != fragmentSource) return;
        switch (fragment.thingDef.defName)
        {
            case "Fragment_Large": largePlan += fragment.count; break;
            case "Fragment_Small": smallPlan += fragment.count; break;
            default: Problem("unexpected fragment " + fragment.thingDef.defName); break;
        }
    }

    private bool Fragment(Thing shot, Thing source)
    {
        if (throwFrame < 0 || source != fragmentSource || shot.Map != map || shot is not ProjectileCE) return false;
        if (shot.def.defName == "Fragment_Large") largeActual++;
        else if (shot.def.defName == "Fragment_Small") smallActual++;
        else return false;
        int count = largeActual + smallActual;
        if (count == 1 || count == largePlan + smallPlan && !throwing) Stamp("frag" + count);
        return true;
    }

    private void CheckFragments()
    {
        if (throws > 1 || blasts.Count > 1 || largeActual > 16 || smallActual > 25)
            Problem("duplicate HE payload");
        if (throws == 1 && (largePlan != 16 || smallPlan != 25)) Problem("unexpected 81mm fragment plan");
        if (throws != 1 || blasts.Count != 1 || detonations.Count != 1 || largeActual != 16 || smallActual != 25 ||
            Flights.Any(t => t.Spawned) || pendingBlasts != 0)
            throw new Unavailable("incomplete real HE blast/fragment flight");
    }

    private void BlastStarted(Explosion blast)
    {
        if (executing != null)
        {
            blastParents[blast] = executing;
            if (!actualStages.TryGetValue(executing, out var entries))
                actualStages[executing] = entries = new List<Explosion>();
            entries.Add(blast);
        }
        if (Emp || row.Mode == "reflect" || Salvo || row.DefName is "KTMD_Apparel_ShoulderCannon" or "KT_Main_battlewalker_war_tramples")
            Stamp($"spawn#{blast.thingIDNumber}@{Coord(blast.Position)}");
    }

    internal void Detonated(Explosion blast)
    {
        if (!measuring || !payload.Contains(blast)) return;
        if (!detonations.Add(blast) && (MortarControl || Salvo || ShoulderCycle || SwordSweep))
            Problem("explosion started twice");
        if (Emp || row.Mode == "reflect" || Salvo)
            Stamp($"started#{blast.thingIDNumber}/{blast.damType?.defName}");
    }

    internal void BlastOnRound(Explosion source, Thing round)
    {
        blastParents.TryGetValue(source, out var owner);
        damageSource[round] = $"{elapsed}:blast#{source.thingIDNumber}/parent#{owner?.thingIDNumber}/{source.damType?.defName}";
    }

    private void RoundDamage(Thing round, DamageInfo input)
    {
        if (round is not Projectile_MultiExplosive || !Flights.Contains(round)) return;
        damageSource.TryGetValue(round, out var source);
        hitRound[round] = $"{source}@{elapsed}:{input.Def?.defName}/{input.Amount:0.##}/by#{input.Instigator?.thingIDNumber}";
    }

    private void CheckStageDelivery(Thing shot, IEnumerable<string> order)
    {
        if (!actualStages.TryGetValue(shot, out var deliveries))
            throw new Unavailable("stage callback without actual explosion");
        if (deliveries.Any(b => !detonations.Contains(b))) throw new Unavailable("spawn without actual explosion start");
        if (!deliveries.Select(b => b.damType?.defName).SequenceEqual(order))
            Problem("spawned explosion count/type mismatch " + shot.def.defName);
    }

    private string TimingEvidence()
    {
        var notes = new List<string>();
        if (blasts.Count != 0) notes.Add($"blastStarts={detonations.Count}");
        if (timing.Count != 0) notes.Add("timeline=" + string.Join(";", timing));
        if (MortarControl)
            notes.Add($"fragThrows={throws} fragPlanLS={largePlan}/{smallPlan} fragLaunchLS={largeActual}/{smallActual}");
        if (Emp && target != null)
        {
            notes.Add($"empTarget={target.thingIDNumber} empAt={empInputTick}/{empStunTick} " +
                $"empHits={primaryEmpHits}/{otherEmpHits} empDead={target is Pawn { Dead: true }}");
        }
        if (Emp || row.DefName is "KTMD_Apparel_ShoulderCannon" or "KT_Main_battlewalker_war_tramples")
        {
            notes.Add("blastAim=" + string.Join(";", blasts.Take(4).Select(b =>
                $"{b.damType?.defName}@{Coord(b.Position)}/r{b.radius:0.##}/d{b.Position.DistanceTo(end):0.##}")));
        }
        if (Salvo || flightOrder.Any(t => t is Projectile_MultiExplosive))
        {
            var rounds = flightOrder.OfType<Projectile_MultiExplosive>().ToList();
            int missing = 0, expectedTotal = 0;
            var failed = new List<string>();
            foreach (var shot in rounds)
            {
                int need = shot.def.GetModExtension<MultiExplosiveExtension>()?.multiexplosions?.Count ?? 0;
                if (need == 0) continue;
                expectedTotal += need;
                int calls = stagesByShot.GetValueOrDefault(shot)?.Count ?? 0;
                int actual = actualStages.GetValueOrDefault(shot)?.Count(detonations.Contains) ?? 0;
                if (need > 0 && need == calls && need == actual) continue;
                missing++;
                if (failed.Count < 6)
                    failed.Add($"#{shot.thingIDNumber}:{firedAt.GetValueOrDefault(shot)}>{hitRound.GetValueOrDefault(shot)}>" +
                        $"{destroyedAt.GetValueOrDefault(shot)}/{need}/{calls}/{actual}");
            }
            notes.Add($"stageTotals={expectedTotal}/{stagesByShot.Values.Sum(v => v.Count)}/{blastParents.Count}/{detonations.Count(blastParents.ContainsKey)} incompleteRounds={missing}/{rounds.Count}");
            notes.Add("roundLoss=" + string.Join(";", failed));
        }
        return string.Join(" ", notes);
    }
}
