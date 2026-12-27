using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CombatExtended;
using RimWorld;
using SRA;
using Verse;

namespace UFHIWeaponQA;

internal sealed partial class Trial
{
    private readonly Map map;
    private Row row;
    private readonly Observers observers;
    private readonly Map remote;
    private readonly bool destructive;
    private string phase = "init";
    private int kills, pendingBlasts;
    private string actorEnd;
    internal bool Dirty { get; private set; }

    internal Trial(Map map, Row row, Observers observers, Map remote, bool destructive)
    {
        this.map = map;
        this.row = row;
        this.observers = observers;
        this.remote = remote;
        this.destructive = destructive;
    }

    internal static string Error(Exception e)
    {
        while (e is TargetInvocationException && e.InnerException != null) e = e.InnerException;
        return Trim(e.GetType().FullName + ":" + e.Message, 480) + " " + Trim(e.StackTrace, 6000);
    }

    private static string Trim(string text, int max) => text?.Length > max ? text.Substring(0, max) : text;

    private void Sample()
    {
        after = Ammo?.CurMagCount ?? -1;
        chargeAfter = depletedCharges ?? ChargeCount;
        mentalAfter = (target as Pawn)?.MentalStateDef?.defName;
        fuelAfter = fuel?.Fuel ?? -1;
        beltAfter = belt?.Energy ?? -1;
        job = (caster as Pawn)?.CurJobDef?.defName ?? "-";
        kills = Targets.Count(t => t.Destroyed || t is Pawn { Dead: true });
        pendingBlasts = blasts.Count(t => t.Spawned);
        actorEnd = caster?.Spawned == true ? Coord(caster.Position) : "-";
    }

    private void Cleanup()
    {
        phase = "cleanup";
        measuring = false;
        try { Action?.Reset(); }
        catch (Exception e) { Dirty = true; Problem(Error(e)); }
        foreach (var power in supplies)
            if (power.parent.Spawned) power.transNet = null;
        foreach (var host in hosts)
            if (host.Spawned && host.Map == map) host.DeSpawn();
        foreach (var pawn in actors)
        {
            if (pawn.Spawned && pawn.Map == map) pawn.DeSpawn();
            if (Find.WorldPawns.Contains(pawn)) Find.WorldPawns.RemoveAndDiscardPawnViaGC(pawn);
        }
    }

    private void CheckFeed()
    {
        if (melee || coaxial)
        {
            if (before >= 0 && (before != after || Payments != 0))
                Problem("non-primary action consumed magazine");
            if (coaxial && caster is Building_TurretGunHasSpeed { UsesIndependentCoaxialAmmo: true } &&
                coaxBefore - coaxAfter != primaryShots) Problem("coaxial cost mismatch");
            return;
        }
        if (before >= 0)
        {
            if (after < 0 || before - after != Successes * cost || Paid != before - after)
                Problem("magazine debit mismatch");
            if (Payments != Successes) Problem("shot payment count mismatch");
        }
        if (chargeBefore >= 0 && chargeBefore - chargeAfter != Successes)
            Problem("apparel or ability charge mismatch");
        if (fuelBefore >= 0 && Action?.verbProps.consumeFuelPerShot > 0 &&
            Math.Abs(fuelBefore - fuelAfter - Successes * Action.verbProps.consumeFuelPerShot) > 0.01f)
            Problem("fuel debit mismatch");
    }

