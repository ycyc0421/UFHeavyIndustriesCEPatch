using System;
using System.Collections.Generic;
using System.Reflection;
using CombatExtended;
using CombatExtended.AI;
using HarmonyLib;
using RimWorld;
using SRA;
using Verse;

namespace UFHI.Arms;

// Retain the original Thing class and all its extensions. This type marks only
// the projectile properties selected by the Arms XML, including non-gun rounds.
public sealed class NativeRound : ProjectilePropertiesCE
{
    private (float sharp, float blunt)? original;

    internal void ScalePenetration(float multiplier)
    {
        original ??= (armorPenetrationSharp, armorPenetrationBlunt);
        armorPenetrationSharp = original.Value.sharp * multiplier;
        armorPenetrationBlunt = original.Value.blunt * multiplier;
    }
}

public sealed class ArmsMod : Mod
{
    public ArmsMod(ModContentPack content) : base(content)
    {
        // Register before AmmoInjector scans sellable and generatable weapons.
        CombatExtended.Compatibility.Patches.UsedAmmoCallbacks.Add(Supplies);
        new Harmony("rimdev.ufhi.ce17.arms").PatchAll(typeof(ArmsMod).Assembly);
    }

    private const string Prefix = "UFHI_Arms_";

    private static bool Owns(AmmoSetDef set) =>
        set?.defName?.StartsWith(Prefix, StringComparison.Ordinal) == true &&
        set.ammoTypes?.Count == 1 && set.ammoTypes[0].projectile?.projectile is NativeRound;

    internal static bool Owns(CompAmmoUser ammo)
    {
        var set = ammo?.Props.ammoSet;
        if (!Owns(set) || ammo.turret != null || ammo.CurAmmoSet != set)
            return false;

        var def = ammo.parent.def;
        return set.defName.Length == Prefix.Length + def.defName.Length &&
            set.defName.EndsWith(def.defName, StringComparison.Ordinal) &&
            def.Verbs.Count == 1 && set.ammoTypes[0].projectile == def.Verbs[0].defaultProjectile;
    }

    private static IEnumerable<ThingDef> Supplies()
    {
        foreach (var set in DefDatabase<AmmoSetDef>.AllDefsListForReading)
            if (Owns(set))
                foreach (var link in set.ammoTypes)
                    yield return link.ammo;
    }
}

[HarmonyPatch]
internal static class Magazine
{
    private static CompAmmoUser For(Verb verb)
    {
        if (!verb.CasterIsPawn || verb.verbProps?.defaultProjectile?.projectile is not NativeRound)
            return null;

        var ammo = verb.EquipmentSource?.GetComp<CompAmmoUser>();
        return ArmsMod.Owns(ammo) && ammo.CompEquippable?.PrimaryVerb == verb &&
            ammo.Wielder == verb.CasterPawn ? ammo : null;
    }

    private static bool ChangingEquipment(Pawn pawn) =>
        pawn.CurJobDef == CE_JobDefOf.ReloadWeapon || pawn.CurJobDef == CE_JobDefOf.EquipFromInventory ||
        pawn.CurJobDef == JobDefOf.TakeInventory;

    private static void Reload(CompAmmoUser ammo)
    {
        var pawn = ammo.Wielder;
        // AttackOpportunistic owns its reload toil and restores the old gun on exit.
        if (pawn?.Spawned == true && pawn.equipment?.Primary == ammo.parent &&
            pawn.jobs?.curDriver is not IJobDriver_Tactical && !ChangingEquipment(pawn))
            ammo.TryStartReload();
    }

