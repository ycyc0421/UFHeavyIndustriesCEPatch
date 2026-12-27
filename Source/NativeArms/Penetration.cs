using System.Collections.Generic;
using System.Reflection;
using CombatExtended;
using HarmonyLib;
using KT_Setting;
using RimWorld;
using SRA;
using Verse;

namespace UFHICE.NativeArms;

// This is the data attached to the existing projectile, never a second projectile.
public sealed class NativeShot : ProjectilePropertiesCE
{
    private float? sharp;
    private float? blunt;

    internal void Apply(float multiplier)
    {
        sharp ??= armorPenetrationSharp;
        blunt ??= armorPenetrationBlunt;
        armorPenetrationSharp = sharp.Value * multiplier;
        armorPenetrationBlunt = blunt.Value * multiplier;
    }
}

// UFHI updates vanilla projectile data from its original values on each settings
// change. MultiExplosive instead reads its own per-stage fields, even on children.
[HarmonyPatch]
internal static class SettingsBridge
{
    private static readonly Dictionary<MultiExplosionProperties, (int Damage, float Pen, float Radius)> initial = new();

    static MethodBase TargetMethod() =>
        AccessTools.DeclaredMethod(typeof(Settings_Main).Assembly.GetType("KT_Setting.SimpleClass+Ado", true), "Doing");

    static void Postfix()
    {
        var settings = Settings_Main.Instance.Settings_KT;
        foreach (var entry in settings.dictionary_Weapon_Damage_KT.Values)
        {
            var projectile = entry.projectile;
            if (projectile?.projectile is not NativeShot props) continue;
            props.Apply(settings.Weapon_Patch6_KT);
            var effects = projectile.GetModExtension<MultiExplosiveExtension>();
            if (effects == null) continue;
            ApplyStages(effects, settings);
            foreach (var launch in effects.bulletLaunches)
            {
                if (launch.projectileDef?.projectile is not NativeShot fragment) continue;
                fragment.Apply(settings.Weapon_Patch6_KT);
                var child = launch.projectileDef.GetModExtension<MultiExplosiveExtension>();
                if (child != null) ApplyStages(child, settings);
            }
        }
    }

    private static void ApplyStages(MultiExplosiveExtension effects, Settings_KT settings)
    {
        foreach (var stage in effects.multiexplosions)
        {
            // Leave EMP, its hostile filter and CE's own electrical follow-up alone.
            if (stage.damageDef?.defName != "KTBLUEBomb") continue;
            if (!initial.TryGetValue(stage, out var basis))
            {
                basis = (stage.damageAmount, stage.armorPenetration, stage.radius);
                initial.Add(stage, basis);
            }
            stage.damageAmount = (int)(basis.Damage * settings.Weapon_Patch5_KT);
            stage.armorPenetration = basis.Pen * settings.Weapon_Patch6_KT;
            stage.radius = basis.Radius * settings.Weapon_Patch7_KT;
        }
    }
}

// Vanilla Bullet passes the gun as DamageInfo.Weapon. CE needs the projectile
// for its own blunt conversion. Only change CE's local by-value argument, and
// restore attribution on the returned damage without changing partial-pen nulls.
[HarmonyPatch(typeof(ArmorUtilityCE), "GetDeflectDamageInfo")]
internal static class Deflection
{
    internal static readonly AccessTools.StructFieldRef<DamageInfo, ThingDef> Weapon =
        AccessTools.StructFieldRefAccess<DamageInfo, ThingDef>("weaponInt");

    static void Prefix(ref DamageInfo dinfo, out ThingDef __state)
    {
        __state = null;
        if (dinfo.Tool != null || dinfo.Def?.armorCategory != DamageArmorCategoryDefOf.Sharp || dinfo.Weapon == null
            || dinfo.Weapon.projectile != null) return;
        var verbs = dinfo.Weapon.Verbs;
        if (verbs == null || verbs.Count != 1) return;
        var projectile = verbs[0].defaultProjectile;
        // Only direct bullets lack an explosion record. Never infer a multi-stage
        // payload from the launcher's primary verb.
        if (projectile?.projectile is not NativeShot props || props.damageDef != dinfo.Def ||
            !typeof(Bullet).IsAssignableFrom(projectile.thingClass)) return;

        __state = dinfo.Weapon;
        Weapon(ref dinfo) = projectile;
    }

    static void Postfix(ref DamageInfo __result, ThingDef __state)
    {
        if (__state != null && __result.Weapon == __state.Verbs[0].defaultProjectile)
            Weapon(ref __result) = __state;
    }
}
