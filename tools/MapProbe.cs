using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using Verse;
using JobDriver_Reload = CombatExtended.JobDriver_Reload;

// Compiled only into the disposable QA probe. Observe calls without
// changing their arguments, return values, damage, targeting or effect creation.
public sealed class UFHIMapProbe : MapComponent
{
    private static bool started;
    private static ThingDef beam;
    private static EffecterDef effect;
    private static Thing target;
    private static string trace;
    private static IntVec3 destination;
    private static float dealt;
    private static CompProjectileInterceptor field;
    private static int intercepted;
    private static DamageInfo hit;
    private static int armorCalls;
    private static int emptyActions;
    private static int emptyMessages;
    private static int dangerPoints;
    private static CompAmmoUser magazine;
    private static readonly List<int> counts = new();
    private Pawn shooter;
    private IntVec3 end;

    public UFHIMapProbe(Map map) : base(map) { }

    public override void MapComponentUpdate()
    {
        if (started || map != Find.CurrentMap || !GenCommandLine.CommandLineArgPassed("quicktest"))
            return;
        started = true;
        try
        {
            Log.Message("UFHI map start");
            Run();
            Log.Message("UFHI map complete");
        }
        catch (Exception e)
        {
            Log.Error("UFHI probe error " + e);
        }
    }