    private void CheckProjectiles()
    {
        if (row.DefName == "KTMD_Apparel_ShoulderCannon")
        {
            int orders = ShoulderCycle ? 4 : 1;
            if (expected?.defName != "Proj_203mm" || expected.thingClass != typeof(Projectile_Explosive) ||
                primaryShots != orders || Successes != orders || chargeBefore - chargeAfter != orders ||
                flightOrder.Count(t => t is Projectile_Explosive && t.def == expected) != orders ||
                detonations.Count(b => b.damType == DamageDefOf.Bomb && b.radius == 12) != orders)
                Problem("shoulder cannon native 203mm launches, charges or blasts mismatch");
        }
        if (row.DefName == "KT_Main_battlewalker_war_tramples" && (primaryShots != 2 ||
            Successes != 2 || detonations.Count(b => b.damType?.defName == "KTBomb_EMPTY") != 2))
            Problem("incomplete two-shot stomp");
        if (wrongProjectile != 0) Problem("unexpected primary projectile");
        if (coaxial || Action is Verb_LaunchProjectile && expected != null && ability == null)
        {
            int n = Action is Verb_ShootWithOffset offset ? offset.ProjectilesPerShot : 1;
            if (primaryShots != (coaxial ? 1 : Successes * n)) Problem("primary projectile count mismatch");
        }
        if (expected != null && primaryShots == 0)
            throw new Unavailable("no observed primary launch");
        if (abilityMagazine != null && expected != null &&
            primaryShots != Successes * (expected.GetModExtension<TurbojetBackpack.BarrageExtension>()?.burstCount ?? 8))
            Problem("backpack barrage count mismatch");
        if (Action is Verb_ShootOneUse && Action.state != VerbState.Bursting && !weapon.Destroyed)
            Problem("single-use weapon survived completed shot");
        if (expected?.thingClass == typeof(Projectile_BulletWithEffect) && ImpactEffect != null &&
            Effects != primaryShots && targetDamage > 0)
            Problem("SRA impact effect count mismatch");
        if (expected?.thingClass == typeof(Projectile_BeamWithEffect) &&
            (BeamImpacts != primaryShots || ImpactEffect == null || Effects != primaryShots))
            Problem("SRA beam impact or effect count mismatch");

        CheckChains();
    }

    private bool NewEffect(string name) => Targets.OfType<Pawn>().Any(p => hitThings.Contains(p) &&
        p.health.hediffSet.hediffs.Any(h => h.def.defName == name && h.Severity > initialEffects.GetValueOrDefault(p)));

