using System;
using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using Verse;

namespace UFHIWeaponQA;

internal sealed partial class Observers
{
    private void InstallSweep()
    {
        if (!ModsConfig.IsActive("kindseal.mobiledragoon")) return;
        Observe(AccessTools.DeclaredMethod(typeof(ArmorUtilityCE), "GetDeflectDamageInfo"), after: nameof(Deflection));
        Observe(AccessTools.DeclaredMethod(typeof(Pawn_MeleeVerbs), "TryGetMeleeVerb", new[] { typeof(Thing) }),
            after: nameof(RiposteSelection));
    }

    private static void Deflection(DamageInfo dinfo, float penAmount, bool partialPen, DamageInfo __result)
        => Current?.SweepDeflection(dinfo, penAmount, partialPen, __result);

    private static void RiposteSelection(Pawn_MeleeVerbs __instance, Thing __0, Verb __result)
    {
        if (Current?.inRiposte == true) Current.SelectedCounter(__instance, __0, __result);
    }
}

internal sealed partial class Trial
{
    private bool SwordSweep => row.DefName == "KTMD_ENERGYSword" && row.Mode == "tool5";
    private bool SwordDiagnostic => SwordSweep && row.Scenario is "deflect" or "riposte";
    internal bool inRiposte;
    internal Explosion currentBlast;
    private readonly HashSet<Thing> sectorVictims = new();
    private readonly List<string> conversions = new();
    private int directCuts, directTick, sectorTick, selectionCount;
    private int direct34, sector34;
    private Pawn armoredVictim;
    private float sharpLayer;
    private bool sectorArmor;

    // Controlled CE branch test. Supply the normal melee selection cache and
    // parry flags only. CE must retrieve the bound verb and dispatch the hit.
    private void ControlledRiposte(Pawn defender)
    {
        phase = "controlled-riposte";
        var opponent = (Pawn)target;
        var knife = Make(Require<ThingDef>("MeleeWeapon_Knife"));
        opponent.equipment.AddEquipment(knife);
        var attack = opponent.meleeVerbs.GetUpdatedAvailableVerbsList(false).Select(v => v.verb)
            .OfType<Verb_MeleeAttackCE>().FirstOrDefault(v => v.EquipmentSource == knife && v.IsUsableOn(defender))
            ?? throw new Unavailable("no usable CE attacker");
        if (!Action.IsUsableOn(opponent)) throw new Unavailable("native counter unavailable");
        AccessTools.DeclaredMethod(typeof(Pawn_MeleeVerbs), "SetCurMeleeVerb")
            .Invoke(defender.meleeVerbs, new object[] { Action, opponent });
        inRiposte = true;
        try
        {
            AccessTools.DeclaredMethod(typeof(Verb_MeleeAttackCE), "DoParry")
                .Invoke(attack, new object[] { defender, weapon, true, true });
            accepted = selectionCount == 1;
        }
        finally { inRiposte = false; }
    }

    internal void SelectedCounter(Pawn_MeleeVerbs verbs, Thing opponent, Verb selected)
    {
        if (verbs != ((Pawn)caster).meleeVerbs || opponent != target) return;
        bindingEvidence += $" selectedCounter={selected?.GetType().FullName}";
        if (selected == Action) selectionCount++;
    }

    internal void SweepHit(Thing victim, DamageInfo input)
    {
        if (!SwordSweep || input.Def != DamageDefOf.Cut) return;
        if (patched && (input.Weapon != weapon.def || input.Tool != null ||
            Math.Abs(input.ArmorPenetrationInt - 55) > 0.001f))
            Problem("sweep Cut source or AP changed");
        if (currentBlast == null)
        {
            directCuts++;
            if (victim != target || !(InShot || inRiposte) || directCuts != 1 || input.Amount != 50)
                Problem("unexpected direct sword Cut");
            directTick = elapsed;
            return;
        }
        if (!blasts.Contains(currentBlast) || currentBlast.damType != DamageDefOf.Cut ||
            currentBlast.instigator != caster || !sectorVictims.Add(victim))
            Problem("foreign or duplicate sector Cut");
        if (victim != target) sectorTick = elapsed;
    }

