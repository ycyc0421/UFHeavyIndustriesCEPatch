using System;
using System.Collections.Generic;
using System.Reflection;
using CombatExtended;
using CombatExtended.AI;
using HarmonyLib;
using RimWorld;
using Verse;

namespace UFHICE.NativeArms;

// Keep the original verb, including SRA's independent TryCastShot implementation.
// Only shots carrying BOTH of our markers enter the magazine bridge.
public sealed class Magazine : CompProperties_AmmoUser { }

public sealed class NativeArmsMod : Mod
{
    public NativeArmsMod(ModContentPack content) : base(content)
    {
        // Some UFHI guns are neither generated nor sold. CE's normal weapon
        // scan can miss those even though the player can obtain them.
        CombatExtended.Compatibility.Patches.UsedAmmoCallbacks.Add(UsedAmmo);
        new Harmony("rimdev.ufhi.ce17.nativearms").PatchAll(typeof(NativeArmsMod).Assembly);
    }

    private static IEnumerable<ThingDef> UsedAmmo()
    {
        foreach (var set in DefDatabase<AmmoSetDef>.AllDefsListForReading)
        {
            if (!set.defName.StartsWith("UFHICE_Set_KT_", StringComparison.Ordinal)) continue;
            foreach (var link in set.ammoTypes)
                if (link.projectile?.projectile is NativeShot) yield return link.ammo;
        }
    }
}

internal static class Feed
{
    internal static CompAmmoUser For(Verb verb)
    {
        if (verb.verbProps?.defaultProjectile?.projectile is not NativeShot || !verb.CasterIsPawn)
            return null;

        var ammo = verb.EquipmentSource?.TryGetComp<CompAmmoUser>();
        if (ammo?.Props is not Magazine || ammo.CompEquippable?.PrimaryVerb != verb)
            return null;
        return ammo;
    }

    internal static bool Busy(Pawn pawn) =>
        pawn.jobs?.curDriver is IJobDriver_Tactical || pawn.CurJobDef == CE_JobDefOf.ReloadWeapon ||
        pawn.CurJobDef == CE_JobDefOf.EquipFromInventory || pawn.CurJobDef == JobDefOf.TakeInventory;

    // CompReload stows a dry gun when it cannot switch. Preserve CE's feedback
    // and nearby pickup path in that case, and never issue jobs from this query.
    internal static bool CanReloadOrSwitch(CompAmmoUser ammo, Pawn pawn)
    {
        if (!ammo.UseAmmo || ammo.HasAmmo) return true;
        if (pawn.Faction == null || ammo.parent.def.weaponTags.Contains("NoSwitch") ||
            (DebugSettings.godMode && (pawn.IsColonistPlayerControlled || pawn.IsColonyMech))) return false;
        return ammo.CompInventory?.TryFindViableWeapon(out _, useAOE: !pawn.Faction.IsPlayer) == true;
    }

    internal static void Reload(CompAmmoUser ammo)
    {
        // TryStartReload owns both reloads and CE's out-of-ammo policy. That
        // policy can immediately stow the gun, or start a pickup/equip job.
        var pawn = ammo.Wielder;
        if (pawn?.Spawned != true || pawn.equipment?.Primary != ammo.parent || Busy(pawn)) return;
        ammo.TryStartReload();
    }
}

// Pawn.TryGetAttackVerb checks availability before it can reach CE's cast gate.
[HarmonyPatch(typeof(Verb_LaunchProjectile), nameof(Verb_LaunchProjectile.Available))]
internal static class Availability
{
    static void Postfix(Verb_LaunchProjectile __instance, ref bool __result)
    {
        if (!__result) return;
        var ammo = Feed.For(__instance);
        if (ammo == null) return;
        var pawn = __instance.CasterPawn;
        if (pawn.equipment?.Primary != ammo.parent)
        {
            __result = false;
            return;
        }
        if (ammo.CanBeFiredNow) return;
        if (__instance.state == VerbState.Bursting || Feed.Busy(pawn))
        {
            __result = false;
            return;
        }
        __result = Feed.CanReloadOrSwitch(ammo, pawn);
        if (__instance.WarmingUp || (!__result && pawn.CurJobDef == JobDefOf.AttackStatic))
        {
            __result = false;
            Feed.Reload(ammo);
        }
    }
}