    private string Judge()
    {
        if (empty)
        {
            if (Successes != 0 || Flights.Count != 0 || hits != 0 || after != 0 || Payments != 0)
                Problem("dry trigger emitted or paid");
            if (accepted == true && (available != false || Action.WarmingUp || Action.state == VerbState.Bursting))
                throw new Unavailable("dry cast accepted without confirmed availability block");
            if (available == true && OutOfAmmo == 0 && TacticalChecks == 0 && job != CE_JobDefOf.ReloadWeapon.defName)
                throw new Unavailable("rejection not attributable to empty magazine");
            return "dry-rejection";
        }
        if (accepted != true)
            throw new Unavailable("cast rejected");
        if (!coaxial && component == null && Successes == 0 && row.Scenario != "riposte")
            throw new Unavailable(melee ? "swing missed or dodged" : "no completed TryCastShot");
        if (!completed) throw new Unavailable("incomplete advance");
        if (defense != null)
        {
            if (primaryShots != 1 || flightOrder[0].def != expected) throw new Unavailable("no unique incoming round");
            if (!stopped) throw new Unavailable(locked ? "no confirmed in-flight kill" : "no defensive lock");
            if (hits != 0 || blasts.Count != 0) Problem("stopped round still hit or exploded");
            return "intercept-destroyed";
        }
        if (mount >= 0 && mountShots == 0) throw new Unavailable("no launch by selected mount");
        if (selectedMount is CompShipArtillery &&
            (volleys < 10 || shipShells != volleys * 3 || skyImpacts != shipShells))
            Problem("incomplete ship volley or delayed impact");
        if (selectedMount is CompShipArtillery && shipHits == 0)
            throw new Unavailable("no delayed ship damage input on registered targets");
        if (!melee) CheckProjectiles();
        if (ShoulderCycle) return "four-orders-dry-reload";
        if (IsLaser)
        {
            int count = row.DefName == "KT_SMG" ? 5 : 3;
            if (expected?.defName != "Bullet_" + row.DefName || expected.thingClass != typeof(Projectile_BeamWithEffect)
                || Action.GetType() != typeof(Verb_Shoot)) Problem("lost original laser projectile or verb");
            if ((target.Spawned && Successes != count) || Successes > count ||
                primaryShots != Successes || BeamHits != laserInputs)
                Problem("laser burst, impact or effect count mismatch");
            if (BeamHits == 0) throw new Unavailable("no observed laser hit on target");
        }
        if (row.IsLance)
        {
            if (Successes != 60 || verbTicks < 59 || SweepSteps.Count != 60) Problem("incomplete tachyon sweep");
            if (row.Scenario == "bare")
            {
                if (Targets.Count != 0 || hits != 0 || FireChecks != 0) Problem("occupied bare sweep");
                if (GroundCalls == 0 || groundFires == 0) throw new Unavailable("no actual bare-ground ignition");
                return "bare-ground-fire";
            }
            if (row.Scenario == "fragile" && (kills < 2 || FireAfterDestruction < 2 || FollowUps == 0 ||
                PostFireCalls == 0 || FireStarts == 0 || !hitThings.Any(t => t is Pawn)))
                throw new Unavailable("no repeated post-destruction ignition check");
            if (row.Scenario == "fragile" && (PawnOffAt == 0 || PawnFollowUps == 0))
                throw new Unavailable("no damaged off-map pawn at ignition with subsequent shots");
        }
        if (row.Scenario == "fragile" && (!target.Destroyed || targetDamage <= 0))
            throw new Unavailable("fragile target survived");
        if (row.Scenario == "armor" && (ArmorCalls == 0 || PlateChecks == 0))
            throw new Unavailable("no confirmed CE check of equipped armor");
        if (row.Scenario == "armor" && plateDamage <= 0)
        {
            if (highAP > 0) Problem("superior sharp AP but no injury");
            throw new Unavailable("armor contact without confirmed injury");
        }
        if (row.Scenario == "shield")
        {
            if (shieldInputs > 0 && beltChecks != shieldInputs) Problem("active belt path bypassed");
            if (beltChecks == 0) throw new Unavailable("no eligible active belt input");
            if (bypasses > 0 && bypassDamage <= 0 && !(Sedative && NewEffect("Anesthetic"))) throw new Unavailable("no confirmed bypass damage");
            if (absorbedHits + bypasses + empBreaks != beltChecks) throw new Unavailable("unconfirmed belt debit");
            if (empBreaks > 0) return beltChecks == empBreaks ? "belt-emp-break" : "belt-mixed";
            return bypasses == 0 ? "belt-absorbed" : absorbedHits == 0 ? "belt-bypassed" : "belt-mixed";
        }
        if (Jump)
        {
            if (!jumped || landing != aim.Cell || landing == origin)
                throw new Unavailable("jump landing not confirmed");
            if (jetCombat)
            {
                if (jetTools == 0 || jetDamage <= 0) throw new Unavailable("landed without confirmed turbojet tool damage");
                return "jet-tool-landing";
            }
            return "jump-landed";
        }
        if (row.DefName == "KT_TerrorRoar_biocat")
        {
            if (!Targets.OfType<Pawn>().Any(p => p.MentalStateDef?.defName == "Terror" && !priorTerror.Contains(p)))
                throw new Unavailable("no new Terror state");
            return "terror-applied";
        }
        if (row.DefName == "SmokepopMech")
        {
            if (gasPeak <= 0 || blasts.Count == 0) throw new Unavailable("no smoke density increase");
            return "smoke-deployed";
        }
        if (SwordSweep && EquipmentSwing) return JudgeSweep();
        if (EquipmentSwing && (Attempts != 1 || Successes != 1)) Problem("expected exactly one equipment swing");
        if (EquipmentSwing && !settlements.SetEquals(Targets))
            throw new Unavailable("missing per-victim melee settlement");
        if (EquipmentSwing && patched && Action.verbProps.meleeDamageDef?.defName == "UFC_SA_cut" &&
            !areaArmorVictims.SetEquals(Targets))
            throw new Unavailable("no same-tool CE area armor call on every UFC_SA_cut victim");
        if (melee && targetDamage <= 0) throw new Unavailable("no positive melee damage on primary target");
        if (melee && Targets.Count > 1 && damaged.Count < 2)
            throw new Unavailable("no second target damage for area swing");
        if (Sedative)
        {
            if (!NewEffect("Anesthetic")) throw new Unavailable("no anesthesia on struck target");
            if (!Emp) return "anesthetic-applied";
        }
        if (Emp && (melee || target is Pawn pawn && pawn.RaceProps.IsMechanoid))
        {
            if (!empInput && target.Destroyed) throw new Unavailable("primary destroyed before EMP input");
            if (!empInput) throw new Unavailable("no EMP input on primary");
            if (!empStun) throw new Unavailable("primary EMP without confirmed stun");
            return Sedative ? "emp-stun+anesthetic" : "emp-stun";
        }
        if (fireTarget != null)
        {
            if (!fireTarget.Destroyed || !GenRadial.RadialCellsAround(end, 5, true)
                .Any(c => c.GetThingList(map).Any(t => t.def.defName == "Filth_FireFoam")))
                throw new Unavailable("no confirmed extinguish and foam");
            return "extinguished";
        }
        if (AreaTargets && dealt > 0) return "area-target-damage";
        if (targetDamage <= 0)
            throw new Unavailable("no confirmed positive target damage (miss, absorption, non-damaging or deferred)");
        return row.IsLance ? "sweep-damage" : melee ? "melee-damage" : "target-damage";
    }

