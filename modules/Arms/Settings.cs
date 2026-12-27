using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KT_Setting;
using SRA;
using Verse;

namespace UFHI.Arms;

// UFHI writes the base projectile fields using a snapshot keyed by projectile.
// Mirror that same selection and use the original stage values on every change.
[HarmonyPatch]
internal static class Settings
{
    private static readonly Dictionary<MultiExplosionProperties, (int damage, float ap, float radius)>
        Stages = new();
    private static readonly AccessTools.FieldRef<ProjectileProperties, int> Damage =
        AccessTools.FieldRefAccess<ProjectileProperties, int>("damageAmountBase");
    private static readonly AccessTools.FieldRef<ProjectileProperties, float> Penetration =
        AccessTools.FieldRefAccess<ProjectileProperties, float>("armorPenetrationBase");
    private static (NativeRound round, int damage, float ap) tracker;
    private static (float damage, float ap, float radius) splinter = (1f, 1f, 1f);

    private static MethodBase TargetMethod()
    {
        var type = typeof(Settings_Main).Assembly.GetType("KT_Setting.SimpleClass+Ado", true);
        return AccessTools.DeclaredMethod(type, "Doing");
    }

    private static void Postfix()
    {
        var settings = Settings_Main.Instance.Settings_KT;
        splinter = (1f, 1f, 1f);
        foreach (var entry in settings.dictionary_Weapon_Damage_KT.Values)
        {
            var def = entry.projectile;
            if (def.projectile is not NativeRound round)
                continue;

            round.ScalePenetration(settings.Weapon_Patch6_KT);
            if (def.defName == "KT_SniperII_Bullet")
                ScaleTracker(def, settings);
            if (def.defName == "KT_WLL_Bullet")
                splinter = (settings.Weapon_Patch5_KT, settings.Weapon_Patch6_KT, settings.Weapon_Patch7_KT);
            if (def.GetModExtension<MultiExplosiveExtension>() is { } payload)
                Apply(payload.multiexplosions, settings);
            if (def.GetModExtension<MultiExplosive_BeamExtension>() is { } beam)
                Apply(beam.MultiExplosive_Beams, settings);
        }
    }

    // UFHI snapshots only the default projectile. Use the same unscaled
    // fields for the second mode without adding entries to its dictionary.
    private static void ScaleTracker(ThingDef primary, Settings_KT settings)
    {
        const string alternate = "KT_SniperII_track_Bullet";
        if (settings.dictionary_Weapon_Damage_KT.ContainsKey(alternate))
            return;

        var gun = DefDatabase<ThingDef>.GetNamedSilentFail("KT_SniperII");
        if (gun?.Verbs.Count != 1 || gun.Verbs[0] is not VerbProperties_SRAMultiProjectile verb ||
            verb.defaultProjectile != primary)
            return;
        var mode = verb.alternativeProjectiles?.Find(item => item.projectile?.defName == alternate);
        if (mode?.projectile.projectile is not NativeRound round)
            return;

        if (tracker.round != round)
            tracker = (round, Damage(round), Penetration(round));
        Damage(round) = (int)(tracker.damage * settings.Weapon_Patch5_KT);
        Penetration(round) = tracker.ap * settings.Weapon_Patch6_KT;
        round.ScalePenetration(settings.Weapon_Patch6_KT);
    }

    // KTLM shares this ThingDef. Pass the WLL's scaled values into the
    // original call before UFHI charges a shield or creates the explosion.
    [HarmonyPatch(typeof(GenExplosion), nameof(GenExplosion.DoExplosion))]
    private static class Splinter
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(ThingDef weapon, ThingDef projectile, DamageDef damType,
            ref int damAmount, ref float armorPenetration, ref float radius)
        {
            if (!Blast.IsSplinter(weapon, projectile, damType))
                return;
            damAmount = (int)(damAmount * splinter.damage);
            armorPenetration = 10f * splinter.ap;
            radius *= splinter.radius;
        }
    }

    private static void Apply(IEnumerable<MultiExplosionProperties> stages, Settings_KT settings)
    {
        foreach (var stage in stages)
        {
            if (stage.damageDef?.defName is null or "ToxGas" or "EMP" or "Stun")
                continue;
            if (!Stages.TryGetValue(stage, out var basis))
            {
                basis = (stage.damageAmount, stage.armorPenetration, stage.radius);
                Stages.Add(stage, basis);
            }
            stage.damageAmount = (int)(basis.damage * settings.Weapon_Patch5_KT);
            stage.armorPenetration = basis.ap * settings.Weapon_Patch6_KT;
            stage.radius = basis.radius * settings.Weapon_Patch7_KT;
        }
    }
}
