using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace UFHIWeaponQA;

internal sealed partial class Observers
{
    internal void WatchSwing(Verb verb)
    {
        Observe(AccessTools.Method(verb.GetType(), "ApplyMeleeDamageToTarget",
            new[] { typeof(LocalTargetInfo) }), nameof(SwingVictim));
        Observe(AccessTools.Method(verb.GetType(), "TryStartCastOn", new[] {
            typeof(LocalTargetInfo), typeof(LocalTargetInfo), typeof(bool), typeof(bool), typeof(bool), typeof(bool)
        }), after: nameof(SwingCast));
    }

    private static void SwingVictim(Verb __instance, LocalTargetInfo __0)
    {
        if (Current?.Action == __instance && (Current.InShot || Current.inRiposte)) Current.Settled(__0.Thing);
    }

    private static void SwingCast(Verb __instance, bool __result)
    {
        if (Current?.Action == __instance) Current.castResult = __result;
    }
}

internal sealed partial class Trial
{
    private const string Exo = "Exosuit.MechUtility";
    private const string Frame = "KT_Apparel_PE2_Core";
    private readonly HashSet<Thing> settlements = new();
    internal bool? castResult;
    private bool EquipmentSwing => melee && (row.Scenario == "basic" || SwordDiagnostic) && weapon != caster &&
        (row.Pack is "dragoon" or "ufpc" || row.DefName is "KT_ChainSword" or "KT_ChainSword_AOE"
            or "KT_BIO_CATGIRL_Machinegun");

    private Apparel ConvertModule(Pawn pawn, ThingDef def)
    {
        var props = def.comps.SingleOrDefault(c => c.GetType().FullName == "Exosuit.CompProperties_ExosuitModule")
            ?? throw new Unavailable("module properties absent");
        var item = Make((ThingDef)Read(props, "ItemDef"));
        var convert = AccessTools.DeclaredMethod(AccessTools.TypeByName(Exo), "Conversion", new[] { typeof(Thing) })
            ?? throw new Unavailable("missing module conversion");
        var apparel = convert.Invoke(null, new object[] { item }) as Apparel;
        if (!item.Destroyed || apparel?.def != def) throw new Unavailable("module conversion mismatch");
        pawn.apparel.Wear(apparel);
        if (apparel.Wearer != pawn) throw new Unavailable("module not worn");
        bindingEvidence += $" converted={item.def.defName}/{def.defName}";
        return apparel;
    }

    private Apparel WearDragoon(Pawn pawn, ThingDef def)
    {
        int prior = pawn.meleeVerbs.GetUpdatedAvailableVerbsList(false).Count;
        var core = ConvertModule(pawn, Require<ThingDef>(Frame));
        var module = def.defName == Frame ? core : ConvertModule(pawn, def);
        Call(core, "ModuleRecache");
        bool registered = Items(core, "modules").Contains(module);
        bindingEvidence += $" shell={core.GetType().FullName} poolBefore={prior} registered={registered}";
        if (core.Wearer != pawn || !registered || !(bool)Call(Exo, "PawnWearingExosuitCore", pawn))
            throw new Unavailable("missing native pilot/core/module relationship");
        return module;
    }

    private void Swing(Pawn pawn)
    {
        bool worn = weapon is Apparel item && item.Wearer == pawn;
        bool primary = pawn.equipment?.Primary == weapon;
        bool usable = pawn.meleeVerbs.GetUpdatedAvailableVerbsList(false).Any(entry => entry.verb == Action);
        bindingEvidence += $" primaryHeld={primary} equippedSource={Action.EquipmentSource == weapon} poolSelected={usable}";
        if (!(worn || primary) || Action.EquipmentSource != weapon || !usable)
            throw new Unavailable("selected equipment verb absent from usable melee pool");
        if (patched && row.Pack is "dragoon" or "ufpc" && Action.tool is not CombatExtended.ToolCE)
            Problem("equipped tool lacks CE metadata");
        observers.WatchSwing(Action);
        if (row.Scenario == "riposte")
        {
            ControlledRiposte(pawn);
            return;
        }
        bool issued = pawn.meleeVerbs.TryMeleeAttack(target, Action, surpriseAttack: true);
        bindingEvidence += $" meleeOrder={issued} castResult={castResult}";
        accepted = issued && castResult == true;
    }

