using System;
using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using Verse;
using static ToolProbe;

internal static class CombatProbe
{
    static Thing shooter;
    static Thing source;
    static readonly List<Projectile> launches = new();
    static int used;
    static int paid;
    static bool measuring;
    static int depth;
    static readonly List<(Thing armor, float rating)> secondary = new();
    static readonly List<(Thing armor, float rating)> layers = new();
    static CompProjectileInterceptor field;
    static int intercepted;

    internal static void Install()
    {
        var harmony = new Harmony("rimdev.ufhi.qa.combat");
        HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(CombatProbe), name);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "Launch", new[] {
            typeof(Thing), typeof(UnityEngine.Vector3), typeof(LocalTargetInfo), typeof(LocalTargetInfo),
            typeof(ProjectileHitFlags), typeof(bool), typeof(Thing), typeof(ThingDef) }),
            postfix: Hook(nameof(Launched)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CompApparelReloadable), "UsedOnce"),
            postfix: Hook(nameof(Charged)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CompAmmoUser), "Notify_ShotFired"),
            postfix: Hook(nameof(Paid)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ArmorUtilityCE), "TryPenetrateArmor"),
            prefix: Hook(nameof(Layer)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ArmorUtilityCE), "GetAfterArmorDamage"),
            prefix: Hook(nameof(Enter)), postfix: Hook(nameof(Leave)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ProjectileCE), "CheckIntercept"),
            postfix: Hook(nameof(Intercepted)));
    }

    static void Launched(Projectile __instance, Thing launcher, Thing equipment)
    {
        if (shooter == null || launcher != shooter) return;
        launches.Add(__instance);
        Check(equipment == source, "Wrong launch equipment " + equipment);
    }

    static void Charged(CompApparelReloadable __instance)
    {
        if (__instance.parent == source) used++;
    }

    static void Paid(CompAmmoUser __instance)
    {
        if (__instance.parent == source) paid++;
    }

    static void Enter(DamageInfo originalDinfo)
    {
        if (!measuring) return;
        depth++;
        if (depth > 1)
            Check(depth == 2 && originalDinfo.Def == DamageDefOf.Blunt && originalDinfo.Weapon == null,
                "Unexpected nested damage");
    }

    static void Leave()
    {
        if (measuring) depth--;
    }

    static void Layer(DamageDef def, Thing armor, float armorAmount)
    {
        if (!measuring) return;
        Check(depth == 1 || depth == 2 && def == DamageDefOf.Blunt, "Unexpected armor depth");
        (depth == 1 ? layers : secondary).Add((armor, armorAmount));
    }

    static void Intercepted(CompProjectileInterceptor interceptorComp, bool __result)
    {
        if (field != null && interceptorComp == field && __result) intercepted++;
    }

    static float[] Natural(Pawn pawn) => new[] {
        pawn.GetStatValue(StatDefOf.ArmorRating_Sharp, true, 0),
        pawn.GetStatValue(StatDefOf.ArmorRating_Blunt, true, 0),
        pawn.GetStatValue(StatDefOf.ArmorRating_Heat, true, 0)
    };

    static DamageInfo Measure(Pawn pawn, DamageDef def)
    {
        var torso = pawn.RaceProps.body.corePart;
        var hit = new DamageInfo(def, 40f, 300f, 0f, pawn, torso, ThingDef.Named("Bullet_556x45mmNATO_FMJ"));
        layers.Clear();
        secondary.Clear();
        depth = 0;
        measuring = true;
        try
        {
            return ArmorUtilityCE.GetAfterArmorDamage(hit, pawn, torso, out _, out _, out _);
        }
        finally
        {
            measuring = false;
        }
    }

    internal static void HeavyShield(Pawn pawn)
    {
        var before = Natural(pawn);
        var ratings = new[] { (DamageDefOf.Bullet, 60f), (DamageDefOf.Blunt, 110f) };
        var natural = new Dictionary<DamageDef, float>();
        if (UFHICheck.Patched)
        {
            foreach (var (def, _) in ratings)
            {
                Measure(pawn, def);
                Check(layers.Single().armor == null, "Expected bare pawn");
                natural[def] = layers[0].rating;
            }
        }
        var shield = (Apparel)ThingMaker.MakeThing(ThingDef.Named("KT_HeavyShield"));
        shield.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
        pawn.apparel.Wear(shield);
        try
        {
            var worn = Natural(pawn);
            var torso = pawn.RaceProps.body.corePart;
            Check(pawn.apparel.WornApparel.Single() == shield && shield.def.apparel.CoversBodyPart(torso),
                "SH-12 missing torso layer");
            Log.Message($"QA worn KT_HeavyShield before={string.Join("/", before)} worn={string.Join("/", worn)}");
            if (!UFHICheck.Patched) return;
            Check(before.SequenceEqual(worn), "SH-12 armor also applied to pawn");
            foreach (var (def, rating) in ratings)
            {
                var stat = def.armorCategory.armorRatingStat;
                float actual = shield.GetStatValue(stat, true, 0);
                int hp = shield.HitPoints;
                // Partial sharp penetration also causes a distinct recursive blunt hit in CE.
                var output = Measure(pawn, def);
                var apparel = layers.Where(x => x.armor != null).ToList();
                Log.Message($"QA plate {def} stat={actual} layers={apparel.Count} natural={natural[def]} ratings={string.Join("/", layers.Select(x => x.rating))} out={output.Amount} wear={hp - shield.HitPoints}");
                Log.Message($"QA nested {def} count={secondary.Count} ratings={string.Join("/", secondary.Select(x => x.rating))}");
                Check(depth == 0 && (def == DamageDefOf.Bullet
                    ? secondary.Count == 1 && secondary[0] == (shield, 110f)
                    : secondary.Count == 0), "SH-12 secondary blunt layer " + def);
                Check(actual == rating && apparel.Count == 1 && apparel[0] == (shield, rating)
                    && layers.Count == 2 && layers[1].armor == null && layers[1].rating == natural[def]
                    && output.Amount > 0 && output.Amount < 40 && output.Def == def,
                    "SH-12 unexpected CE layers " + def);
            }
        }
        finally
        {
            pawn.apparel.Remove(shield);
            shield.Destroy();
        }
        Check(before.SequenceEqual(Natural(pawn)), "SH-12 residual pawn armor");
        Log.Message("QA plate removed");
    }

    internal static bool Free(Map map, IntVec3 cell) => cell.InBounds(map) && cell.Standable(map)
        && !cell.Fogged(map) && !cell.Roofed(map)
        && cell.GetThingList(map).All(t => t is Filth || (t is Plant && t.def.fillPercent == 0));

    internal static IntVec3 Lane(Map map, Func<IntVec3, bool> extra = null)
    {
        foreach (var cell in map.AllCells)
        {
            if (cell.DistanceToEdge(map) < 20 || !(cell + IntVec3.North * 32).InBounds(map)) continue;
            int i = 0;
            while (i <= 12 && Free(map, cell + IntVec3.North * i)) i++;
            if (i == 13 && (extra == null || extra(cell))) return cell;
        }
        throw new InvalidOperationException("No clear test lane");
    }

    // Count launches, not attempts. Dispose the live payload before any blast
    // can interfere with another test on this map.
    static void Fire(Verb verb, LocalTargetInfo target, Thing equipment, string projectile)
    {
        launches.Clear();
        used = paid = 0;
        shooter = verb.Caster;
        source = equipment;
        try
        {
            Check(verb.EquipmentSource == source && verb.Available() && verb.TryStartCastOn(target),
                "Cannot start " + projectile);
            if (shooter is Pawn && verb.WarmupTime > 0) verb.WarmupComplete();
            var shot = launches.Single();
            Log.Message($"QA launch {shot.def} type={shot.GetType().FullName} id={shot.thingIDNumber} source={source.def} used={used} paid={paid}");
            Check(shot.Spawned && shot.def.defName == projectile && shot.Launcher == shooter
                && shot.GetType() == verb.verbProps.defaultProjectile.thingClass, "Launch identity " + projectile);
        }
        finally
        {
            shooter = source = null;
            verb.Reset();
            foreach (var shot in launches)
                if (shot.Spawned) shot.DeSpawn();
        }
    }

    internal static void Shoulder(Pawn pawn)
    {
        var suit = (Apparel)ThingMaker.MakeThing(ThingDef.Named("KT_Powerarmor"));
        pawn.apparel.Wear(suit);
        var comp = suit.TryGetComp<CompApparelReloadable>();
        Check(comp.MaxCharges == 8 && comp.RemainingCharges == 8 && comp.AllVerbs.Count == 2, "PA-22 charges");
        var verb = comp.AllVerbs[1];
        var def = verb.verbProps.defaultProjectile;
        Check(def.defName == "Proj_plasmabullet" && verb is Verb_LaunchProjectileStatic, "PA-22 second verb");
        if (!UFHICheck.Patched)
        {
            Log.Message($"QA shoulder baseline type={def.thingClass} charges={comp.RemainingCharges} launch=skipped");
            return;
        }
        Check(def.thingClass == typeof(Projectile_Explosive), "Incompatible plasma class");
        pawn.drafter.Drafted = true;
        Fire(verb, pawn.Position + IntVec3.North * 12, suit, def.defName);
        Log.Message($"QA shoulder plasma charges=8/{comp.RemainingCharges} used={used} launches={launches.Count}");
        Check(used == 1 && comp.RemainingCharges == 7 && comp.AllVerbs.All(v => v.EquipmentSource == suit),
            "Shared charge cost");
    }

    internal static Building Powered(Map map, string name, IntVec3 cell)
    {
        var building = (Building)ThingMaker.MakeThing(ThingDef.Named(name));
        building.SetFaction(Faction.OfPlayer);
        GenSpawn.Spawn(building, cell, map);
        try
        {
            // Isolate power supply from the colony. No global grid ticks.
            var power = building.GetComp<CompPowerTrader>();
            power.transNet = new PowerNet(Array.Empty<CompPower>());
            power.PowerOn = true;
            return building;
        }
        catch
        {
            Remove(building);
            throw;
        }
    }

    internal static void Remove(Building building)
    {
        if (building?.Spawned != true) return;
        var power = building.GetComp<CompPowerTrader>();
        if (power != null) power.transNet = null;
        building.DeSpawn();
    }

    internal static void Turret(Map map)
    {
        var start = Lane(map);
        var turret = (Building_TurretGunHasSpeed)Powered(map, "KTMACHINEGUN", start);
        Thing wall = null;
        try
        {
            wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), start + IntVec3.North * 12, map);
            var mag = turret.gun.TryGetComp<CompAmmoUser>();
            var fuel = turret.GetComp<CompRefuelable>();
            if (UFHICheck.Patched)
            {
                Check(mag?.turret == turret && mag.UseAmmo == Controller.settings.EnableAmmoSystem
                    && fuel == null && mag.MagSize == 400, "Turret feed ownership");
                mag.CurMagCount = 2;
            }
            else Check(mag == null && fuel != null, "Baseline turret feed");
            Check(turret.AttackVerb.Caster == turret && turret.Active, "Inactive SRA turret");
            Fire(turret.AttackVerb, wall, turret.gun, "Bullet_KTMACHINEGUN");
            Log.Message($"QA cannon KTMACHINEGUN shots={launches.Count} paid={paid} left={mag?.CurMagCount} useAmmo={mag?.UseAmmo} fuel={fuel?.Fuel}");
            if (mag != null)
            {
                Check(paid == 1 && mag.CurMagCount == 1, "Turret first round");
                mag.CurMagCount = 0;
                Check(!turret.AttackVerb.Available() && mag.CurMagCount == 0 && paid == 1, "Dry turret");
                Log.Message("QA cannon empty blocked");
            }
        }
        finally
        {
            if (wall?.Spawned == true) wall.Destroy();
            Remove(turret);
        }
    }

    internal static ProjectileCE Bullet(Map map, IntVec3 start, Pawn pawn, LocalTargetInfo target)
    {
        var shot = (ProjectileCE)GenSpawn.Spawn(ThingDef.Named("Bullet_556x45mmNATO_FMJ"), start, map);
        shot.intendedTarget = target;
        shot.Launch(pawn, start.ToIntVec2.ToVector2Shifted(), 0f, 0f, 1f);
        return shot;
    }

    internal static void Field(Map map)
    {
        var start = Lane(map, c => Free(map, c + IntVec3.North * 31));
        var pawn = UFHIEquipmentProbe.Spawn(map, start, Faction.OfPlayer);
        Thing shield = null, wall = null;
        ProjectileCE control = null;
        try
        {
            shield = ThingMaker.MakeThing(ThingDef.Named("KTShieldGeneratorBullets"));
            shield.SetFaction(Faction.OfMechanoids);
            GenSpawn.Spawn(shield, start + IntVec3.North * 31, map);
            field = shield.TryGetComp<CompProjectileInterceptor>();
            Check(field.Active, "Inactive UFHI ground field");
            wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), start + IntVec3.North * 12, map);
            int hp = wall.HitPoints;
            intercepted = 0;
            control = Bullet(map, start, pawn, wall);
            for (int i = 0; i < 30 && control.Spawned; i++) control.DoTick();
            Check(intercepted == 1 && control.Destroyed && wall.HitPoints == hp && field.Active, "FMJ control");
            var gun = (ThingWithComps)ThingMaker.MakeThing(ThingDef.Named("KT_Pistol"));
            pawn.equipment.AddEquipment(gun);
            var beam = (Projectile)GenSpawn.Spawn(ThingDef.Named("Bullet_KT_Pistol"), start, map);
            beam.Launch(pawn, wall, wall, ProjectileHitFlags.IntendedTarget, equipment: gun);
            Log.Message($"QA field KTShieldGeneratorBullets fmj=1 total={intercepted} beamLoss={hp - wall.HitPoints} active={field.Active}");
            Check(beam.Destroyed && beam.def.projectile.damageDef.ignoreShields && intercepted == 1
                && wall.HitPoints < hp && field.Active, "Native beam bypass");
        }
        finally
        {
            field = null;
            if (control?.Spawned == true) control.DeSpawn();
            if (shield?.Spawned == true) shield.DeSpawn();
            if (wall?.Spawned == true) wall.Destroy();
            if (pawn.Spawned) pawn.DeSpawn();
        }
    }
}
