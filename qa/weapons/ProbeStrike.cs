using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using SRA;
using Verse;

namespace UFHIWeaponQA;

internal sealed partial class Observers
{
    internal void WatchOrders(bool interMap)
    {
        if (interMap)
        {
            Observe(AccessTools.DeclaredMethod(typeof(WorldObject_GlobalAttackDevice), "Arrived"), nameof(Arrival));
            Observe(AccessTools.DeclaredMethod(typeof(Verb_ShootWithOffset), "TryCastRemoteArtilleryFakeShot"),
                nameof(LocalVisual), nameof(VisualEnd));
        }
        else
            Observe(AccessTools.DeclaredMethod("UFHICHEOrbitalSupportLibrary.Skyfaller_OrbitalShell:Impact"), nameof(Impact));
    }

    private static void LocalVisual(Verb __instance, ThingDef __0)
    {
        if (Current?.Action == __instance) Current.localVisual = __0;
    }

    private static void VisualEnd(Verb __instance)
    {
        if (Current?.Action == __instance) Current.localVisual = null;
    }

    private static void Arrival(WorldObject_GlobalAttackDevice __instance) => Current?.Arrived(__instance);
}

internal sealed partial class Trial
{
    private const string Orbital = "UFHICHEOrbitalSupportLibrary.";
    private object source, strike, state, warhead, salvo, scheduler;
    private int requested, cooldown, localShots, arrivals, orbitalShells, lockCount, orderTick;
    private int firstLaunch = -1;
    private Thing beam, reentry;
    private ThingDef arrivalDef;
    internal ThingDef localVisual;
    private Comp_HNGT_GlobalBallisticAttack dispatch;
    private bool worldChanged;

    private static object Read(object obj, string name)
    {
        if (obj == null) throw new Unavailable("missing owner for " + name);
        var type = obj.GetType();
        var field = AccessTools.Field(type, name);
        if (field != null) return field.GetValue(obj);
        var property = AccessTools.Property(type, name) ?? throw new Unavailable(type.Name + "." + name);
        return property.GetValue(obj);
    }

    private static void Set(object obj, string name, object value)
    {
        var field = AccessTools.Field(obj.GetType(), name) ?? throw new Unavailable("missing field " + name);
        field.SetValue(obj, value);
    }

    private static object Call(object obj, string name, params object[] args)
    {
        var type = obj is string cls ? AccessTools.TypeByName(cls) : obj.GetType();
        var method = type == null ? null : AccessTools.Method(type, name);
        if (method == null) throw new Unavailable("missing entry " + name);
        return method.Invoke(obj is string ? null : obj, args);
    }

    private static IEnumerable<object> Items(object obj, string name) =>
        ((IEnumerable)Read(obj, name)).Cast<object>();

    private static void Research(ResearchProjectDef project)
    {
        if (!project.IsFinished) Find.ResearchManager.FinishProject(project, false, null, false);
        if (!project.IsFinished) throw new Unavailable("research " + project.defName);
    }

