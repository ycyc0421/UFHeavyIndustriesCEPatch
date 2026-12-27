using System;
using System.IO;
using System.Linq;
using System.Text;
using CombatExtended;
using RimWorld;
using Verse;

// Built into the temporary probe only. Read the resolved graph after XML patches.
[StaticConstructorOnStartup]
public static class QAResolved
{
    static bool Patched => UFHICheck.Patched;

    static QAResolved()
    {
        LongEventHandler.ExecuteWhenFinished(LoadAudit.Record);
        try
        {
            foreach (var row in Targets())
            {
                try
                {
                    Log.Message($"QA row {row[1]} {row[0]} {Inspect(row)}");
                }
                catch (Exception e)
                {
                    Log.Error($"QA failed {row[1]} {e}");
                }
            }
            Log.Message("QA complete");
        }
        catch (Exception e)
        {
            Log.Error("QA failed " + e);
        }
    }

    public static System.Collections.Generic.IEnumerable<string[]> Targets()
    {
        using var input = new StreamReader(typeof(QAResolved).Assembly.GetManifestResourceStream("targets"));
        string line;
        while ((line = input.ReadLine()) != null)
            yield return line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    static string VerbInfo(VerbProperties verb)
    {
        if (verb?.verbClass == null) throw new InvalidDataException("Missing verb");
        var shot = verb.defaultProjectile;
        var damage = shot?.projectile?.damageDef;
        var ce = shot?.projectile as ProjectilePropertiesCE;
        return $" verb={verb.verbClass} range={verb.range} timing={verb.warmupTime}/{verb.burstShotCount}/{verb.ticksBetweenBurstShots}" +
               $" projectile={shot?.defName}/{shot?.thingClass} damage={damage?.defName}/{damage?.ignoreShields}" +
               $" penetration={ce?.armorPenetrationSharp}/{ce?.armorPenetrationBlunt}";
    }

    static string Inspect(string[] row)
    {
        if (row[0] == "ability")
        {
            var ability = DefDatabase<AbilityDef>.GetNamed(row[1]);
            if (row.Length == 3 && ability.verbProperties.defaultProjectile?.defName != row[2])
                throw new InvalidDataException("Ability projectile");
            return VerbInfo(ability.verbProperties);
        }
        var item = DefDatabase<ThingDef>.GetNamed(row[1]);
        if (item.thingClass == null) throw new InvalidDataException("Missing thingClass");
        if (Patched && row[1] == "KT_ATFieldGenerator"
            && item.thingClass.FullName != "IntegratedDeflectorShields.IntegratedGenerator")
            throw new InvalidDataException("AT generator class");
        var report = new StringBuilder($"class={item.thingClass}");
        if (item.comps != null)
            foreach (var comp in item.comps) report.Append($" comp={comp.GetType()}/{comp.compClass}");
        if (row[1] == "KTShieldGeneratorBullets" || row[1] == "KTShieldGeneratorMortar")
        {
            var field = item.GetCompProperties<CompProperties_ProjectileInterceptor>();
            if (field?.radius != 25 || !(row[1] == "KTShieldGeneratorBullets"
                    ? field.interceptGroundProjectiles : field.interceptAirProjectiles))
                throw new InvalidDataException("Interceptor");
            report.Append($" field={field.radius}/{field.interceptGroundProjectiles}/{field.interceptAirProjectiles}");
        }
        int first = 2;
        if (row[0] == "turret")
        {
            if (row[1] is "KTMACHINEGUN" or "KTEMPMORTAR")
            {
                int feeds = item.comps.Count(c => c.compClass?.FullName == "UFHI.Turrets.CompTurretFeed");
                var mag = item.building.turretGunDef.GetCompProperties<CompProperties_AmmoUser>();
                bool mortar = row[1] == "KTEMPMORTAR";
                if (feeds != (Patched ? 1 : 0) || (mag != null) != Patched ||
                    Patched && (mag.magazineSize != (mortar ? 15 : 400) || mag.reloadTime != 4
                    || mag.ammoSet.ammoTypes.Single().projectile.defName != row[3]))
                    throw new InvalidDataException("Turret feed or magazine");
                report.Append($" feeds={feeds}");
            }
            item = item.building?.turretGunDef;
            if (item?.defName != row[2]) throw new InvalidDataException("Turret gun");
            report.Append($" gun={item.defName}/{item.thingClass}");
            first++;
        }
        if (row[0] == "gear")
        {
            if (item.apparel?.layers == null || item.apparel.layers.Count == 0)
                throw new InvalidDataException("Missing apparel layers");
            foreach (var layer in item.apparel.layers) report.Append($" layer={layer.defName}");
            foreach (var part in item.apparel.bodyPartGroups) report.Append($" part={part.defName}");
            if (item.equippedStatOffsets != null)
                foreach (var offset in item.equippedStatOffsets)
                    report.Append($" offset.{offset.stat.defName}={offset.value}");
            if (Patched)
            {
                var ratings = item.statBases;
                if (row[1] == "KT_HeavyShield")
                {
                    foreach (var (stat, value) in new[] { (StatDefOf.ArmorRating_Sharp, 60),
                        (StatDefOf.ArmorRating_Blunt, 110), (StatDefOf.ArmorRating_Heat, 1) })
                    {
                        if (ratings.Single(s => s.stat == stat).value != value ||
                            item.equippedStatOffsets?.Any(s => s.stat == stat) == true)
                            throw new InvalidDataException("SH-12 rating or duplicate offset " + stat);
                    }
                }
                var expected = row[1] switch
                {
                    "KT_Powerarmor" => (100, 190),
                    "KT_helmet" => (90, 165),
                    "KT_SK_Powerarmor" or "KT_SK_helmet" => (125, 250),
                    "KT_HeavyShield" or "TurbojetBackpack_Armed" => (60, 110),
                    _ => throw new InvalidDataException("Unspecified armor")
                };
                if (ratings.Find(s => s.stat.defName == "ArmorRating_Sharp")?.value != expected.Item1
                    || ratings.Find(s => s.stat.defName == "ArmorRating_Blunt")?.value != expected.Item2)
                    throw new InvalidDataException("Armor ratings");
            }
        }
        if (row[0] == "melee")
        {
            if (item.tools == null || item.tools.Count == 0) throw new InvalidDataException("Missing tools");
            foreach (var tool in item.tools)
            {
                if (Patched && !(tool is ToolCE)) throw new InvalidDataException("Expected ToolCE");
                report.Append($" tool={tool.GetType()}/{tool.power}/{tool.cooldownTime}");
            }
        }
        if (item.statBases != null)
            foreach (var stat in item.statBases)
                report.Append($" {stat.stat.defName}={stat.value}");
        var ammo = item.GetCompProperties<CompProperties_AmmoUser>();
        report.Append($" ammo={ammo?.ammoSet?.defName}/{ammo?.magazineSize}/{ammo?.reloadTime}");
        if (Patched && (row[0] == "weapon" || row[0] == "special") && row[1] != "KT_Analnail")
        {
            if (ammo?.ammoSet?.ammoTypes?.Count != 1 || ammo.magazineSize <= 0 || ammo.reloadTime <= 0
                || ammo.ammoSet.ammoTypes[0].ammo == null
                || ammo.ammoSet.ammoTypes[0].projectile != item.Verbs[0].defaultProjectile)
                throw new InvalidDataException("Magazine link");
        }
        for (int i = first; i < row.Length; i++)
        {
            var shot = item.Verbs[i - first].defaultProjectile;
            if (shot?.defName != row[i] || shot.thingClass == null)
                throw new InvalidDataException("Expected " + row[i]);
            if (Patched && (row[i] is "Proj_120mm" or "Proj_plasmabullet")
                && (item.Verbs[i - first].verbClass != typeof(Verb_LaunchProjectileStatic)
                    || shot.thingClass != typeof(Projectile_Explosive)
                    || shot.projectile.GetType().FullName != "UFHI.Arms.NativeRound"))
                throw new InvalidDataException("Native static verb requires Projectile_Explosive");
        }
        if (item.Verbs != null)
            foreach (var verb in item.Verbs) report.Append(VerbInfo(verb));
        return report.ToString();
    }
}
