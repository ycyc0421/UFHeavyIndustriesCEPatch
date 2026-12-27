using System;
using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using Verse;

namespace UFHIWeaponQA;

internal sealed partial class Trial
{
    private readonly Dictionary<Pawn, float> initialEffects = new();
    private readonly HashSet<Pawn> priorTerror = new();
    private bool empStun, empInput;
    private IEnumerator<int> workflow;
    private Outcome outcome;
    private string reason = "ok", evidence, status = "PASS", special;
    private int seed, elapsed, repetition, quiet, loaded, gasPeak;
    private int driven;
    private bool SpecialCase => row.Kind == "strike" || row.Mode == "reflect";
    private bool patched => ModsConfig.IsActive("rimdev.ufhi.ce17");
    private int Budget => remote != null ? 18000 : SpecialCase || mount >= 0 ? 7200 : 3600;
    internal bool Finished => outcome != null;

    internal void Begin(int attempt)
    {
        repetition = attempt;
        seed = 17 + repetition;
        controlledFire = row.IsLance && row.Scenario == "detached";
        heavyEmp = row.Kind == "melee" && row.Scenario == "heavyemp";
        if (controlledFire || heavyEmp) row = row with { Scenario = "basic" };
        if (row.Scenario is "emp2" or "emp3" && row.DefName == "KT_Main_battlewalker_EMPlauncher")
        {
            seed += row.Scenario == "emp2" ? 1 : 2;
            row = row with { Scenario = "basic" };
        }
        foreach (char c in row.Id + "/" + (Exposed ? "basic" : row.Scenario)) seed = unchecked(seed * 31 + c);
        Observers.Current = this;
        workflow = Workflow();
        Step();
    }

    private void Seeded(Action run)
    {
        Rand.PushState(seed);
        try { run(); }
        finally { Rand.PopState(); }
    }

    private IEnumerator<int> Workflow()
    {
        if (row.Scenario == "power")
        {
            foreach (int tick in Generator()) yield return tick;
            yield break;
        }
        Seeded(Prepare);
        if (controlledFire)
        {
            Seeded(ProbeDetachedFire);
            yield break;
        }
        if (ShoulderCycle)
        {
            foreach (int tick in FireShoulder()) yield return tick;
            yield break;
        }
        if (beamBelts.Count > 0)
        {
            phase = "beam-belt-charge";
            for (int i = 0; i < 600 && beamBelts.Any(b => b.Energy < 0.5f); i++) yield return 0;
            if (beamBelts.Any(b => b.ShieldState != ShieldState.Active || b.Energy <= 0) ||
                Targets.Any(t => !t.Spawned || t.Map != map))
                throw new Unavailable("beam controls not ready");
        }
        if (defense is TurbojetBackpack.CompInterceptorSystem pd)
        {
            phase = "wait-scan-window";
            // Start warmup so the wearer's native 480/720 tick scan lands in flight.
            // Leave the interval, active flag, projectile speed and aiming untouched.
            int interval = pd.Props.checkInterval;
            if (interval <= 135) throw new Unavailable("unexpected interceptor interval");
            while ((target.HashOffsetTicks() + 135) % interval != 0) yield return 0;
            if (!target.Spawned || !caster.Spawned || target.Position != origin || caster.Position != end)
                throw new Unavailable("moved before scan window");
            bindingEvidence += $" scanInterval={interval} scanDelay=135 waitTicks={driven}";
        }
        if (belt != null)
        {
            phase = "charge-belt";
            for (int i = 0; i < 600 && belt.Energy < 0.5f; i++) yield return 0;
            if (belt.ShieldState != ShieldState.Active || belt.Energy <= 0 || !target.Spawned ||
                target.Position != end || !caster.Spawned || caster.Position != origin)
                throw new Unavailable("belt or fixed lane not ready");
            beltBefore = belt.Energy;
        }
        if (row.Mode == "reflect")
        {
            phase = "charge-network";
            while (!NetworkReady()) yield return 0;
            Seeded(PrepareIncoming);
        }
        foreach (var pawn in Targets.OfType<Pawn>())
        {
            if (pawn.MentalStateDef?.defName == "Terror") priorTerror.Add(pawn);
            string effect = Sedative ? "Anesthetic" : "KT_PsychicKiller";
            initialEffects[pawn] = pawn.health.hediffSet.hediffs.FirstOrDefault(h => h.def.defName == effect)?.Severity ?? 0;
        }
        if (row.DefName == "SmokepopMech" && map.gasGrid.DensityAt(origin, GasType.BlindSmoke) > 0 ||
            row.Mode.EndsWith("_gas") && map.gasGrid.DensityAt(end, GasType.ToxGas) > 0)
            throw new Unavailable("gas already present");
        if (Emp && target is Pawn initial && initial.stances?.stunner?.Stunned == true)
            throw new Unavailable("EMP target already stunned");
        if (row.Kind == "strike") Seeded(OrderStrike);
        else Seeded(Cast);
        if (Emp && target is Pawn empTarget) ObserveEmp(empTarget.stances?.stunner);
        if (destructive || accepted == false) yield break;
        if (melee && Action.state != VerbState.Bursting && !Action.WarmingUp &&
            Flights.Count + blasts.Count + moving.Count == 0) yield break;
        do
        {
            yield return 0;
            flightTicks++;
            if (Emp && target is Pawn victim) ObserveEmp(victim.stances?.stunner);
            if (weapon?.TryGetComp<CompSustainedShoot>()?.isActive == true) sustainedTicks++;
            if (defense != null) ObserveDefense();
            if (row.Mode == "reflect") ObserveReturn();
            if (jumped && caster.Spawned && !moving.Any(t => t is PawnFlyer && t.Spawned))
                landing ??= caster.Position;
            if (row.Kind == "strike") ObserveStrike();
            if (row.DefName == "SmokepopMech" || row.Mode.EndsWith("_gas"))
            {
                var center = row.Kind == "strike" ? end : origin;
                var gas = row.Kind == "strike" ? GasType.ToxGas : GasType.BlindSmoke;
                if (blasts.Count > 0)
                    foreach (var blast in blasts.Where(b => b.Position.InBounds(map)))
                        gasPeak = Math.Max(gasPeak, map.gasGrid.DensityAt(blast.Position, gas));
                gasPeak = Math.Max(gasPeak, map.gasGrid.DensityAt(center, gas));
            }
            if (row.Mode == "manual" && Attempts > 0 && caster is Building_TurretGun turret)
            {
                if (primaryShots > 0 && turret.CurrentTarget.IsValid && turret.CurrentTarget != aim)
                    Problem("manual target changed");
                AccessTools.Field(turret.GetType(), "holdFire")?.SetValue(turret, true);
            }
            if (Flights.Count > 4096 || blasts.Count > 8192)
                throw new Unavailable("payload count budget");
            bool waiting = Action?.state == VerbState.Bursting || Action?.WarmingUp == true ||
                WaitingForFragments ||
                (row.Mode == "manual" && Attempts == 0) ||
                (component != null && hits == 0 && blasts.Count == 0 && caster.Spawned && flightTicks < 900) ||
                (row.Kind == "strike" && StrikePending()) ||
                Flights.Any(t => t.Spawned) || blasts.Any(t => t.Spawned) ||
                moving.Any(t => t.Spawned) || interceptors.Any(t => t.Spawned);
            quiet = waiting ? 0 : quiet + 1;
        } while (quiet < 5);
    }

