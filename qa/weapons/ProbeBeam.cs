using System.Collections.Generic;
using RimWorld;
using Verse;

namespace UFHIWeaponQA;

internal sealed partial class Observers
{
    private static void GuardEnter(Thing __0, Thing __2, out bool __state)
    {
        __state = Current?.FiringBeam(__2) == true && Current.BeamCall && Current.ignition == __0;
        if (__state) Current.BeginGuard(__0);
    }

    private static void GuardExit(bool __state)
    {
        if (__state) Current?.EndGuard();
    }
}

internal sealed partial class Trial
{
    private readonly List<CompShield> beamBelts = new();
    private bool controlledFire;
    private Pawn removedControl;
    private int legalRolls, detachedRolls, refusedControl;
    internal bool BeamCall => InShot || controlledFire;

    // Direct mechanism control, never used to score the natural sweep.
    // Let SRA perform its own CanEverAttachFire, chance and fire-size rolls.
    private void ProbeDetachedFire()
    {
        phase = "controlled-on-map";
        if (caster?.def.defName != "KT_Turret_Tachyon_Lances" || !caster.Spawned ||
            Action is not SRA.Verb_SRAShootBeam || Action.Caster != caster ||
            Action.verbProps.beamChanceToAttachFire <= 0)
            throw new Unavailable("unbound SRA ignition");
        var apply = HarmonyLib.AccessTools.DeclaredMethod(typeof(SRA.Verb_SRAShootBeam),
            "TryApplyBeamFire", new[] { typeof(Thing) });
        var live = PawnAt(end + IntVec3.East * 2, enemy: true);
        removedControl = PawnAt(end + IntVec3.West * 2, enemy: true);
        Targets.Add(live);
        Targets.Add(removedControl);
        measuring = true;
        if (!live.CanEverAttachFire() || live.HasAttachment(ThingDefOf.Fire) ||
            !removedControl.CanEverAttachFire() || removedControl.HasAttachment(ThingDefOf.Fire))
            throw new Unavailable("need two clean flammable targets");
        while (legalRolls < 12 && AttachCalls == 0)
        {
            legalRolls++;
            apply.Invoke(Action, new object[] { live });
        }
        if (attachedPawns != 1 || !live.HasAttachment(ThingDefOf.Fire))
            throw new Unavailable("no live attached fire");
        phase = "controlled-off-map";
        removedControl.DeSpawn();
        if (removedControl.Destroyed || removedControl.Spawned || removedControl.Map != null ||
            !removedControl.CanEverAttachFire() || removedControl.HasAttachment(ThingDefOf.Fire))
            throw new Unavailable("detached pawn not eligible");
        bindingEvidence += $" detachedEligible=True removedId={removedControl.thingIDNumber}";
        while (detachedRolls < 12 && guardRejected == 0 && DetachedCalls == 0 && errors == 0)
        {
            detachedRolls++;
            apply.Invoke(Action, new object[] { removedControl });
        }
    }

    private string JudgeDetachedFire()
    {
        if (FireChecks != legalRolls + detachedRolls || Attempts != 0 || hits != 0 || GroundCalls != 0)
            Problem("unexpected controlled fire route");
        if (DetachedCalls != 0 || nullMap != 0 || removedControl.HasAttachment(ThingDefOf.Fire))
            Problem("fire forwarded to detached pawn");
        if (refusedControl != 1 || guardRejected != 1 || guardLegal != 1 || guardForwarded != 1 ||
            guardEntries != 2 || AttachCalls != 1 || attachedPawns != 1 || FireStarts != 1)
            throw new Unavailable("missing paired legal and detached branches");
        return "controlled-sra-fire";
    }

    internal Thing ignition, attaching;
    private Thing guarded;
    private int guardEntries, guardLegal, guardForwarded, guardRejected, attachedPawns, rejectedPawns;
    private int attachedBefore;
    private bool legal;
    private string firstRejection, firstAttachment, firstAttachedFire;

    internal void BeginGuard(Thing victim)
    {
        guardEntries++;
        guarded = victim;
        legal = victim.Spawned && victim.Map != null;
        if (legal) guardLegal++;
        attachedBefore = AttachCalls;
    }

    internal void EndGuard()
    {
        int calls = AttachCalls - attachedBefore;
        if (legal)
        {
            if (calls != 1) Problem("legal beam attach forwarded " + calls + " times");
            else guardForwarded++;
        }
        else if (calls != 0) Problem("guard forwarded an off-map target");
        else
        {
            guardRejected++;
            if (controlledFire && guarded == removedControl && !removedControl.Destroyed &&
                !removedControl.Spawned && removedControl.Map == null && removedControl.CanEverAttachFire())
                refusedControl++;
            if (guarded is Pawn && damaged.Contains(guarded) && !guarded.Spawned && guarded.Map == null)
            {
                rejectedPawns++;
                firstRejection ??= $"{guarded.thingIDNumber}@{Attempts}";
            }
        }
        guarded = null;
    }

    internal void AttachAttempt(Thing victim)
    {
        attaching = victim;
        if (ignition != victim || !BeamCall) return;
        if (patched && guarded != victim) Problem("beam attachment bypassed guard");
        if (victim is Pawn && victim.Spawned && victim.Map == map)
            firstAttachment ??= $"{victim.thingIDNumber}@{Attempts}";
        if (!victim.Spawned || victim.Map == null) Problem("off-map TryAttachFire");
    }

    private string BeamProof() => !row.IsLance ? "" :
        $"attachChance={Action?.verbProps.beamChanceToAttachFire} guardEntries={guardEntries} " +
        $"guardLegal={guardLegal} guardForwarded={guardForwarded} guardRejected={guardRejected} " +
        $"rejectedPawns={rejectedPawns} rejectedAt={firstRejection} attachedPawns={attachedPawns} " +
        $"legalAt={firstAttachment} attachedFire={firstAttachedFire} " +
        $"controlledFire={controlledFire} legalRolls={legalRolls} detachedRolls={detachedRolls} refusedControl={refusedControl}";
}