    private void PrepareStrike()
    {
        if (row.Pack != "ufhi") throw new Unavailable("unknown strike source");
        end = map.Center;
        origin = end - IntVec3.North * 80;
        actorStart = Coord(origin);
        carrier = row.DefName;
        binding = row.Family + "/" + row.Mode;
        if (row.Family == "globalBallistic")
        {
            if (remote == null || remote == map || remote.Tile == map.Tile ||
                !Find.Maps.Contains(remote) || remote.IsPocketMap || Find.Maps.Count != 3)
                throw new Unavailable("isolated second arena required");
            origin = map.Center;
            actorStart = Coord(origin);
            end = remote.Center;
            var turret = SpawnBuilding(Require<ThingDef>(row.DefName)) as Building_TurretGunHasSpeed
                ?? throw new Unavailable("SRA remote gun missing");
            Action = turret.AttackVerb;
            dispatch = turret.GetComp<Comp_HNGT_GlobalBallisticAttack>() ?? throw new Unavailable("no global fire control");
            (requested, string projectile) = row.DefName switch
            {
                "KT_510MMCannon" => (3, "Bullet_KT_510MMCannon_II"),
                "KT_Massdriver" => (1, "Bullet_KT_Massdriver_II"),
                "Turret_TripletTurbolasers" => (18, "Bullet_TripletTurbolasers_II"),
                _ => throw new Unavailable("unknown inter-map weapon")
            };
            expected = Require<ThingDef>(projectile);
            fuelBefore = fuel?.Fuel ?? -1;
            target = Wall(end, remote);
            Scatter(remote, end, 24, 4);
            observers.WatchOrders(true);
            return;
        }
        if (row.Family == "orbitalBeam")
        {
            var host = SpawnBuilding(Require<ThingDef>(row.DefName));
            source = host.AllComps.SingleOrDefault(c => c.GetType().FullName == "FreeElectronOrbitalLaser.Comp_FreeElectronOrbitalLaser")
                ?? throw new Unavailable("missing beam controller");
            Research(Require<ResearchProjectDef>("KT_Orbital_bombardment_tech"));
            target = Wall(end);
            Scatter(map, end, 15, 3);
            return;
        }
        if (row.Family != "orbital" || !ModsConfig.OdysseyActive)
            throw new Unavailable("requires Odyssey orbital support", "SKIP");
        if (row.Owner == "KT_OrbitalSupport")
        {
            var pawn = PawnAt(origin);
            caster = pawn;
            pawn.health.AddHediff(Require<HediffDef>(row.Owner), pawn.health.hediffSet.GetBrain());
            source = pawn.abilities?.GetAbility(Require<AbilityDef>(row.DefName), true);
        }
        else
        {
            var host = SpawnBuilding(Require<ThingDef>(row.DefName));
            source = host.AllComps.Where(c => c.GetType().FullName == Orbital + "CompOrbitalSupport")
                .SingleOrDefault(c => Items(c, "Strikes").OfType<Def>().Any(d => d.defName == row.Mode));
        }
        if (source == null || Read(source, "SourceThing") != caster) throw new Unavailable("missing granted strike");
        strike = Items(source, "Strikes").OfType<Def>().SingleOrDefault(d => d.defName == row.Mode)
            ?? throw new Unavailable("unknown order");
        if ((bool)Read(strike, "IsWorld") != destructive) throw new Unavailable("world order guard");
        foreach (var project in Items(strike, "researchPrerequisites").Cast<ResearchProjectDef>()) Research(project);
        state = Read(source, "State");
        Set(state, "selectedStrike", strike);
        warhead = Read(Call(state, "Selection", strike), "warhead");
        if (destructive) return;
        scheduler = map.components.SingleOrDefault(c => c.GetType().FullName == Orbital + "MapComponent_OrbitalStrikes")
            ?? throw new Unavailable("missing strike scheduler");
        requested = (int)Read(strike, "shellCount");
        expected = (ThingDef)Read(warhead, "projectileDef");
        if (row.Mode.Contains("Precision") || row.Mode.Contains("Psychickiller"))
        {
            foreach (var cell in GenRadial.RadialCellsAround(end, 8, true).Where(c => c == end ||
                c.DistanceTo(end) >= 5).Take(Math.Max(8, requested)))
            {
                var pawn = PawnAt(cell, enemy: true);
                Targets.Add(pawn);
                target ??= pawn;
            }
        }
        else
        {
            target = Wall(end);
            Scatter(map, end, 24, 4);
        }
        observers.WatchOrders(false);
    }

    private void OrderStrike()
    {
        phase = "order";
        measuring = true;
        orderTick = Find.TickManager.TicksGame;
        if (dispatch != null)
        {
            accepted = dispatch.TryStartRemoteFire(remote, end, out string rejection);
            if (accepted != true) throw new Unavailable("remote refused " + rejection);
            return;
        }
        if (row.Family == "orbitalBeam")
        {
            BeamOrder();
            return;
        }
        string Rejection() => (string)Call(Orbital + "OrbitalAvailability", "CallReason", source, strike, warhead);
        if (Rejection() is string reject) throw new Unavailable("orbital refused " + reject);
        if (destructive) WorldOrder();
        else accepted = (bool)Call(Orbital + "OrbitalTargeting", "TryOrder", source, strike, warhead, map, end);
        if (accepted != true) throw new Unavailable("strike rejected");
        cooldown = (int)Call(state, "CooldownLeft", strike);
        if (cooldown <= 0 || cooldown != (int)Read(strike, "cooldownTicks") || Rejection() == null)
            Problem("orbital cooldown missing or repeat allowed");
        if (destructive) return;
        salvo = Items(scheduler, "salvos").SingleOrDefault(s => Read(s, "caller") == caster &&
            Read(s, "strike") == strike && Read(s, "warhead") == warhead);
        if (salvo == null) throw new Unavailable("no matching live salvo");
        if (row.Mode.Contains("Precision"))
        {
            var locks = Items(salvo, "targets").Cast<Thing>().ToList();
            lockCount = locks.Count;
            if (lockCount != requested || !locks.All(Targets.Contains)) throw new Unavailable("incomplete precision lock");
        }
    }

