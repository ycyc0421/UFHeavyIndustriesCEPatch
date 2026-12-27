using System;
using System.Linq;
using CombatExtended;
using RimWorld;
using Verse;

// Keep the test pawns away from existing map objects.
public sealed class UFHIEquipmentProbe : MapComponent
{
    static bool started;
    static bool finished;
    public UFHIEquipmentProbe(Map map) : base(map) { }

    internal static Pawn Spawn(Map map, IntVec3 cell, Faction faction)
    {
        var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, faction,
            forceGenerateNewPawn: true, mustBeCapableOfViolence: true, fixedGender: Gender.Male));
        pawn.equipment.DestroyAllEquipment();
        pawn.apparel.DestroyAll();
        GenSpawn.Spawn(pawn, cell, map);
        return pawn;
    }

    public override void MapComponentUpdate()
    {
        if (finished || map != Find.CurrentMap || !GenCommandLine.CommandLineArgPassed("quicktest"))
            return;
        // Let the existing tool component finish its first update before the late fixtures.
        if (started)
        {
            finished = true;
            RunCase("walkers", () => ArmsProbe.Walkers(map));
            RunCase("overload", () => WithPawn(PayloadProbe.Run, true));
            RunCase("tactical", () => WithPawn(ArmsProbe.Tactical, true));
            RunCase("domeHooks", DomeProbe.Install);
            RunCase("defense", () => DomeProbe.Defense(map));
            RunCase("airAT", () => DomeProbe.Airburst(map, true));
            RunCase("airSplit", () => DomeProbe.Airburst(map, false));
            RunCase("ground", () => DomeProbe.Ground(map));
            RunCase("settings", () => WithPawn(ArmsProbe.Scale, true));
            RunCase("walkerField", () => WalkerFieldProbe.Run(map));
            Log.Message("QA cases complete");
            return;
        }
        started = true;
        RunCase("equipment", () => WithPawn(Equipment));
        RunCase("tools", () => WithPawn(ToolProbe.Run));
        RunCase("personal", () => WithPawn(ShieldProbe.Run));
        RunCase("melee", () => WithPawn(GearProbe.Run));
        RunCase("observers", CombatProbe.Install);
        RunCase("heavy", () => WithPawn(CombatProbe.HeavyShield));
        RunCase("shoulder", () => WithPawn(CombatProbe.Shoulder, true));
        RunCase("turret", () => CombatProbe.Turret(map));
        RunCase("field", () => CombatProbe.Field(map));
        RunCase("split", () => DeflectorProbe.Run(map));
    }

    static void RunCase(string name, Action run)
    {
        Log.Message("QA case start " + name);
        try
        {
            run();
            Log.Message("QA case ok " + name);
        }
        catch (Exception error)
        {
            Log.Error("QA failed " + name + " " + error);
        }
    }

    void WithPawn(Action<Pawn> run, bool lane = false)
    {
        var cell = lane ? CombatProbe.Lane(map) : map.AllCells.First(c => c.DistanceToEdge(map) > 15 &&
            CellRect.CenteredOn(c, 2).All(p => p.Standable(map) && !p.Fogged(map)
                && p.GetThingList(map).Count == 0));
        Pawn pawn = null;
        try
        {
            pawn = Spawn(map, cell, Faction.OfPlayer);
            run(pawn);
        }
        finally
        {
            if (pawn?.Spawned == true) pawn.DeSpawn();
        }
    }

    static void Equipment(Pawn pawn)
    {
        foreach (var row in QAResolved.Targets())
        {
            if (row[0] == "gear")
            {
                var gear = (Apparel)ThingMaker.MakeThing(ThingDef.Named(row[1]));
                pawn.apparel.Wear(gear);
                if (!pawn.apparel.WornApparel.Contains(gear))
                    throw new InvalidOperationException("Wear " + row[1]);
                pawn.apparel.Remove(gear);
                if (pawn.apparel.WornApparel.Contains(gear))
                    throw new InvalidOperationException("Remove " + row[1]);
                gear.Destroy();
            }
            else if (row[0] == "special" || row[0] == "turret")
            {
                var gun = ThingDef.Named(row[1]);
                if (row[0] == "turret") gun = gun.building.turretGunDef;
                var weapon = (ThingWithComps)ThingMaker.MakeThing(gun);
                if (row[0] == "special") pawn.equipment.AddEquipment(weapon);
                var verb = weapon.TryGetComp<CompEquippable>()?.PrimaryVerb;
                if (verb == null || verb.GetType() != gun.Verbs[0].verbClass)
                    throw new InvalidOperationException("Primary verb " + row[1]);
                if (row[1] is "KTMACHINEGUN" or "KTEMPMORTAR")
                {
                    var mag = weapon.TryGetComp<CompAmmoUser>();
                    var building = ThingDef.Named(row[1]);
                    int feeds = building.comps.Count(c => c.compClass.FullName == "UFHI.Turrets.CompTurretFeed");
                    bool mortar = row[1] == "KTEMPMORTAR";
                    Log.Message($"QA turret {building} feeds={feeds} capacity={mag?.MagSize} useAmmo={mag?.UseAmmo}");
                    if (UFHICheck.Patched)
                    {
                        var link = mag.CurAmmoSet.ammoTypes.Single();
                        ToolProbe.Check(feeds == 1 && weapon.AllComps.OfType<CompAmmoUser>().Count() == 1
                            && mag.MagSize == (mortar ? 15 : 400) && mag.Props.reloadTime == 4
                            && link.ammo.defName == (mortar ? "Shell_EMP" : "Ammo_50BMG_FMJ")
                            && link.projectile == verb.verbProps.defaultProjectile, "Turret feed " + building);
                    }
                    else ToolProbe.Check(feeds == 0 && mag == null, "Unexpected baseline feed " + building);
                }
                if (row[0] == "special") pawn.equipment.DestroyAllEquipment();
                else weapon.Destroy();
            }
            else continue;
            Log.Message("QA equipment " + row[1]);
        }
        Log.Message("QA equipment complete");
    }
}