    private string Level()
    {
        if (dealt > 0) return "damage";
        if (hits > 0) return "contact";
        if (blasts.Count > 0) return "blast";
        if (Flights.Count > 0) return "launch";
        if (flyovers + flyers > 0) return "flyer";
        if (Attempts > 0) return "attempt";
        if (accepted.HasValue) return "cast-check";
        return caster == null ? "none" : "fixture";
    }

    private string Detail()
    {
        var rounds = string.Join(",", projectiles.Select(pair => pair.Key + "*" + pair.Value));
        return $"carrier={carrier} binding={binding} switch={switched} action={Action?.GetType().FullName} " +
            $"tool={Action?.tool?.GetType().FullName} maneuver={Action?.maneuver?.defName} {toolEffects} {bindingEvidence} {laneEvidence} " +
            $"from={actorStart} to={actorEnd} aimCell={Coord(end)} range={distance} target={target?.def?.defName} targetDestroyed={target?.Destroyed} canHit={canHit} loadedAvailable={loadedAvailable} available={available} accepted={accepted} " +
            $"attempts={Attempts} success={Successes} verbTicks={verbTicks} flightTicks={flightTicks} " +
            $"expected={expected?.defName} primary={primaryShots} launches={Flights.Count} rounds={Trim(rounds, 300)} " +
            $"flyovers={flyovers} mountShots={mountShots} flyers={flyers} blasts={blasts.Count} stages={Trim(string.Join(",", Stages), 220)} " +
            $"pendingBlasts={pendingBlasts} railEvents={RailEvents} terminal={Terminals.Count} tactical={TacticalChecks} dryActions={OutOfAmmo} " +
            $"locked={locked} interceptors={interceptors.Count} stopped={stopped} " +
            $"ammo={ammoType} useAmmo={Ammo?.UseAmmo} mag={before}/{after} cost={cost} paid={Paid} payments={Payments} " +
            $"fuel={fuelBefore:0.###}/{fuelAfter:0.###} charges={chargeBefore}/{chargeAfter} coax={coaxBefore}/{coaxAfter} job={job} " +
            $"mental={mentalBefore}/{mentalAfter} " +
            $"hits={hits} victims={hitThings.Count} settlements={settlements.Count}/{Targets.Count} positive={damaged.Count} targetHit={hitThings.Contains(target)} targetDamage={targetDamage:0.###} damage={dealt:0.###} inputs={string.Join(",", inputs)} " +
            $"armorCalls={ArmorCalls} areaArmor={areaArmorCalls}/{areaArmorVictims.Count} firstArmor={FirstArmor} postArmor={FirstPostArmor} plateChecks={PlateChecks} plateRating={PlateRating} " +
            $"deflected={PlateDeflected} reduced={PlateReduced} shield={beltBefore:0.####}/{beltAfter:0.####} " +
            $"beamImpacts={BeamImpacts} beamHits={BeamHits} blocked={Intercepts} effects={Effects} destroyed={kills} " +
            $"sweepSteps={SweepSteps.Count} destroyedAt={DestroyedAt} followUps={FollowUps} fireChecks={FireChecks} fireAfterDestroy={FireAfterDestruction} " +
            $"postFireCalls={PostFireCalls} pawnHit={hitThings.Any(t => t is Pawn)} groundCalls={GroundCalls} attachCalls={AttachCalls} " +
            $"pawnOffAt={PawnOffAt} pawnOffId={removedPawnId} pawnFollowUps={PawnFollowUps} " +
            $"detachedCalls={DetachedCalls} fireStarts={FireStarts} groundFires={groundFires} postFires={postFires} firstFire={firstFire} nullMap={nullMap} " +
            $"{SweepProof()} debits203={debits203} warnings={Warnings} warn={Trim(FirstWarning, 150)} " +
            $"errors={errors} err={Trim(firstError, 6600)}";
    }

}