    // SRA implements its own TryCastShot; sustained fire inherits that exact
    // implementation. Neither branch calls the other. Do not hook Launch or
    // Impact: spawned children, riders and beam path hits are not extra shots.
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(Verb_Shoot), "TryCastShot");
        yield return AccessTools.DeclaredMethod(typeof(Verb_ShootWithOffset), "TryCastShot");
    }

    private static bool Prefix(Verb __instance, out CompAmmoUser __state)
    {
        __state = For(__instance);
        if (__state == null)
            return true;

        // All Arms magazines are positive-sized. Never reserve a loose round
        // from inventory before a native attempt that may fail its LOS check.
        return __state.Wielder?.equipment?.Primary == __state.parent &&
            __state.HasMagazine && __state.TryPrepareShot();
    }

    private static void Postfix(CompAmmoUser __state, bool __result, bool __runOriginal)
    {
        if (__state == null || !__runOriginal || !__result)
            return;

        __state.Notify_ShotFired();
        if (__state.EmptyMagazine)
            Reload(__state);
    }

    // CE inserts this gate after CanHitTarget and before warmup. Its own
    // CheckReload passes native verbs through without consulting the manager.
    [HarmonyPatch]
    private static class BeforeWarmup
    {
        private static MethodBase TargetMethod()
        {
            var type = typeof(CompAmmoUser).Assembly.GetType(
                "CombatExtended.HarmonyCE.Harmony_Verb_TryStartCastOn", true);
            return AccessTools.DeclaredMethod(type, "CheckReload");
        }

        // CE names the first argument __instance even though CheckReload is static.
        private static void Postfix(Verb __0, LocalTargetInfo castTarg, LocalTargetInfo destTarg, ref bool __result)
        {
            if (!__result || __0 is not Verb_Shoot verb || For(verb) is not { } ammo)
                return;

            var pawn = verb.CasterPawn;
            if (pawn.equipment?.Primary != ammo.parent || (ammo.EmptyMagazine && ChangingEquipment(pawn)))
            {
                __result = false;
                return;
            }

            // CompReload and CompOpportunisticSwitch require both inventory and faction.
            if (pawn.Faction != null && ammo.CompInventory != null &&
                pawn.GetTacticalManager()?.TryStartCastChecks(verb, castTarg, destTarg) == false)
            {
                __result = false;
                return;
            }

            if (ammo.CanBeFiredNow)
                return;
            __result = false;
            Reload(ammo);
        }
    }

    // An existing save may have no CompAmmoUser fields, or have been written
    // with ammunition disabled. Restore the single link, never grant a refill.
    [HarmonyPatch(typeof(CompAmmoUser))]
    private static class RestoreLink
    {
        // CurrentAmmo hides the saved link while physical ammunition is disabled.
        private static readonly AccessTools.FieldRef<CompAmmoUser, AmmoDef> SavedAmmo =
            AccessTools.FieldRefAccess<CompAmmoUser, AmmoDef>("currentAmmoInt");

        [HarmonyPostfix, HarmonyPatch(nameof(CompAmmoUser.PostExposeData))]
        private static void AfterLoad(CompAmmoUser __instance)
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                Link(__instance);
        }

        [HarmonyPostfix, HarmonyPatch(nameof(CompAmmoUser.Initialize))]
        private static void Link(CompAmmoUser __instance)
        {
            if (!ArmsMod.Owns(__instance))
                return;

            // A legacy M-26 can still fire or unload its old 50 mm shells.
            // Only newly loaded shells should become the heavier 81 mm HE.
            var supply = __instance.CurAmmoSet.ammoTypes[0].ammo;
            if (__instance.parent.def.defName != "KT_Rumbler" ||
                SavedAmmo(__instance)?.defName != "Ammo_50mmType89MortarShell_HE" ||
                !__instance.LoadedMagazine)
                __instance.CurrentAmmo = supply;
            __instance.SelectedAmmo = supply;
        }
    }
}

// SRA destroys linked items after detaching them. CE still needs the holder
// to return loaded rounds, so unload the MG before the switch begins.
[HarmonyPatch(typeof(HediffComp_WeaponSwitcher), "RemoveOldWeapons")]
internal static class SealMagazine
{
    private static void Prefix(HediffComp_WeaponSwitcher __instance)
    {
        var gun = DefDatabase<ThingDef>.GetNamed("KT_SealMG");
        if (!__instance.LinkedWeapons.Contains(gun))
            return;

        var pawn = __instance.Pawn;
        if (pawn.equipment?.Primary?.def == gun)
            Unload(pawn.equipment.Primary, pawn);
        if (pawn.inventory != null)
            foreach (var item in new List<Thing>(pawn.inventory.innerContainer))
                if (item.def == gun)
                    Unload(item, pawn);
    }

    private static void Unload(Thing gun, Pawn pawn)
    {
        var ammo = gun.TryGetComp<CompAmmoUser>();
        if (ArmsMod.Owns(ammo) && ammo.Holder == pawn && ammo.UseAmmo && ammo.LoadedMagazine)
            ammo.TryUnload(forceUnload: true);
    }
}
