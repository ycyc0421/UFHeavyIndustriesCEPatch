using System;
using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using RimWorld;
using Verse;

internal static class ToolProbe
{
    internal const string Area = "UFHI.Gear.Verb_MeleeAreaCE";
    internal static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    // Check the actual verbs registered by VerbTracker, including inherited tools.
    internal static void Verify(Thing item, List<Verb> verbs, params (string capacity, float power,
        float cooldown, int sharp, int blunt)[] expected)
    {
        var tools = item.def.tools;
        Check((tools?.Count ?? 0) == expected.Length, "Tool count " + item.def);
        var observations = new List<string>();
        for (int i = 0; i < expected.Length; ++i)
        {
            var tool = tools[i];
            var (capacity, power, cooldown, sharp, blunt) = expected[i];
            var verb = verbs.Single(v => v.tool == tool && v.maneuver?.requiredCapacity?.defName == capacity);
            var ce = tool as ToolCE;
            observations.Add($"{capacity}/{verb.GetType().FullName}/{tool.power}/{tool.cooldownTime}/{ce?.armorPenetrationSharp}/{ce?.armorPenetrationBlunt}");
            Check(tool.power == power && tool.cooldownTime == cooldown, "Tool timing " + item.def);
            if (UFHICheck.Patched)
            {
                Check(ce?.armorPenetrationSharp == sharp && ce.armorPenetrationBlunt == blunt
                    && verb is Verb_MeleeAttackCE && (verb.GetType().FullName == Area) == capacity.StartsWith("KT_Melee_"),
                    "Wrong melee verb or penetration " + item.def + "/" + capacity);
            }
        }
        Log.Message($"QA tools {item.def} count={expected.Length} actual={string.Join(",", observations)}");
    }

    internal static void Run(Pawn holder)
    {
        void Mech(string name, string shape, int sharp, int blunt, params (string, float, float, int, int)[] tools)
        {
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDef.Named(name),
                Faction.OfMechanoids, forceGenerateNewPawn: true));
            var body = pawn.def.GetModExtension<RacePropertiesExtensionCE>()?.bodyShape?.defName;
            float s = pawn.GetStatValue(StatDefOf.ArmorRating_Sharp);
            float b = pawn.GetStatValue(StatDefOf.ArmorRating_Blunt);
            Log.Message($"QA mech {pawn.def} body={body} armor={s}/{b} primary={pawn.equipment?.Primary?.def}");
            Check(pawn.def.defName == name && (!UFHICheck.Patched || (body == shape && s == sharp && b == blunt)),
                "Mech armor or shape " + name);
            Verify(pawn, pawn.verbTracker.AllVerbs, tools);
            ShieldProbe.Barrier(pawn, name);
        }

        void Gun(string name, string projectile, params (string, float, float, int, int)[] tools)
        {
            var gun = (ThingWithComps)ThingMaker.MakeThing(ThingDef.Named(name));
            holder.equipment.AddEquipment(gun);
            var eq = holder.equipment.PrimaryEq;
            var primary = eq.PrimaryVerb;
            Check(holder.equipment.Primary == gun && primary.CasterPawn == holder &&
                primary.verbProps.defaultProjectile?.defName == projectile && primary.tool == null,
                "Lost ranged primary " + name);
            Verify(gun, eq.AllVerbs, tools);
            Log.Message($"QA mixed {name} primary={primary.GetType()} shot={primary.verbProps.defaultProjectile}");
            holder.equipment.DestroyAllEquipment();
        }

        var bite = ("Bite", 70f, 1.3f, 62, 36);
        var ram = ("Blunt", 35f, 1f, 0, 48);
        Mech("KT_GALO", "Quadruped", 60, 110, bite, ram);
        Mech("KT_Drone_GALO", "Quadruped", 60, 110, bite, ram);
        Mech("KT_Drone_Ghost", "Plane", 60, 110, bite, ram, ("Blunt", 25, 1, 0, 36));
        Mech("KT_BIO_CATGIRL_fabricor", "Humanoid", 125, 250);
        Mech("KT_BIO_CATGIRL_logistics", "Humanoid", 125, 250);
        Mech("KT_AG_TANK", "Vehicle", 250, 500, ("Blunt", 300, 6, 0, 390));
        Mech("KT_Main_battlewalker", "QuadrupedLow", 250, 500, ("Blunt", 500, 2, 0, 580));

        foreach (var suffix in new[] { "AG_TANK_Turret", "AG_TANK_Turret_AAGUN", "AG_TANK_Turret_Rocket",
            "Main_battlewalker_main_gun", "Battle_walker_main_autogun", "Battle_walker_main_gatling_gun" })
            Gun("KT_" + suffix.Replace("_Turret_", "_turret_"), "KT_Bullet_" + suffix, ("Blunt", 64, 2, 0, 110));
        Gun("KT_Drone_Ghost_gun", "KT_Bullet_Drone_Ghost", ("Blunt", 25, 1.5f, 0, 45));
        Gun("KT_BIO_CATGIRL_Machinegun", "KT_Bullet_BIO_CATGIRL_Machinegun", ("KT_Melee_AOE", 50, 1.2f, 95, 38));
        foreach (var suffix in new[] { "Grenadelauncher", "Railgun" })
            Gun("KT_BIO_CATGIRL_" + suffix, "KT_Bullet_BIO_CATGIRL_" + suffix,
                ("Blunt", 12, 1.5f, 0, 12), ("Blunt", 12, 1.2f, 0, 12));
        Gun("KT_SPEAR", "Bullet_KT_SPEAR", ("KT_Melee_AOE_II", 150, 1.2f, 125, 80),
            ("KT_Melee_AOE", 120, 0.8f, 125, 72));
        Gun("KTLaserArraygun", "Bullet_KTLaserArraygun", ("Cut", 35, 0.7f, 72, 26));
        Gun("KT_101Rifle", "KT_Bullet_101Rifle", ("Cut", 25, 1.2f, 42, 18));
    }
}
