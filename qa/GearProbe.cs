using System;
using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using Verse;
using static ToolProbe;

[StaticConstructorOnStartup]
internal static class GearProbe
{
    const string Single = "KT_ChainSword";
    const string Wide = "KT_ChainSword_AOE";
    const string Yellow = "KT_Melee_AOE_yellow";
    static readonly Dictionary<Thing, Hit> victims = new();
    static Verb active;
    static Pawn primary;
    static Verb_MeleeAttackCE previous;
    static int selections, effects, restores;
    static bool controlled;
    static Hit current;
    static bool Patched => UFHICheck.Patched;

    sealed class Hit
    {
        internal string role;
        internal int selected, rolls, logs, callbacks, cuts, emp, electrical, stun, conversions, natural;
        internal bool context = true;
    }

    static GearProbe()
    {
        try
        {
            var harmony = new Harmony("rimdev.ufhi.qa.observers");
            HarmonyMethod Hook(string method) => new HarmonyMethod(typeof(GearProbe), method);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(UFHIMapProbe), "CheckEmpty"),
                postfix: Hook(nameof(Empty)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(UFHIMapProbe), "Equip"),
                prefix: Hook(nameof(SecondShooter)));
            var sra = typeof(Verb_MeleeAttackDamage_AOE);
            harmony.Patch(AccessTools.DeclaredMethod(sra, "TargetPawns"), postfix: Hook(nameof(Selected)));
            harmony.Patch(AccessTools.DeclaredMethod(sra, "GetNonMissChance"), prefix: Hook(nameof(Roll)));
            harmony.Patch(AccessTools.DeclaredMethod(sra, "CreateCombatLog"), prefix: Hook(nameof(CombatLog)));
            harmony.Patch(AccessTools.Method(typeof(Effecter), "Trigger"), postfix: Hook(nameof(Effect)));
            harmony.Patch(AccessTools.Method(typeof(Thing), "TakeDamage"), prefix: Hook(nameof(Damage)),
                postfix: Hook(nameof(Result)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ArmorUtilityCE), "GetAfterArmorDamage"),
                postfix: Hook(nameof(Armor)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Verb_MeleeAttackCE), "ApplyMeleeDamageToTarget"),
                prefix: Hook(nameof(Callback)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Verb_MeleeAttackCE), "DamageInfosToApply"),
                prefix: Hook(nameof(Generating)));
            if (Patched)
            {
                harmony.Patch(AccessTools.DeclaredMethod(AccessTools.TypeByName(ToolProbe.Area), "ApplyMeleeDamageToTarget"),
                    prefix: Hook(nameof(Callback)), postfix: Hook(nameof(Restored)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(ArmorUtilityCE), "GetDeflectDamageInfo"),
                    postfix: Hook(nameof(Deflected)));
            }
        }
        catch (Exception e)
        {
            Log.Error("QA failed observers " + e);
        }
    }

    // Tool cases run in one map tick. Split the 4 and 6 reload jobs across two pawns
    // so RimWorld's ten-job guard remains active for each shooter.
    static void SecondShooter(ThingDef gun, ref Pawn ___shooter)
    {
        if (gun.defName != "KT_Plasma_Pistol") return;
        var old = ___shooter;
        var cell = old.Position;
        var map = old.Map;
        old.DeSpawn();
        ___shooter = UFHIEquipmentProbe.Spawn(map, cell, Faction.OfPlayer);
        Log.Message($"QA shooters lasers={old.thingIDNumber} family={___shooter.thingIDNumber}");
    }

    // CheckEmpty itself asserts a rejected cast, no launch and no consumption.
    static void Empty(Pawn ___shooter, CompAmmoUser ___magazine)
    {
        bool reload = ___shooter.jobs.curDriver is CombatExtended.JobDriver_Reload;
        int inventory = ___shooter.inventory.innerContainer
            .Where(t => t.def == ___magazine.CurAmmoSet.ammoTypes[0].ammo).Sum(t => t.stackCount);
        Log.Message($"QA empty {___magazine.parent.def} rounds={___magazine.CurMagCount} useAmmo={___magazine.UseAmmo} supply={inventory} reload={reload}");
    }

    static void Selected(Verb_MeleeAttackDamage_AOE __instance, List<Pawn> __result)
    {
        if (active == null || __instance.caster != active.caster) return;
        selections++;
        foreach (var pawn in __result) victims[pawn].selected++;
    }

    static void Roll(LocalTargetInfo target)
    {
        if (active != null) victims[target.Thing].rolls++;
    }

    static void CombatLog(Thing target)
    {
        if (active != null) victims[target].logs++;
    }

    static void Effect(Effecter __instance)
    {
        if (active != null && __instance.def.defName == "KT_SlashArc_yellow") effects++;
    }

    static void Callback(Verb_MeleeAttackCE __instance, LocalTargetInfo target)
    {
        if (active == null || __instance.caster != active.caster) return;
        current = victims[target.Thing];
        current.callbacks++;
        current.context &= __instance == active;
    }

    // The area override sets CurrentTarget inside its body, before calling CE's iterator.
    static void Generating(Verb_MeleeAttackCE __instance, LocalTargetInfo target)
    {
        if (active == null || __instance.caster != active.caster) return;
        var hit = victims[target.Thing];
        hit.context &= current == hit && __instance == active && active.CurrentTarget.Thing == target.Thing;
        Log.Message($"QA generating {hit.role} weapon={active.EquipmentSource.def} context={hit.context}");
    }

    static void Restored(Verb_MeleeAttackCE __instance)
    {
        if (__instance != active) return;
        Check(active.CurrentTarget.Thing == primary && Verb_MeleeAttackCE.LastAttackVerb == previous,
            "Lost primary or CE context");
        restores++;
        current = null;
    }

    static void Damage(Thing __instance, DamageInfo dinfo)
    {
        if (active == null || dinfo.Instigator != active.caster || !victims.TryGetValue(__instance, out var hit)) return;
        // CE StunHandler's EMP postfix recursively calls TakeDamage with a tool-less electrical packet.
        if (dinfo.Def == CE_DamageDefOf.Electrical)
        {
            hit.electrical++;
            Log.Message($"QA electrical {hit.role} weapon={dinfo.Weapon} ap={dinfo.ArmorPenetrationInt} emp={hit.emp} count={hit.electrical}");
            Check(hit.emp == 1 && hit.electrical == 1 && dinfo.Tool == null
                && dinfo.Weapon == active.EquipmentSource.def && dinfo.ArmorPenetrationInt == 9999f,
                "Unexpected CE electrical damage");
            return;
        }
        if (dinfo.Def == DamageDefOf.Blunt && dinfo.Tool == null) return; // CE secondary damage
        if (dinfo.Def == DamageDefOf.EMP) hit.emp++;
        else if (dinfo.Def == DamageDefOf.Stun) hit.stun++;
        else
        {
            Check(dinfo.Def == DamageDefOf.Cut && dinfo.Tool == active.tool && dinfo.Amount > 0,
                $"Wrong primary {dinfo.Def} tool={dinfo.Tool == active.tool} amount={dinfo.Amount}");
            hit.cuts++;
        }
        hit.context &= dinfo.Weapon == active.EquipmentSource.def;
        if (Patched)
        {
            hit.context &= current == hit && Verb_MeleeAttackCE.LastAttackVerb == active &&
                active.CurrentTarget.Thing == __instance;
            if (dinfo.Def == DamageDefOf.Cut) Deflect((Pawn)__instance, hit, dinfo);
        }
        Log.Message($"QA damage {hit.role} {dinfo.Def} weapon={dinfo.Weapon} amount={dinfo.Amount} ap={dinfo.ArmorPenetrationInt} height={dinfo.Height} part={dinfo.HitPart?.def}");
    }

    static void Armor(Pawn pawn, BodyPartRecord hitPart, DamageInfo originalDinfo, DamageInfo __result)
    {
        if (active == null || originalDinfo.Instigator != active.caster ||
            originalDinfo.Tool != active.tool || !victims.TryGetValue(pawn, out var hit)) return;
        Log.Message($"QA armor {hit.role} weapon={originalDinfo.Weapon} part={hitPart?.def} in={originalDinfo.Amount} out={__result.Def}/{__result.Amount}");
    }

    static void Result(Thing __instance, DamageInfo dinfo, DamageWorker.DamageResult __result)
    {
        if (active == null || dinfo.Instigator != active.caster || dinfo.Tool != active.tool ||
            !victims.TryGetValue(__instance, out var hit)) return;
        Log.Message($"QA result {hit.role} weapon={dinfo.Weapon} dealt={__result.totalDamageDealt} deflected={__result.deflected}");
    }

    // Use a copy while CE still holds the actual attacking verb. Never apply the synthetic result.
    static void Deflect(Pawn pawn, Hit hit, DamageInfo input)
    {
        float sharp = input.ArmorPenetrationInt;
        float expected = ((Verb_MeleeAttackCE)active).ArmorPenetrationBlunt;
        object[] layer = { input.Def, sharp + 1f, sharp, input.Amount, null, 0f };
        Check(sharp > 0 && expected > 0 && !(bool)AccessTools.DeclaredMethod(typeof(ArmorUtilityCE),
            "TryPenetrateArmor").Invoke(null, layer), "No sharp deflection");
        object[] args = { input, pawn.RaceProps.body.corePart, layer[3], layer[2], false };
        controlled = true;
        try
        {
            var output = (DamageInfo)AccessTools.DeclaredMethod(typeof(ArmorUtilityCE),
                "GetDeflectDamageInfo").Invoke(null, args);
            Log.Message($"QA deflect {hit.role} weapon={input.Weapon} sharp={sharp} rating={layer[1]} expected={expected} actual={output.ArmorPenetrationInt} type={output.Def} amount={output.Amount}");
            Check(output.Def == DamageDefOf.Blunt && output.Weapon == input.Weapon && output.Amount > 0
                && Math.Abs(output.ArmorPenetrationInt - expected) < 0.001f, "Wrong blunt AP");
            hit.conversions++;
        }
        finally { controlled = false; }
    }

    static void Deflected(DamageInfo dinfo, BodyPartRecord hitPart, bool partialPen, DamageInfo __result)
    {
        if (controlled || active == null || current == null || dinfo.Tool != active.tool ||
            dinfo.Instigator != active.caster || dinfo.Def != DamageDefOf.Cut) return;
        current.natural++;
        float expected = ((Verb_MeleeAttackCE)active).ArmorPenetrationBlunt;
        Log.Message($"QA natural {current.role} part={hitPart?.def} partial={partialPen} expected={expected} actual={__result.ArmorPenetrationInt} type={__result.Def}");
        Check(__result.Def == DamageDefOf.Blunt && Math.Abs(__result.ArmorPenetrationInt - expected) < 0.001f,
            "Natural conversion lost CE context");
    }

    static void Swing(Pawn caster, string mode)
    {
        bool area = mode == "area";
        Pawn Add(string role, IntVec3 offset, Faction faction)
        {
            var pawn = UFHIEquipmentProbe.Spawn(caster.Map, caster.Position + offset, faction);
            victims.Add(pawn, new Hit { role = role });
            foreach (string name in new[] { "KT_SK_Powerarmor", "KT_SK_helmet" })
            {
                var armor = (Apparel)ThingMaker.MakeThing(ThingDef.Named(name));
                armor.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
                pawn.apparel.Wear(armor);
                Check(armor.Wearer == pawn, "Armor fixture " + name);
            }
            return pawn;
        }

        try
        {
            primary = Add("primary", IntVec3.North, Faction.OfAncientsHostile);
            Add("secondary", IntVec3.North + IntVec3.East, Faction.OfAncientsHostile);
            Add("friendly", IntVec3.North + IntVec3.West, Faction.OfPlayer);
            Add("outside", IntVec3.South, Faction.OfAncientsHostile);
            selections = effects = restores = 0;
            previous = Verb_MeleeAttackCE.LastAttackVerb;
            caster.stances.SetStance(new Stance_Mobile());
            active = caster.equipment.PrimaryEq.AllVerbs.Single(v => v.maneuver?.requiredCapacity?.defName ==
                (area ? Yellow : "Cut"));
            Check(active.TryStartCastOn(primary, surpriseAttack: true), "Swing rejected");
            Log.Message($"QA swing {mode} selections={selections} effects={effects} restores={restores}");
            Check(selections == (area ? 1 : 0) && effects == selections && restores == (area && Patched ? 2 : 0)
                && Verb_MeleeAttackCE.LastAttackVerb == previous, "Swing counts or leaked context");
            foreach (var pair in victims)
            {
                var h = pair.Value;
                int wanted = h.role == "primary" || area && h.role == "secondary" ? 1 : 0;
                bool dead = ((Pawn)pair.Key).Dead;
                Log.Message($"QA hit {mode} {h.role} selected={h.selected} rolls={h.rolls} logs={h.logs} ce={h.callbacks} cuts={h.cuts} emp={h.emp} stun={h.stun} context={h.context} conversions={h.conversions} natural={h.natural} dead={dead}");
                Check(h.selected == (area && h.role == "secondary" ? 1 : 0)
                    && h.rolls == (area ? wanted : 0) && h.logs == h.rolls
                    && h.callbacks == (Patched ? wanted : 0) && h.cuts == wanted && h.context
                    && h.conversions == (Patched ? wanted : 0) && h.emp <= wanted
                    && (h.emp == (mode == "hybrid" ? 0 : wanted) || dead && area)
                    && h.stun == (mode == "single" ? wanted : 0),
                    "Hit mismatch " + mode + "/" + h.role);
            }
        }
        finally
        {
            active = null;
            current = null;
            primary = null;
            previous = null;
            foreach (Pawn pawn in victims.Keys)
                if (pawn.Spawned) pawn.DeSpawn();
            victims.Clear();
        }
    }

    internal static void Run(Pawn caster)
    {
        var sword = (ThingWithComps)ThingMaker.MakeThing(ThingDef.Named(Single));
        sword.TryGetComp<CompQuality>().SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
        caster.equipment.AddEquipment(sword);
        Verify(sword, caster.equipment.PrimaryEq.AllVerbs, ("Cut", 15, 0.1f, 150, 30));
        foreach (string name in new[] { Wide, Single })
        {
            var old = caster.equipment.Primary;
            var switcher = caster.health.hediffSet.hediffs.Single(h => h.def.defName == "KT_ChainSword_hediff")
                .TryGetComp<HediffComp_WeaponSwitcher>();
            AccessTools.DeclaredMethod(typeof(HediffComp_WeaponSwitcher), "SwitchToWeapon")
                .Invoke(switcher, new object[] { ThingDef.Named(name) });
            var weapon = caster.equipment.Primary;
            Check(old.Destroyed && weapon.def.defName == name && weapon.TryGetComp<CompQuality>().Quality == QualityCategory.Normal
                && caster.equipment.AllEquipmentListForReading.Count == 1
                && !caster.inventory.innerContainer.Any(t => t.def.defName == Single || t.def.defName == Wide)
                && caster.health.hediffSet.hediffs.Count(h => h.def.defName == "KT_ChainSword_hediff") == 1,
                "Invalid switch " + name);
            Log.Message($"QA switch {old.def} to={weapon.def} quality={weapon.TryGetComp<CompQuality>().Quality} destroyed={old.Destroyed}");
            var verbs = caster.equipment.PrimaryEq.AllVerbs;
            if (name == Wide)
                Verify(weapon, verbs, (Yellow, 240, 1, 85, 45), ("Cut", 100, 0.7f, 60, 26));
            else
                Verify(weapon, verbs, ("Cut", 15, 0.1f, 150, 30));
            // The baseline single-cut tool lacks CE penetration fields.
            if (name == Wide || Patched) Swing(caster, name == Wide ? "area" : "single");
        }
        if (Patched)
        {
            caster.equipment.DestroyAllEquipment();
            var rifle = (ThingWithComps)ThingMaker.MakeThing(ThingDef.Named("KT_101Rifle"));
            rifle.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
            caster.equipment.AddEquipment(rifle);
            var magazine = rifle.TryGetComp<CompAmmoUser>();
            var ranged = caster.equipment.PrimaryEq.PrimaryVerb;
            magazine.CurMagCount = 2;
            Swing(caster, "hybrid");
            Log.Message($"QA hybrid {rifle.def} before=2 after={magazine.CurMagCount} shot={ranged.verbProps.defaultProjectile}");
            Check(magazine.CurMagCount == 2 && caster.equipment.PrimaryEq.PrimaryVerb == ranged
                && ranged.verbProps.defaultProjectile.defName == "KT_Bullet_101Rifle", "Hybrid spent a round or lost primary");
        }
        Log.Message("QA gear complete");
    }
}
