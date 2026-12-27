using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using CombatExtended;
using HarmonyLib;
using KT_Setting;
using RimWorld;
using SRA;
using Verse;

namespace UFHI.Turrets;

[HarmonyPatch]
internal static class TurretSettings
{
    private static readonly AccessTools.FieldRef<ProjectileProperties, int> Damage =
        AccessTools.FieldRefAccess<ProjectileProperties, int>("damageAmountBase");
    private static readonly AccessTools.FieldRef<ProjectileProperties, float> Pen =
        AccessTools.FieldRefAccess<ProjectileProperties, float>("armorPenetrationBase");

    private static readonly Dictionary<TurretProjectileProperties, (int damage, float ap, float radius,
        float sharp, float blunt)> Rounds = new();
    private static readonly Dictionary<MultiExplosionProperties, (int damage, float ap, float radius)> Stages = new();

    internal static float PenFactor { get; private set; } = 1f;
    internal static float DamageFactor { get; private set; } = 1f;
    internal static float RadiusFactor { get; private set; } = 1f;

    private static MethodBase TargetMethod() => AccessTools.DeclaredMethod(
        typeof(Settings_Main).Assembly.GetType("KT_Setting.SimpleClass+Ado", true), "Doing");

    // Static startup order varies. Called once after PatchAll and after each
    // upstream Doing. The upstream dictionary always holds unscaled defaults.
    [HarmonyPostfix]
    internal static void Sync()
    {
        var settings = Settings_Main.Instance?.Settings_KT;
        if (settings?.dictionary_Weapon_Damage_KT is not { Count: > 0 } defaults)
            return;
        if (Rounds.Count == 0)
        {
            foreach (var gun in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (gun.weaponTags?.Contains("KT_weapon") != true)
                    continue;
                foreach (var verb in gun.Verbs)
                {
                    var primary = verb.defaultProjectile;
                    if (primary?.projectile is not TurretProjectileProperties ||
                        !defaults.TryGetValue(primary.defName, out var basis))
                        continue;
                    Remember(primary, basis);
                    Remember(gun.GetModExtension<ModExtension_CoaxialWeapon>()?.projectile);
                    if (verb is VerbProperties_SRAMultiProjectile { alternativeProjectiles: { } modes })
                        foreach (var mode in modes)
                            Remember(mode.projectile);
                }
            }
        }

        DamageFactor = settings.Weapon_Patch5_KT;
        PenFactor = settings.Weapon_Patch6_KT;
        RadiusFactor = settings.Weapon_Patch7_KT;
        foreach (var (props, basis) in Rounds)
        {
            Damage(props) = (int)(basis.damage * DamageFactor);
            if (basis.ap >= 0f)
                Pen(props) = basis.ap * PenFactor;
            props.explosionRadius = basis.radius * RadiusFactor;
            props.armorPenetrationSharp = basis.sharp * PenFactor;
            props.armorPenetrationBlunt = basis.blunt * PenFactor;
        }
        foreach (var (stage, basis) in Stages)
        {
            stage.damageAmount = (int)(basis.damage * DamageFactor);
            stage.armorPenetration = basis.ap * PenFactor;
            stage.radius = basis.radius * RadiusFactor;
        }
    }

    private static void Remember(ThingDef def, WeaponAndAmount basis = null)
    {
        // The marker also stops recursion at both shared submunitions.
        if (def?.projectile is not TurretProjectileProperties props || Rounds.ContainsKey(props))
            return;
        Rounds.Add(props, (basis?.amount ?? Damage(props), basis?.armorPenetrationBase ?? Pen(props),
            basis?.explosionRadius ?? props.explosionRadius, props.armorPenetrationSharp, props.armorPenetrationBlunt));
        if (def.GetModExtension<MultiExplosiveExtension>() is { } payload)
        {
            RememberStages(payload.multiexplosions);
            if (payload.bulletLaunches != null)
                foreach (var launch in payload.bulletLaunches)
                    Remember(launch.projectileDef);
        }
        if (def.GetModExtension<MultiExplosive_BeamExtension>() is { } beam)
            RememberStages(beam.MultiExplosive_Beams);
    }

    private static void RememberStages(IEnumerable<MultiExplosionProperties> stages)
    {
        if (stages == null)
            return;
        foreach (var stage in stages)
        {
            if (stage.damageAmount <= 0 || stage.damageDef == null ||
                stage.damageDef == DamageDefOf.Stun || stage.damageDef == DamageDefOf.EMP)
                continue;
            float ap = stage.damageDef.armorCategory?.armorRatingStat == StatDefOf.ArmorRating_Blunt
                ? stage.damageAmount * 0.4f : stage.armorPenetration;
            Stages[stage] = (stage.damageAmount, ap, stage.radius);
        }
    }
}

// CE normally infers AP for every explosive from damage alone. Keep the
// actual radius line, but use CE's two-channel readout for calibrated rounds.
[HarmonyPatch(typeof(AmmoUtility), nameof(AmmoUtility.GetProjectileReadout))]
internal static class TurretReadout
{
    private static float InferredBlastRadius(ProjectileProperties props) =>
        props is TurretProjectileProperties { armorPenetrationBlunt: > 0f } ? 0f : props.explosionRadius;

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var radius = AccessTools.Field(typeof(ProjectileProperties), nameof(ProjectileProperties.explosionRadius));
        var pressure = AccessTools.Method(typeof(AmmoUtility), nameof(AmmoUtility.GetExplosionArmorPenetration),
            new[] { typeof(ProjectileProperties) });
        int read = -1;
        for (int i = 0; i < code.Count; i++)
        {
            if (code[i].LoadsField(radius))
                read = i;
            if (read >= 0 && code[i].Calls(pressure))
            {
                code[read].opcode = OpCodes.Call;
                code[read].operand = AccessTools.Method(typeof(TurretReadout), nameof(InferredBlastRadius));
                break;
            }
        }
        return code;
    }
}