    internal void SweepArmor(Pawn victim, DamageInfo hit)
    {
        if (!SwordSweep || hit.Def != DamageDefOf.Cut || hit.Instigator != caster) return;
        armoredVictim = victim;
        sharpLayer = 0;
        sectorArmor = currentBlast != null;
    }

    internal void EndSweepArmor() => armoredVictim = null;

    internal void SweepLayer(Thing armor, float rating, float pen, DamageDef damage)
    {
        if (armoredVictim != null && armor is Apparel plate && plate.Wearer == armoredVictim &&
            plate.def.defName is ("KT_SK_Powerarmor" or "KT_SK_helmet") &&
            damage == DamageDefOf.Cut && pen > 0 && rating > pen)
            sharpLayer = rating;
    }

    internal void SweepDeflection(DamageInfo input, float pen, bool partial, DamageInfo result)
    {
        if (armoredVictim == null || input.Def != DamageDefOf.Cut || input.Instigator != caster) return;
        float blunt = result.ArmorPenetrationInt;
        conversions.Add($"{(sectorArmor ? "sector" : "direct")}@{elapsed}#{armoredVictim.thingIDNumber}/" +
            $"{input.Weapon?.defName}/{sharpLayer:0.##}/{input.ArmorPenetrationInt}/{result.Def?.defName}/{blunt}/{pen}/{partial}");
        bool correct = input.Weapon == weapon.def && input.Tool == null && result.Def == DamageDefOf.Blunt &&
            Math.Abs(blunt - 34f) < 0.001f && (partial || Math.Abs(pen - 34f) < 0.001f);
        if (patched && !correct) Problem("CE sword deflection did not resolve to 34 MPa");
        if (!correct || partial || sharpLayer <= 55) return;
        if (!sectorArmor && armoredVictim == target && elapsed == directTick) direct34++;
        if (sectorArmor && armoredVictim != target && elapsed == sectorTick && elapsed > directTick) sector34++;
    }

    private string JudgeSweep()
    {
        bool counter = row.Scenario == "riposte";
        if (patched && (Action.tool is not ToolCE tool || tool.armorPenetrationBlunt != 34))
            Problem("sweep ToolCE blunt AP changed");
        if (counter ? Attempts != 0 || Successes != 0 || selectionCount != 1 : Attempts != 1 || Successes != 1)
            Problem("wrong native swing or counter count");
        if (settlements.Count != 1 || !settlements.Contains(target) || directCuts != 1 ||
            !Targets.All(t => t == target || sectorVictims.Contains(t)) || sectorTick <= directTick)
            throw new Unavailable("missing direct or delayed victim settlement");
        if (blasts.Count != 1 || detonations.Count != 1 || pendingBlasts != 0 ||
            blasts[0].damType != DamageDefOf.Cut || patched && blasts[0].weapon != weapon.def)
            Problem("sweep must create one attributed sector");
        if (row.Scenario == "deflect")
        {
            if (direct34 == 0 || sector34 == 0)
                throw new Unavailable("missing full CE 34 MPa conversions on both armored victims");
            return "sweep-direct-sector-34";
        }
        if (targetDamage <= 0 || damaged.Count < 2)
            throw new Unavailable("missing positive sword damage on both targets");
        return counter ? "controlled-ce-riposte" : "sweep-direct-sector";
    }

    private string SweepProof() => !SwordSweep ? "" :
        $"directCuts={directCuts} directTick={directTick} sectorTick={sectorTick} sectorVictims={sectorVictims.Count} " +
        $"counterSelected={selectionCount} direct34={direct34} sector34={sector34} conversions={string.Join(";", conversions)}";
}