    private static void Observe()
    {
        var harmony = new Harmony("rimdev.ufhi.test.map");
        HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(UFHIMapProbe), name);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Beam), "Launch"), prefix: Hook(nameof(Launch)));
        harmony.Patch(AccessTools.Method(typeof(Projectile), "ImpactSomething"), prefix: Hook(nameof(Resolve)));
        harmony.Patch(AccessTools.DeclaredMethod(beam.thingClass, "Impact"), prefix: Hook(nameof(Impact)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Bullet), "Impact"), postfix: Hook(nameof(BaseImpact)));
        harmony.Patch(AccessTools.Method(typeof(Effecter), "Trigger"), postfix: Hook(nameof(Trigger)));
        harmony.Patch(AccessTools.Method(typeof(Thing), "TakeDamage"), postfix: Hook(nameof(Damage)));
        harmony.Patch(AccessTools.Method(typeof(ProjectileCE), "CheckIntercept"), postfix: Hook(nameof(Intercept)));
        harmony.Patch(AccessTools.Method(typeof(CompAmmoUser), "Notify_ShotFired"), postfix: Hook(nameof(Consumed)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CompAmmoUser), "DoOutOfAmmoAction"), prefix: Hook(nameof(OutOfAmmo)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(MoteMakerCE), "ThrowText", new[] {
            typeof(UnityEngine.Vector3), typeof(Map), typeof(string), typeof(float) }), prefix: Hook(nameof(Message)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(DangerTracker), "Notify_BulletAt"), prefix: Hook(nameof(Danger)));
        harmony.Patch(AccessTools.Method(typeof(ArmorUtilityCE), "GetAfterArmorDamage"), postfix: Hook(nameof(Armor)));
        FamilyProbe.Observe(harmony);
    }

    private static void Armor(DamageInfo originalDinfo, Pawn pawn, BodyPartRecord hitPart, DamageInfo __result)
    {
        if (pawn != target || originalDinfo.Def != beam.projectile.damageDef) return;
        armorCalls++;
        Log.Message($"UFHI map {beam} CE body part={hitPart?.def} in={originalDinfo.Amount}/{originalDinfo.ArmorPenetrationInt} out={__result.Def}/{__result.Amount}");
    }

    private static void Consumed(CompAmmoUser __instance)
    {
        if (__instance == magazine) counts.Add(__instance.CurMagCount);
    }

    private static void OutOfAmmo(CompAmmoUser __instance)
    {
        if (__instance == magazine) emptyActions++;
    }

    private static void Danger() => dangerPoints++;

    private static void Message(string text)
    {
        if (text == "CE_OutOfAmmo".Translate() + "!") emptyMessages++;
    }

    private static void CheckFeedback(bool dry)
    {
        bool shouldNotify = dry && magazine.ShouldThrowMote && !DebugSettings.godMode &&
            !magazine.parent.def.weaponTags.Contains("NoSwitch");
        if (emptyActions != (dry ? 1 : 0) || emptyMessages != (shouldNotify ? 1 : 0))
            throw new InvalidOperationException($"Unexpected dry={dry} actions={emptyActions} messages={emptyMessages}");
    }

    // L launch, I ImpactSomething, H target or M miss, D damage, B Bullet.Impact returned, E effect triggered.
    private static void Launch(Beam __instance, LocalTargetInfo usedTarget)
    {
        if (__instance.def != beam) return;
        destination = usedTarget.Cell;
        trace += "L";
    }

    private static void Resolve(Projectile __instance)
    {
        if (__instance.def == beam) trace += "I";
    }

    private static void Impact(Beam __instance, Thing hitThing, bool blockedByShield)
    {
        if (__instance.def != beam) return;
        if (blockedByShield) trace += "S";
        else if (hitThing == null) trace += "M";
        else trace += hitThing == target ? "H" : "X";
    }

    private static void BaseImpact(Bullet __instance)
    {
        if (__instance.def == beam) trace += "B";
    }

    private static void Damage(Thing __instance, DamageInfo dinfo, DamageWorker.DamageResult __result)
    {
        if (__instance != target || dinfo.Def != beam.projectile.damageDef) return;
        trace += "D";
        hit = dinfo;
        dealt += __result.totalDamageDealt;
    }

    private static void Trigger(Effecter __instance, TargetInfo A)
    {
        if (__instance.def == effect) trace += A.Cell == destination ? "E" : "wrong-cell";
    }

    private static void Intercept(CompProjectileInterceptor interceptorComp, bool __result)
    {
        if (__result && interceptorComp == field) intercepted++;
    }

    private IntVec3 FindLane()
    {
        foreach (IntVec3 start in map.AllCells)
        {
            if (start.DistanceToEdge(map) < 20) continue;
            int i = 0;
            for (; i <= 12; i++)
            {
                var cell = start + IntVec3.North * i;
                if (cell.Fogged(map) || !cell.Standable(map) || cell.GetThingList(map).Count != 0)
                    break;
            }
            if (i == 13) return start;
        }
        throw new InvalidOperationException("No clear firing lane");
    }

    private Pawn SpawnPawn(IntVec3 cell)
    {
        var pawn = PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer);
        pawn.equipment.DestroyAllEquipment();
        pawn.apparel.DestroyAll();
        GenSpawn.Spawn(pawn, cell, map);
        return pawn;
    }

    private int CountBeams() => shooter.Position.GetThingList(map)
        .FindAll(t => t.def == beam.projectile.beamMoteDef).Count;

    private void Fire(string scenario, bool miss = false)
    {
        dangerPoints = 0;
        int overlays = CountBeams();
        int hp = target.HitPoints;
        trace = "";
        dealt = 0;
        var shot = (Projectile)GenSpawn.Spawn(beam, shooter.Position, map);
        LocalTargetInfo used = miss ? new LocalTargetInfo(end + IntVec3.South) : new LocalTargetInfo(target);
        shot.Launch(shooter, used, target, miss ? ProjectileHitFlags.None : ProjectileHitFlags.IntendedTarget,
            equipment: shooter.equipment.Primary);
        int created = CountBeams() - overlays;
        bool damaged = target is Pawn ? dealt > 0 : target.HitPoints < hp;
        Log.Message($"UFHI map {beam} {scenario} {trace} overlays={created} destroyed={shot.Destroyed} dealt={dealt} damaged={damaged}");
        if (created != 1 || !shot.Destroyed || trace != (miss ? "LIMBE" : "LIHDBE") || damaged == miss)
            throw new InvalidOperationException($"Unexpected native {beam} {scenario}");
        if (dangerPoints != (UFHICheck.Patched ? 1 : 0))
            throw new InvalidOperationException($"Unexpected {beam} {scenario} danger count {dangerPoints}");
        if (!miss) VerifyHit(shooter.equipment.Primary);
    }

    private void VerifyHit(ThingWithComps weapon)
    {
        Log.Message($"UFHI map {beam} entry damage={hit.Amount} ap={hit.ArmorPenetrationInt} weapon={hit.Weapon}");
        if (hit.Weapon != weapon.def || hit.Amount != beam.projectile.GetDamageAmount(weapon)
            || hit.ArmorPenetrationInt != beam.projectile.GetArmorPenetration(weapon))
            throw new InvalidOperationException("Incorrect native damage entry");
    }

    private void Run()
    {
        beam = DefDatabase<ThingDef>.GetNamed("Bullet_KT_Pistol");
        Observe();
        var start = FindLane();
        end = start + IntVec3.North * 12;
        shooter = SpawnPawn(start);
        foreach (string id in new[] { "Pistol", "SMG", "HSMG", "AR" })
        {
            var gun = DefDatabase<ThingDef>.GetNamed("KT_" + id);
            Equip(gun);
            beam = gun.Verbs[0].defaultProjectile;
            effect = DefDatabase<EffecterDef>.GetNamed(id == "HSMG" ? "KT_Laserhit_large" : "KT_Laserhit");
            target = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), end, map);
            Fire("hit");
            if (UFHICheck.Patched) CheckArmor();
            Fire("miss", true);
            CheckField(start);
            CheckRange();
            if (UFHICheck.Patched) CheckReload();
            CheckBurst(gun.Verbs[0].burstShotCount);
            if (UFHICheck.Patched)
            {
                magazine.CurMagCount = 2;
                CheckBurst(2);
                CheckEmpty();
                Log.Message($"UFHI map {gun} magazine OK useAmmo={magazine.UseAmmo}");
            }
            target.Destroy();
            CheckBelt();
            Log.Message($"UFHI map {beam} area=bypass belt=bypass");
        }
        foreach (string name in new[] { "Gun_KTPLASMAAC", "Gun_KTPLASMACANNON", "KT_BIO_CATGIRL_Grenadelauncher",
            "Gun_KTRAILAUTOGUN", "Gun_KTRAILGUN", "KT_BIO_CATGIRL_Railgun", "Gun_KTMEGARAILCANNON",
            "Gun_ElectromagneticCannon" })
        {
            target = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), end, map);
            FamilyProbe.DirectedShot(shooter, target, ThingDef.Named(name));
            if (!target.Destroyed) target.Destroy();
        }
        foreach (string name in new[] { "KT_Plasma_Pistol", "KT_Plasmagun", "KT_Splitter_Gun",
            "KT_HPLASMA", "KT_HPLASMA_Grenade", "KT_SealRailgun" })
        {
            Equip(ThingDef.Named(name));
            target = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), end, map);
            if (UFHICheck.Patched) CheckReload();
            FamilyProbe.FirstShot(shooter, target, magazine);
            if (!target.Destroyed) target.Destroy();
        }
        if (UFHICheck.Patched) FamilyProbe.CheckArmor(() => SpawnPawn(end));
    }

    private void Equip(ThingDef gun)
    {
        shooter.equipment.DestroyAllEquipment();
        shooter.inventory.innerContainer.ClearAndDestroyContents();
        var weapon = (ThingWithComps)ThingMaker.MakeThing(gun);
        weapon.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
        shooter.equipment.AddEquipment(weapon);
        shooter.TryGetComp<CompInventory>().UpdateInventory();
        magazine = weapon.TryGetComp<CompAmmoUser>();
        if ((magazine != null) != UFHICheck.Patched)
            throw new InvalidOperationException($"Wrong magazine for {gun}");
    }

    private void CheckRange()
    {
        var verb = shooter.equipment.PrimaryEq.PrimaryVerb;
        int range = (int)verb.verbProps.range;
        foreach (var origin in map.AllCells)
        {
            var last = origin + IntVec3.North * range;
            var beyond = last + IntVec3.North;
            if (!beyond.InBounds(map) || !origin.Standable(map) || !last.Standable(map)
                || !beyond.Standable(map) || !GenSight.LineOfSight(origin, beyond, map)) continue;
            if (!verb.CanHitTargetFrom(origin, last) || verb.CanHitTargetFrom(origin, beyond))
                throw new InvalidOperationException($"Unexpected {beam} range {range}");
            Log.Message($"UFHI map {beam} range={range} boundary OK");
            return;
        }
        throw new InvalidOperationException($"No clear {range + 1} cell range fixture");
    }

    // CE can stow or drop an empty gun. Only the fixture re-equips it,
    // so subsequent supply and belt checks still use the original instance.
    private void RestoreGun()
    {
        var weapon = magazine.parent;
        if (shooter.equipment.Primary == weapon) return;
        if (shooter.equipment.Primary != null || weapon.Destroyed)
            throw new InvalidOperationException("Unexpected replacement in the empty-inventory fixture");
        if (weapon.Spawned) weapon.DeSpawn();
        else if (!shooter.inventory.innerContainer.Remove(weapon))
            throw new InvalidOperationException("Cannot locate stowed weapon");
        shooter.equipment.AddEquipment(weapon);
        shooter.TryGetComp<CompInventory>().UpdateInventory();
    }

    private void CheckEmpty()
    {
        RestoreGun();
        trace = "";
        counts.Clear();
        emptyActions = emptyMessages = 0;
        var verb = shooter.equipment.PrimaryEq.PrimaryVerb;
        bool dry = magazine.UseAmmo && !magazine.HasAmmo;
        if (dry && (verb.Available() || verb.Available() || emptyActions != 0))
            throw new InvalidOperationException("Passive empty-weapon query allowed fire or changed jobs");
        if (!magazine.EmptyMagazine || verb.TryStartCastOn(target) || trace != "" || counts.Count != 0)
            throw new InvalidOperationException($"Incorrect empty trigger for {magazine.parent.def}");
        CheckFeedback(dry);
        Log.Message($"UFHI native {magazine.parent.def} dry={dry} actions={emptyActions} messages={emptyMessages} stowed={shooter.equipment.Primary != magazine.parent}");
        RestoreGun();
    }

    private void CheckReload()
    {
        if (magazine.UseAmmo != Controller.settings.EnableAmmoSystem || magazine.MagSize != magazine.Props.magazineSize)
            throw new InvalidOperationException("Ammo setting or magazine capacity mismatch");
        magazine.CurMagCount = 0;
        if (magazine.UseAmmo)
        {
            CheckEmpty();
            if (shooter.jobs.curDriver is JobDriver_Reload)
                throw new InvalidOperationException("Reload without physical ammo");
            var supply = ThingMaker.MakeThing(magazine.CurAmmoSet.ammoTypes[0].ammo);
            supply.stackCount = magazine.MagSize;
            if (!shooter.inventory.innerContainer.TryAdd(supply))
                throw new InvalidOperationException("Could not seed ammo");
            shooter.TryGetComp<CompInventory>().UpdateInventory();
        }
        CheckEmpty();
        int ticks = 0;
        while (shooter.jobs.curDriver is JobDriver_Reload job && ticks < 2000)
        {
            job.DriverTick();
            ticks++;
        }
        shooter.TryGetComp<CompInventory>().UpdateInventory();
        Log.Message($"UFHI map {magazine.parent.def} reload useAmmo={magazine.UseAmmo} driverTicks={ticks} loaded={magazine.CurMagCount}");
        if (ticks == 0 || ticks == 2000 || !magazine.FullMagazine || magazine.HasAmmo)
            throw new InvalidOperationException("CE reload job did not consume the expected supply");
    }

    // Use the actual DamageInfo from the directed hit in a separate CE single-layer
    // fixture. Pass a rating directly, leaving pawn stats and armor defs alone.
    private void CheckArmor()
    {
        var layer = AccessTools.DeclaredMethod(typeof(ArmorUtilityCE), "TryPenetrateArmor");
        var deflect = AccessTools.DeclaredMethod(typeof(ArmorUtilityCE), "GetDeflectDamageInfo");
        var props = (ProjectilePropertiesCE)beam.projectile;
        foreach (int rating in new[] { 0, 20, 28, 60, 80, 100, 125 })
        {
            var plate = ThingMaker.MakeThing(ThingDef.Named("Apparel_PowerArmor"));
            plate.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
            int hp = plate.HitPoints;
            object[] args = { hit.Def, (float)rating, hit.ArmorPenetrationInt, hit.Amount, plate, 0f };
            bool passed = (bool)layer.Invoke(null, args);
            float sharp = passed ? (float)args[3] : 0f;
            float expected = hit.Amount * Math.Max(0, 1 - rating / hit.ArmorPenetrationInt);
            if (Math.Abs(sharp - expected) > 0.001f || passed != (expected > 0))
                throw new InvalidOperationException("Incorrect CE sharp remainder");
            float blunt = 0;
            if (rating > 0)
            {
                object[] convert = { hit, shooter.RaceProps.body.corePart, args[3], args[2], passed };
                var result = (DamageInfo)deflect.Invoke(null, convert);
                blunt = result.ArmorPenetrationInt;
                float fraction = passed ? rating / hit.ArmorPenetrationInt : 1f;
                if (result.Def != DamageDefOf.Blunt || result.Weapon != (passed ? null : hit.Weapon)
                    || Math.Abs(blunt - props.armorPenetrationBlunt * fraction * fraction) > 0.001f)
                    throw new InvalidOperationException($"Wrong CE blunt conversion {blunt}");
            }
            Log.Message($"UFHI map {beam} layer={rating} sharp={sharp} bluntAP={blunt} durabilityLoss={hp - plate.HitPoints}");
            if (!plate.Destroyed) plate.Destroy();
        }
    }

    private void CheckField(IntVec3 start)
    {
        var shield = GenSpawn.Spawn(ThingDef.Named("BulletShieldPsychic"), end + IntVec3.South, map);
        field = shield.TryGetComp<CompProjectileInterceptor>();
        if (!field.Active) throw new InvalidOperationException("Inactive area shield");
        Fire("field");
        intercepted = 0;
        int hp = target.HitPoints;
        var control = (ProjectileCE)GenSpawn.Spawn(ThingDef.Named("Bullet_556x45mmNATO_FMJ"), start, map);
        control.intendedTarget = target;
        control.Launch(shooter, start.ToIntVec2.ToVector2Shifted(), 0f, 0f, 1f);
        for (int i = 0; i < 30 && control.Spawned; i++) control.DoTick();
        if (intercepted != 1 || !control.Destroyed || target.HitPoints != hp)
            throw new InvalidOperationException("CE control did not stop at the area shield");
        Log.Message($"UFHI map {beam} control intercepted={intercepted} hpLoss={hp - target.HitPoints}");
        shield.Destroy();
    }

    private void CheckBurst(int count)
    {
        trace = "";
        counts.Clear();
        dangerPoints = 0;
        emptyActions = emptyMessages = 0;
        var weapon = shooter.equipment.Primary;
        int initial = magazine?.CurMagCount ?? 0;
        int overlays = CountBeams();
        var verb = shooter.equipment.PrimaryEq.PrimaryVerb;
        if (!verb.TryStartCastOn(target)) throw new InvalidOperationException("Cannot start burst");
        verb.WarmupComplete();
        for (int i = 0; i < 30; i++) verb.VerbTick();
        int created = CountBeams() - overlays;
        Log.Message($"UFHI map {beam} burst {trace} overlays={created} rounds={string.Join(",", counts)}");
        if (magazine != null)
        {
            if (counts.Count != count || magazine.CurMagCount != initial - count)
                throw new InvalidOperationException("Burst ammo mismatch");
            for (int i = 0; i < counts.Count; i++)
                if (counts[i] != initial - i - 1) throw new InvalidOperationException("Per-shot ammo mismatch");
        }
        bool dry = magazine != null && magazine.EmptyMagazine && magazine.UseAmmo && !magazine.HasAmmo;
        CheckFeedback(dry);
        if (dangerPoints != (UFHICheck.Patched ? count : 0))
            throw new InvalidOperationException($"Unexpected burst danger={dangerPoints}");
        if (trace.Contains("H")) VerifyHit(weapon);
        // Accuracy rolls vary, but each shot must have exactly one complete path.
        if (created != count || !Regex.IsMatch(trace, $"^(LIHDBE|LIMBE){{{count}}}$"))
            throw new InvalidOperationException("Unexpected native burst");
    }

    private void CheckBelt()
    {
        var victim = SpawnPawn(end);
        target = victim;
        var belt = (Apparel)ThingMaker.MakeThing(ThingDef.Named("Apparel_ShieldBelt"));
        victim.apparel.Wear(belt);
        var comp = belt.TryGetComp<CompShield>();
        for (int tick = 0; tick < 600; tick++) comp.CompTick();
        float charged = comp.Energy;
        victim.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 1f, 0f, 0f, shooter));
        float energy = comp.Energy;
        if (energy >= charged || energy <= 0 || comp.ShieldState != ShieldState.Active)
            throw new InvalidOperationException("Shield belt control failed");
        armorCalls = 0;
        Fire("belt");
        if (armorCalls == 0) throw new InvalidOperationException("No CE armor evaluation on the belt target");
        Log.Message($"UFHI map {beam} energy charged={charged} afterControl={energy} afterBeam={comp.Energy}");
        if (energy != comp.Energy) throw new InvalidOperationException("Native shielding behavior changed");
        if (victim.Spawned) victim.DeSpawn();
    }
}