    internal void AdvanceWorld()
    {
        int previous = elapsed;
        driven++;
        Rand.PushState(unchecked(seed + elapsed * 7919));
        try { Find.TickManager.DoSingleTick(); }
        finally { Rand.PopState(); }
        if (elapsed != previous + 1)
        {
            throw new InvalidOperationException("unexpected number of game tick callbacks");
        }
    }

    internal void Step()
    {
        try
        {
            if (elapsed++ > Budget) throw new Unavailable("world tick budget=" + Budget);
            if (workflow.MoveNext()) return;
            completed = true;
            Sample();
            phase = "judge";
            if (row.Scenario == "power") evidence = "generator-fueled-output";
            else if (controlledFire) evidence = JudgeDetachedFire();
            else
            {
                if (!SpecialCase) CheckFeed();
                evidence = SpecialCase ? JudgeSpecial() : Judge();
            }
        }
        catch (Unavailable e)
        {
            status = e.Status;
            reason = phase + ":" + e.Message;
        }
        catch (Exception e)
        {
            Problem(Error(e));
            reason = phase + ":exception";
        }
        Complete();
    }

    private void Complete()
    {
        if (driven != elapsed - 1) throw new InvalidOperationException("unexpected external game tick");
        try
        {
            workflow.Dispose();
            if (!completed) Sample();
            CheckRemoval();
        }
        catch (Exception e) { Problem(Error(e)); }
        finally { Observers.Current = null; }
        if (errors > 0)
        {
            status = "FAIL";
            evidence = null;
            if (reason == "ok") reason = "observed error";
        }
        outcome = new Outcome(status, evidence ?? Level(), $"reason={reason} seed={seed} ticks={elapsed-1} driven={driven} " +
            $"ammoOn={Controller.settings.EnableAmmoSystem} generic={Controller.settings.GenericAmmo} loaded={loaded} " +
            $"fixture={fixture} sustainedTicks={sustainedTicks} plateDamage={plateDamage:0.##} " +
            $"jetTools={jetTools} jetDamage={jetDamage:0.##} landing={landing} highAP={highAP} gas={gasPeak} " +
            $"beltChecks={beltChecks} absorbed={absorbedHits} bypass={bypasses} bypassDamage={bypassDamage:0.##} " +
            $"beltEMP={empBreaks} beltSpent={beltSpent:0.####} " +
            $"emp={empInput}/{empStun} shipHits={shipHits} volleys={volleys} shells={shipShells} skyImpacts={skyImpacts} children={children.Values.Sum(l => l.Count)} " +
            $"beamCells={beamStages.Count} {special} empTicks={empTicks} mentalApplications={mentalApplications} " +
            $"stagedShots={stagesByShot.Count} endCells={string.Join(";", terminalCells)} " +
            $"{ReturnEvidence()} {TimingEvidence()} {BeamProof()} missingStageStack={missingStageStack} " + Detail(),
            attachedPawns > 0, rejectedPawns > 0);
    }

    internal Outcome Finish()
    {
        if (!Finished)
        {
            status = "BLOCKED";
            reason = phase + ":clock stopped or isolation lost";
            Complete();
        }
        try
        {
            // PathGridDoorsBlockedJob holds references to live pawns and doors.
            // Join the native workers before despawning fixtures and their map.
            AccessTools.DeclaredMethod(typeof(PathFinder), "ForceCompleteScheduledJobs")
                .Invoke(map.pathFinder, null);
            Cleanup();
            if (remote != null && Find.WorldObjects.AllWorldObjects.OfType<WorldObject_GlobalAttackDevice>()
                .Any(d => d.instigator == caster)) Dirty = true;
        }
        catch (Exception e)
        {
            Dirty = true;
            Problem(Error(e));
        }
        if (Dirty) return new Outcome("FAIL", "cleanup", outcome.Detail + " cleanup=" + (firstError ?? "remote transfer still live"));
        return outcome;
    }
}
