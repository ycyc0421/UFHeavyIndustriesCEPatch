using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using SRA;
using TurbojetBackpack;
using Verse;

namespace UFHIWeaponQA;

internal sealed partial class Trial
{
    private ThingComp component;
    private ThingComp defense;
    private readonly List<Projectile_ActiveInterceptor> interceptors = new();
    private bool locked, stopped;
    private int mount = -1, mountShots;
    private ThingComp selectedMount;
    internal readonly HashSet<Thing> payload = new();
    internal bool InPayload;

    private readonly List<Building> hosts = new();
    private readonly List<CompPowerTrader> supplies = new();

    private Building SpawnBuilding(ThingDef def)
    {
        var building = Make(def) as Building ?? throw new Unavailable("unsupported host " + def.defName);
        hosts.Add(building);
        caster = building;
        carrier = def.defName;
        building.SetFaction(Faction.OfPlayer);
        GenSpawn.Spawn(building, origin, map, Rot4.North);
        var power = building.GetComp<CompPowerTrader>();
        if (power != null)
        {
            power.transNet = new PowerNet(Array.Empty<CompPower>());
            power.PowerOn = true;
            supplies.Add(power);
        }
        fuel = building.GetComp<CompRefuelable>();
        if (fuel != null && !fuel.IsFull) fuel.Refuel(fuel.Props.fuelCapacity);
        return building;
    }

    private void PrepareComponent(ThingDef def)
    {
        if (row.Scenario != "basic") throw new Unavailable("component supports basic only");
        Lane(def, null);
        var building = SpawnBuilding(def);
        component = row.Mode switch
        {
            "ground" => building.GetComp<CompLaserADS>(),
            "detonate" when building is Building_Trap => building.GetComp<CompExplosive>(),
            _ when row.Mode.StartsWith("pulse") => building.AllComps.OfType<CompPulseElectrode>()
                .ElementAtOrDefault(Index(row.Mode, "pulse")),
            _ => null
        };
        if (component is CompPulseElectrode)
            foreach (var pulse in building.AllComps.OfType<CompPulseElectrode>()) pulse.isArmed = pulse == component;
        if (component == null) throw new Unavailable("missing requested building component");
        binding = row.Mode + "/" + component.GetType().Name;
        actorStart = Coord(origin);
        fuelBefore = fuel?.Fuel ?? -1;
        phase = "target";
        if (component is CompExplosive)
        {
            // The enemy actually stands on the trap. Let Tick run CheckSpring and the wick.
            end = origin;
            distance = 0;
        }
        TargetsForAction();
        aim = new LocalTargetInfo(target);
    }

    private void CastComponent()
    {
        phase = "component";
        measuring = true;
        if (component is CompLaserADS laser)
        {
            laser.currentMode = ADSMode.AntiGround;
            laser.SetForcedTarget(aim);
        }
        if (component is CompPulseElectrode pulse) pulse.SetForcedTarget(aim);
        accepted = true;
    }

    private void PrepareDefense()
    {
        if (row.Scenario != "basic") throw new Unavailable("interception supports basic only");
        var def = Require<ThingDef>(row.DefName);
        var gun = Require<ThingDef>("KT_WLL");
        Lane(def.building == null ? null : def, gun.Verbs[0]);
        if (def.IsApparel)
        {
            var wearer = PawnAt(origin);
            target = wearer;
            defense = Wear(wearer, def).GetComp<CompInterceptorSystem>();
            if (!wearer.Drafted) throw new Unavailable("interceptor wearer not drafted");
            // The independent top gun can kill the incoming shooter during warmup.
            foreach (var gunComp in wearer.health.hediffSet.hediffs.Select(h => h.TryGetComp<HediffComp_TopTurret>())
                .Where(c => c?.gun?.def.defName == "KT_JETPACK_TURRET_GUN"))
            {
                var toggle = gunComp.CompGetGizmos().OfType<Command_Toggle>().SingleOrDefault();
                if (toggle?.isActive() == true && !toggle.Disabled) toggle.toggleAction();
                if (toggle?.isActive() != false) throw new Unavailable("cannot hold secondary top gun");
                bindingEvidence = "topGunHold=True";
            }
        }
        else
        {
            var tower = SpawnBuilding(def);
            target = tower;
            defense = tower.GetComp<CompLaserADS>();
        }
        if (defense == null) throw new Unavailable("missing defense component");
        Targets.Add(target);
        var shooter = PawnAt(end, enemy: true);
        caster = shooter;
        if (!shooter.HostileTo(target)) throw new Unavailable("incoming shooter not hostile");
        Equip(shooter, gun);
        carrier = def.defName;
        binding = "incoming/KT_WLL/" + defense.GetType().Name;
        Action = shooter.equipment.PrimaryEq.PrimaryVerb;
        if (Action?.Caster != shooter) throw new Unavailable("missing hostile verb");
        expected = Require<ThingDef>("KT_WLL_Bullet");
        observers.Watch(Action, expected);
        PrepareFeed();
        aim = new LocalTargetInfo(target);
        actorStart = Coord(shooter.Position);
    }

    private void CastManual()
    {
        if (caster is not Building_TurretGun turret ||
            !turret.AllComps.Any(c => c.GetType().FullName == "ECT.CompManualAimMode") ||
            !Equals(AccessTools.PropertyGetter(typeof(Building_TurretGun), "CanSetForcedTarget")
                .Invoke(turret, null), true))
            throw new Unavailable("ECT manual targeting unavailable");
        binding = "manual/OrderAttack";
        turret.OrderAttack(aim);
        if (turret.ForcedTarget != aim) throw new Unavailable("manual order rejected");
        accepted = true;
    }

    // Several mounts may shoot identical defs. Only credit descendants of
    // launches made inside this exact component's LaunchProjectileAt call.
    private void BindMount(SRA.FlyOver aircraft)
    {
        if (aircraft.caster != caster || selectedMount != null)
            throw new Unavailable("ambiguous aircraft owner/count");
        selectedMount = aircraft.AllComps.Where(c => c is CompGroundStrafing or CompSectorSurveillance
            or CompShipArtillery).ElementAtOrDefault(mount);
        if (selectedMount == null) throw new Unavailable("missing aircraft mount " + (mount + 1));
        binding += "/" + aircraft.def.defName + "/" + selectedMount.GetType().Name + "#" + (mount + 1);
    }
}