    internal void Arrived(WorldObject_GlobalAttackDevice device)
    {
        if (remote == null || device.instigator != caster) return;
        arrivals++;
        arrivalDef = device.payloadThingDef;
        if (device.destinationMapId != remote.uniqueID || device.destinationTile != remote.Tile ||
            device.startTile != map.Tile || device.destinationCell != end) Problem("wrong inter-map destination");
    }

    private void StrikeSpawn(Thing thing, Map location)
    {
        if (thing is HighOrbitAttack && location == remote && remote != null)
        {
            if (reentry != null || thing.def != arrivalDef || thing.Position != end) Problem("unexpected reentry");
            reentry = thing;
        }
        else if (thing.GetType().FullName == Orbital + "Skyfaller_OrbitalShell")
        {
            if (Read(thing, "caller") != caster || Read(thing, "strike") != strike || Read(thing, "warhead") != warhead)
                Problem("wrong orbital shell ownership");
            orbitalShells++;
            if (firstLaunch < 0) firstLaunch = Find.TickManager.TicksGame - orderTick;
        }
        else if (thing.def.defName == "FreeElectronOrbitalLaserBeam") beam = thing;
        else return;
        moving.Add(thing);
        payload.Add(thing);
    }

    private bool StrikePending() => dispatch != null ? arrivals == 0 :
        scheduler != null && (bool)Read(scheduler, "HasActiveStrikes");

    private void ObserveStrike()
    {
        if (salvo != null && (bool)Read(salvo, "stopped")) throw new InvalidOperationException("strike worker stopped");
    }

    private string JudgeSpecial()
    {
        if (row.Mode == "reflect") return JudgeReturn();
        if (accepted != true) throw new Unavailable("no order");
        if (destructive)
        {
            if (!worldChanged) Problem("accepted world strike without verified removal and terrain change");
            return "world-object-biome";
        }
        CheckChains();
        if (remote != null)
        {
            special = $"local={localShots} arrivals={arrivals} reentry={reentry?.def.defName} requested={requested}";
            if (localShots != requested || arrivals != 1 || reentry is not HighOrbitAttack attack ||
                attack.instigator != caster || Flights.Count(t => t.def == expected) != requested)
                Problem("inter-map launch, transfer or payload count");
            if (patched && fuelBefore >= 0 && Math.Abs(fuelBefore - fuelAfter - requested) > 0.01f)
                Problem("inter-map fuel cost");
        }
        else if (beam != null)
        {
            bool lava = GenRadial.RadialCellsAround(end, 20, true).Any(c => c.GetTerrain(map) == TerrainDefOf.LavaShallow);
            special = $"lava={lava} cooldown={cooldown} beamDamage={beamDamage}";
            if (!lava || beamDamage <= 0) throw new Unavailable("missing beam damage or lava");
        }
        else
        {
            int fired = (int)Read(salvo, "shotsFired");
            special = $"requested={requested} fired={fired} shells={orbitalShells} locks={lockCount} firstLaunch={firstLaunch} cooldown={cooldown}";
            if (fired != requested || (expected != null ? Flights.Count(t => t.def == expected) :
                orbitalShells) != requested || skyImpacts != orbitalShells) Problem("orbital delivery count");
            if (lockCount > 0 && (firstLaunch < (int)Read(strike, "lockOnTicks") ||
                !(bool)Read(salvo, "lockCompletePlayed"))) Problem("precision lock incomplete");
            if (row.Mode.EndsWith("_gas"))
            {
                if (gasPeak == 0) throw new Unavailable("no tox gas density increase");
                return "orbital-gas";
            }
            if (Sedative || row.Mode.Contains("Psychickiller"))
            {
                string effect = Sedative ? "Anesthetic" : "KT_PsychicKiller";
                if (!NewEffect(effect)) throw new Unavailable("missing struck pawn effect " + effect);
                return "orbital-" + effect;
            }
        }
        if (dealt <= 0) throw new Unavailable("no positive designated strike target damage");
        return remote != null ? "inter-map-damage" : beam != null ? "beam-lava-damage" : "orbital-damage";
    }
}