// CE injects CheckReload after CanHitTarget and before warmup. It handles
// Verb_ShootCE itself. Arms handles its own, disjoint projectile marker here.
[HarmonyPatch("CombatExtended.HarmonyCE.Harmony_Verb_TryStartCastOn", "CheckReload")]
internal static class StartCast
{
    // CheckReload is static and names its first parameter __instance.
    static void Postfix(Verb __0, LocalTargetInfo castTarg, LocalTargetInfo destTarg, ref bool __result)
    {
        if (!__result || __0 is not Verb_Shoot verb || Feed.For(verb) is not { } ammo) return;
        var pawn = verb.CasterPawn;
        if (pawn.equipment?.Primary != ammo.parent || (ammo.EmptyMagazine && Feed.Busy(pawn)))
        {
            __result = false;
            return;
        }

        if ((ammo.CanBeFiredNow || Feed.CanReloadOrSwitch(ammo, pawn)) &&
            pawn.Faction != null && ammo.CompInventory != null &&
            pawn.GetTacticalManager()?.TryStartCastChecks(verb, castTarg, destTarg) == false)
        {
            // A tactical component already took responsibility for this cast.
            __result = false;
            return;
        }

        if (ammo.CanBeFiredNow) return;
        __result = false;
        Feed.Reload(ammo);
    }
}

[HarmonyPatch]
internal static class Fire
{
    static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(Verb_Shoot), "TryCastShot");
        yield return AccessTools.DeclaredMethod(typeof(SRA.Verb_ShootWithOffset), "TryCastShot");
    }

    static bool Prefix(Verb __instance, out CompAmmoUser __state)
    {
        __state = Feed.For(__instance);
        return __state == null || (__state.Wielder?.equipment?.Primary == __state.parent &&
            __state.HasMagazine && __state.TryPrepareShot());
    }

    static void Postfix(bool __result, bool __runOriginal, CompAmmoUser __state)
    {
        if (!__runOriginal || !__result || __state == null) return;
        __state.Notify_ShotFired(1);
        if (__state.EmptyMagazine) Feed.Reload(__state);
    }
}

// Guns made with ammo disabled and old UFHI saves can lack both ammo fields.
// Only restore the single allowed identity, never add rounds.
[HarmonyPatch(typeof(CompAmmoUser))]
internal static class ExistingGuns
{
    [HarmonyPostfix, HarmonyPatch(nameof(CompAmmoUser.Initialize))]
    static void Initialize(CompAmmoUser __instance)
    {
        if (__instance.Props is not Magazine || __instance.CurAmmoSet?.ammoTypes?.Count != 1) return;
        var ammo = __instance.CurAmmoSet.ammoTypes[0].ammo;
        __instance.CurrentAmmo = ammo;
        if (__instance.SelectedAmmo != ammo) __instance.SelectedAmmo = ammo;
    }

    [HarmonyPostfix, HarmonyPatch(nameof(CompAmmoUser.PostExposeData))]
    static void Restore(CompAmmoUser __instance)
    {
        if (Scribe.mode == LoadSaveMode.PostLoadInit) Initialize(__instance);
    }
}

// SRA destroys linked items during a mode change. Unload through CE while
// the old weapon still has a holder. Do not give the new mode a free refill.
[HarmonyPatch(typeof(SRA.HediffComp_WeaponSwitcher), "RemoveOldWeapons")]
internal static class SwitchMode
{
    static void Prefix(SRA.HediffComp_WeaponSwitcher __instance)
    {
        void Unload(Thing item)
        {
            if (item == null || !__instance.LinkedWeapons.Contains(item.def)) return;
            var ammo = item.TryGetComp<CompAmmoUser>();
            if (ammo?.Props is Magazine && ammo.UseAmmo && ammo.LoadedMagazine)
                ammo.TryUnload(forceUnload: true);
        }

        var pawn = __instance.Pawn;
        Unload(pawn.equipment?.Primary);
        if (pawn.inventory == null) return;
        foreach (var item in new List<Thing>(pawn.inventory.innerContainer)) Unload(item);
    }
}