    private void CheckRemoval()
    {
        if (!EquipmentSwing || row.DefName != Frame || !completed || Action == null) return;
        var pilot = (Pawn)caster;
        var frameItem = (Apparel)weapon;
        pilot.apparel.Remove(frameItem);
        bool retained = pilot.meleeVerbs.GetUpdatedAvailableVerbsList(false)
            .Any(entry => frameItem.def.tools.Contains(entry.verb.tool));
        bindingEvidence += $" removed={frameItem.Wearer == null} retained={retained} detached={Action.Caster == null}";
        if (frameItem.Wearer != null || retained || Action.Caster != null)
            Problem("frame attack retained after removal");
    }

    internal void Settled(Thing victim)
    {
        if (EquipmentSwing && Targets.Contains(victim) && !settlements.Add(victim))
            Problem("duplicate melee settlement on " + victim.thingIDNumber);
    }

    private IEnumerable<int> Generator()
    {
        phase = "generator";
        if (!ModsConfig.IsActive("kindseal.ufpc") || row.DefName != "UFC_Power" || row.Mode != "instance")
            throw new Unavailable("UFPC generator fixture missing");
        const string missing = "UFLIFB.CompProperties_BuildingDrawExtraFourRot";
        bool resolved = AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetType(missing) != null);
        var def = DefDatabase<ThingDef>.GetNamedSilentFail(row.DefName);
        bindingEvidence = $"drawTypeLoaded={resolved} generatorDef={def != null}";
        if (def == null)
        {
            if (patched) Problem("missing patched generator definition");
            throw new Unavailable("generator definition did not load");
        }
        if (def.modContentPack?.PackageIdPlayerFacing?.ToLowerInvariant() != "kindseal.ufpc")
            throw new Unavailable("wrong generator pack");
        var plant = Make(def) as Building ?? throw new Unavailable("no generator building");
        caster = plant;
        hosts.Add(plant);
        plant.SetFaction(Faction.OfPlayer);
        GenSpawn.Spawn(plant, map.Center, map, Rot4.North);
        var power = plant.GetComp<CompPowerPlant>();
        fuel = plant.GetComp<CompRefuelable>();
        var draw = plant.AllComps.Where(c => c.props.GetType().Name == "CompProperties_BuildingDrawExtraFourRot")
            .Select(c => c.props.GetType().FullName + "/" + c.GetType().FullName).ToArray();
        if (patched && !resolved && !draw.SequenceEqual(new[] {
            "SRA.CompProperties_BuildingDrawExtraFourRot/SRA.CompBuildingDrawExtraFourRot" }))
            Problem("missing SRA fallback on spawned generator");
        bindingEvidence += $" generatorSpawn={plant.Spawned} drawInstance={string.Join(",", draw)}";
        if (power == null || fuel == null || plant.GetComp<CompExplosive>() == null || !plant.Spawned)
            throw new Unavailable("missing generator components");
        for (int i = 0; i < 10; i++) yield return 0;
        float idle = power.PowerOutput;
        fuelBefore = fuel.Fuel;
        var shell = ThingMaker.MakeThing(Require<ThingDef>("Shell_AntigrainWarhead"));
        if (fuel.HasFuel || !fuel.Props.fuelFilter.Allows(shell)) throw new Unavailable("invalid dry or fuel control");
        fuel.Refuel(new List<Thing> { shell });
        for (int i = 0; i < 60; i++) yield return 0;
        bindingEvidence += $" spentShell={shell.Destroyed} output={idle}/{power.PowerOutput} powerOn={power.PowerOn}";
        if (idle != 0 || !shell.Destroyed || !plant.Spawned || !fuel.HasFuel || !power.PowerOn ||
            power.PowerOutput != 250000f) Problem("generator output transition failed");
        if (draw.Length != 1) throw new Unavailable("generator draw component count " + draw.Length);
    }
}
