using System;
using System.Linq;
using CombatExtended;
using CombatExtended.AI;
using HarmonyLib;
using KT_Setting;
using RimWorld;
using Verse;
using static ToolProbe;

internal static class ArmsProbe
{
    static Verb tracked;
    static Thing target;
    static CombatExtended.JobDriver_Reload tacticalJob;
    static int managerChecks, reloadChecks, shots;

    static void Manager(Verb verb, LocalTargetInfo castTarg, LocalTargetInfo destTarg, bool __result)
    {
        if (tracked != null && verb == tracked)
        {
            managerChecks++;
            Check(!__result && castTarg.Thing == target && !destTarg.IsValid, "Manager cast context");
        }
    }

    static void Reload(Verb verb, LocalTargetInfo castTarg, bool __result)
    {
        if (tracked != null && verb == tracked)
        {
            reloadChecks++;
            Check(!__result && castTarg.Thing == target, "Reload cast context");
            tacticalJob = verb.CasterPawn.jobs.curDriver as CombatExtended.JobDriver_Reload;
        }
    }

    static void Fired(Projectile __instance, Thing launcher)
    {
        if (tracked != null && launcher == tracked.Caster && __instance.def == tracked.verbProps.defaultProjectile)
            shots++;
    }

    internal static void Tactical(Pawn pawn)
    {
        var gun = (ThingWithComps)ThingMaker.MakeThing(ThingDef.Named("KT_101Rifle"));
        pawn.equipment.AddEquipment(gun);
        var mag = gun.TryGetComp<CompAmmoUser>();
        if (!UFHICheck.Patched)
        {
            Check(mag == null, "Baseline 101Rifle feed");
            Log.Message("QA tactical baseline magazine=False");
            return;
        }
        var h = new Harmony("rimdev.ufhi.qa.tactics");
        HarmonyMethod Hook(string method) => new HarmonyMethod(typeof(ArmsProbe), method);
        h.Patch(AccessTools.DeclaredMethod(typeof(CompTacticalManager), "TryStartCastChecks"), postfix: Hook(nameof(Manager)));
        h.Patch(AccessTools.DeclaredMethod(typeof(CompReload), "StartCastChecks"), postfix: Hook(nameof(Reload)));
        h.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "Launch", new[] {
            typeof(Thing), typeof(UnityEngine.Vector3), typeof(LocalTargetInfo), typeof(LocalTargetInfo),
            typeof(ProjectileHitFlags), typeof(bool), typeof(Thing), typeof(ThingDef) }), postfix: Hook(nameof(Fired)));
        pawn.inventory.innerContainer.ClearAndDestroyContents();
        Check(mag.MagSize == 8 && mag.UseAmmo == Controller.settings.EnableAmmoSystem, "101Rifle setting");
        mag.CurMagCount = 0;
        if (mag.UseAmmo)
        {
            var supply = ThingMaker.MakeThing(mag.CurAmmoSet.ammoTypes.Single().ammo);
            supply.stackCount = 8;
            Check(pawn.inventory.innerContainer.TryAdd(supply), "101Rifle supply");
        }
        var inventory = pawn.TryGetComp<CompInventory>();
        inventory.UpdateInventory();
        int Stock() => pawn.inventory.innerContainer
            .Where(t => t.def == mag.CurAmmoSet.ammoTypes.Single().ammo).Sum(t => t.stackCount);
        int stock = Stock();
        Check(stock == (mag.UseAmmo ? 8 : 0) && mag.HasAmmo == mag.UseAmmo, "101Rifle inventory");
        var wall = ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel);
        target = GenSpawn.Spawn(wall, pawn.Position + IntVec3.North * 12, pawn.Map);
        try
        {
            tracked = pawn.equipment.PrimaryEq.PrimaryVerb;
            managerChecks = reloadChecks = shots = 0;
            Check(tracked.CanHitTarget(target) && pawn.GetTacticalManager() != null &&
                pawn.jobs.curDriver is not IJobDriver_Tactical, "101Rifle targeting");
            bool accepted = tracked.TryStartCastOn(target, LocalTargetInfo.Invalid);
            bool job = tacticalJob != null && pawn.jobs.curDriver == tacticalJob &&
                pawn.CurJob.targetA.Thing == pawn && pawn.CurJob.targetB.Thing == gun;
            int atCast = mag.CurMagCount;
            int ticks = 0;
            while (pawn.jobs.curDriver is CombatExtended.JobDriver_Reload driver && ticks < 2000)
            {
                driver.DriverTick();
                ticks++;
            }
            inventory.UpdateInventory();
            Log.Message($"QA tactical KT_101Rifle ammo={mag.UseAmmo} manager={managerChecks} reload={reloadChecks} accepted={accepted} shots={shots} job={job} atCast={atCast} ticks={ticks} loaded={mag.CurMagCount} supply={mag.HasAmmo} stock={stock}/{Stock()}");
            Check(managerChecks == 1 && reloadChecks == 1 && !accepted && shots == 0 && job &&
                atCast == 0 && ticks > 0 && ticks < 2000 && mag.CurMagCount == 8 && !mag.HasAmmo && Stock() == 0,
                "101Rifle tactical reload");
        }
        finally
        {
            tracked = null;
            tacticalJob = null;
            if (target.Spawned) target.Destroy();
            target = null;
        }
    }

    internal static void Walkers(Map map)
    {
        foreach (string suffix in new[] { "", "_PawnKind_main_autogun", "_PawnKind_main_gatling" })
        {
            var kind = PawnKindDef.Named("KT_Main_battlewalker" + suffix);
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, Faction.OfMechanoids,
                forceGenerateNewPawn: true));
            try
            {
                GenSpawn.Spawn(pawn, CombatProbe.Lane(map), map);
                Check(pawn.kindDef == kind && pawn.abilities != null, "Walker tracker " + kind);
                foreach (string name in new[] { "KT_FlyOver_AX_Attack", "KT_doommissile" })
                {
                    var ability = DefDatabase<AbilityDef>.GetNamed(name);
                    int declared = kind.abilities?.Count(d => d == ability) ?? 0;
                    int direct = pawn.abilities.abilities.Count(a => a.def == ability);
                    var granted = pawn.abilities.AllAbilitiesForReading.Where(a => a.def == ability).ToList();
                    Log.Message($"QA walker {kind} ability={name} kind={declared} direct={direct} granted={granted.Count} weapon={pawn.equipment?.Primary?.def}");
                    Check(declared <= 1 && direct >= declared && granted.Count >= direct &&
                        granted.All(a => a.pawn == pawn), "Walker grant " + kind + "/" + name);
                }
            }
            finally { if (pawn.Spawned) pawn.DeSpawn(); }
        }
    }

    internal static void Scale(Pawn pawn)
    {
        var settings = Settings_Main.Instance.Settings_KT;
        var apply = AccessTools.DeclaredMethod(typeof(Settings_Main).Assembly.GetType("KT_Setting.SimpleClass+Ado", true), "Doing");
        var def = ThingDef.Named("KT_SniperII_track_Bullet");
        var gun = (ThingWithComps)ThingMaker.MakeThing(ThingDef.Named("KT_SniperII"));
        gun.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
        pawn.equipment.AddEquipment(gun);
        var primary = gun.def.Verbs.Single().defaultProjectile;
        Check(primary.defName == "KT_SniperII_Bullet" && gun.def.Verbs.Single() is SRA.VerbProperties_SRAMultiProjectile modes &&
            modes.alternativeProjectiles.Any(mode => mode.projectile == def), "Tracker alternate missing");
        var original = (settings.Weapon_Patch5_KT, settings.Weapon_Patch6_KT);
        Check(original == (1f, 1f), "Unexpected initial UFHI settings");
        void Sample(string step, bool scaled)
        {
            var shot = (Projectile)GenSpawn.Spawn(def, pawn.Position, pawn.Map);
            try
            {
                var dest = pawn.Position + IntVec3.North * 10;
                shot.Launch(pawn, dest, dest, ProjectileHitFlags.None, equipment: gun);
                var props = def.projectile as ProjectilePropertiesCE;
                int control = primary.projectile.GetDamageAmount(gun);
                Log.Message($"QA scale {step} damage={shot.DamageAmount} ap={shot.ArmorPenetration} sharp={props?.armorPenetrationSharp} blunt={props?.armorPenetrationBlunt} primary={control}");
                Check(control == (scaled ? 400 : 200) && shot.Spawned && shot.Launcher == pawn &&
                    shot.EquipmentDef == gun.def, "Tracker launch or settings control " + step);
                if (UFHICheck.Patched)
                    Check(shot.DamageAmount == (scaled ? 800 : 400) && shot.ArmorPenetration == (scaled ? 77.5f : 155f)
                        && props.armorPenetrationSharp == shot.ArmorPenetration && props.armorPenetrationBlunt == (scaled ? 42.5f : 85f),
                        "Tracker multiplier " + step);
            }
            finally { if (shot.Spawned) shot.DeSpawn(); }
        }
        Sample("initial", false);
        try
        {
            settings.Weapon_Patch5_KT = 2f;
            settings.Weapon_Patch6_KT = 0.5f;
            apply.Invoke(null, null);
            Sample("changed", true);
            apply.Invoke(null, null);
            Sample("repeated", true);
        }
        finally
        {
            (settings.Weapon_Patch5_KT, settings.Weapon_Patch6_KT) = original;
            apply.Invoke(null, null);
            Sample("restored", false);
        }
    }
}
