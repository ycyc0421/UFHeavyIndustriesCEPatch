using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using UnityEngine;
using Verse;

namespace UFHI.Turrets;

// ProjectileCE and Projectile are siblings. Widen just the projectile locals
// in SRA's two air-defense methods. SRA still selects targets, turns the head,
// supplies the irradiation increment and emits its own sparks, sound and beam.
[HarmonyPatch]
internal static class LaserAds
{
    private static readonly Func<ProjectileCE, Faction, bool> ReturnedBy =
        GenTypes.GetTypeInAnyAssembly("UFHI.Shields.ReturnFlight")
            ?.GetMethod("ReturnedBy", BindingFlags.Static | BindingFlags.Public,
                null, new[] { typeof(ProjectileCE), typeof(Faction) }, null)
            ?.CreateDelegate<Func<ProjectileCE, Faction, bool>>();

    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(CompLaserADS), "TryFindTarget_AntiAir");
        yield return AccessTools.DeclaredMethod(typeof(CompLaserADS), "ProcessAntiAirTick");
    }

    private static Thing Candidate(Thing thing, CompLaserADS laser)
    {
        if (thing is Projectile)
            return thing;
        if (laser.parent.def.defName != "KT_LaserADSTurret" ||
            thing is not ProjectileCE { landed: false, Spawned: true, Destroyed: false } shell ||
            !shell.def.projectile.flyOverhead || shell is ProjectileCE_Flare)
            return null;
        // This gate runs both during acquisition and before each irradiation.
        // Other factions' returns keep SRA's usual launcher and hostility checks.
        if (ReturnedBy?.Invoke(shell, laser.parent.Faction) == true)
        {
            if (laser.currentTarget == shell)
                laser.ResetTarget();
            return null;
        }
        if (shell.launcher == null && shell.LauncherFaction != null &&
            !shell.LauncherFaction.HostileTo(laser.parent.Faction))
            return null;
        return shell;
    }

    private static Thing Launcher(Thing thing) =>
        thing is ProjectileCE shell ? shell.launcher : ((Projectile)thing).Launcher;

    // CE may carry the entire payload on comps with no carrier DamageDef.
    private static bool CanMeasure(ProjectileProperties props) =>
        props.damageDef != null || props is ProjectilePropertiesCE;

    private static int Damage(Thing thing)
    {
        if (thing is not ProjectileCE shell)
            return thing.def.projectile.damageDef != null ? ((Projectile)thing).DamageAmount : 0;

        var props = shell.def.projectile;
        float threat = Payload(shell.DamageDef, props.damageDef != null ? shell.DamageAmount : 0f, props.explosionRadius,
            props.postExplosionGasType);
        var secondary = shell.def.GetCompProperties<CompProperties_ExplosiveCE>();
        if (secondary is { explosiveRadius: > 0f })
        {
            float amount = secondary.damageAmountBase < 0
                ? secondary.explosiveDamageType.defaultDamage : secondary.damageAmountBase;
            threat += Payload(secondary.explosiveDamageType, amount, secondary.explosiveRadius,
                secondary.postExplosionGasType);
        }
        // A height-fuzed round's carrier is zero-damage smoke. Count its actual
        // fragment load, including when the carrier has no damaging blast.
        var fragments = shell.def.GetCompProperties<CompProperties_Fragments>()?.fragments;
        if (fragments != null)
            foreach (var fragment in fragments)
                if (fragment.count > 0 && fragment.thingDef?.projectile is { damageDef: not null } frag)
                    threat += fragment.count * Mathf.Max(0, frag.GetDamageAmount(null));
        return threat > 0f ? Mathf.CeilToInt(threat) : -1;
    }

    private static float Payload(DamageDef damage, float amount, float radius, GasType? gas)
    {
        // Toxic and deadlife shells deploy a separate gas emitter. Give them
        // a fixed threat floor independent of the player's chosen threshold.
        if (damage?.defName is "ToxGas" or "DeadlifeDust" || gas is GasType.ToxGas or GasType.DeadlifeDust)
            return Mathf.Max(20f, amount);
        if (damage == null || damage == DamageDefOf.Smoke || damage == DamageDefOf.Extinguish)
            return 0f;
        if (damage.defName is "PrometheumFlame" or "Flame")
            return amount * Mathf.Max(1f, radius);
        return Mathf.Max(0f, amount);
    }

    private static Quaternion Rotation(Thing thing) =>
        thing is ProjectileCE shell ? shell.ExactRotation : ((Projectile)thing).ExactRotation;

    // The SRA map manager keys progress by Verse.Projectile. Use the actual CE
    // object as a weak key for shared contributions from multiple lasers.
    private static readonly ConditionalWeakTable<ProjectileCE, StrongBox<float>> Exposure = new();

    private static bool Irradiate(MapComponent_LaserADSManager manager, Thing thing, float increment)
    {
        if (thing is Projectile projectile)
            return manager.ApplyIrradiation(projectile, increment);
        var shell = (ProjectileCE)thing;
        var exposure = Exposure.GetOrCreateValue(shell);
        exposure.Value += increment;
        return exposure.Value >= 1f;
    }

    private static readonly AccessTools.FieldRef<ProjectileCE_HeightFuse, bool> Armed =
        AccessTools.FieldRefAccess<ProjectileCE_HeightFuse, bool>("armed");

    private static void Intercept(Thing thing, DestroyMode mode, CompLaserADS laser)
    {
        if (thing is ProjectileCE shell)
        {
            shell.InterceptProjectile(laser.parent, shell.ExactPosition, destroyCompletely: true);
            if (shell is ProjectileCE_HeightFuse fuse && fuse.Destroyed)
            {
                // HeightFuse.Tick can still run after base.Tick returns for a landed shell.
                // Collapse the last segment so it cannot both arm and cross the fuse height.
                Armed(fuse) = false;
                fuse.LastPos = fuse.ExactPosition;
            }
        }
        else
            thing.Destroy(mode);
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator, MethodBase original)
    {
        var locals = new Dictionary<int, LocalBuilder>();
        foreach (var variable in original.GetMethodBody().LocalVariables)
            if (variable.LocalType == typeof(Projectile))
                locals.Add(variable.LocalIndex, generator.DeclareLocal(typeof(Thing)));

        var adapters = new Dictionary<MethodInfo, string>
        {
            [AccessTools.PropertyGetter(typeof(Projectile), nameof(Projectile.Launcher))] = nameof(Launcher),
            [AccessTools.PropertyGetter(typeof(Projectile), nameof(Projectile.DamageAmount))] = nameof(Damage),
            [AccessTools.PropertyGetter(typeof(Projectile), nameof(Projectile.ExactRotation))] = nameof(Rotation),
            [AccessTools.Method(typeof(MapComponent_LaserADSManager), nameof(MapComponent_LaserADSManager.ApplyIrradiation))] = nameof(Irradiate),
            [AccessTools.Method(typeof(Thing), nameof(Thing.Destroy), new[] { typeof(DestroyMode) })] = nameof(Intercept)
        };
        var damageDef = AccessTools.Field(typeof(ProjectileProperties), nameof(ProjectileProperties.damageDef));
        foreach (var code in instructions)
        {
            if ((code.IsLdloc() || code.IsStloc()) && locals.TryGetValue(code.LocalIndex(), out var local))
            {
                code.opcode = code.IsLdloc() ? OpCodes.Ldloc : OpCodes.Stloc;
                code.operand = local;
            }
            else if (code.Is(OpCodes.Isinst, typeof(Projectile)))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code);
                code.opcode = OpCodes.Call;
                code.operand = AccessTools.Method(typeof(LaserAds), nameof(Candidate));
            }
            else if (code.LoadsField(damageDef))
            {
                code.opcode = OpCodes.Call;
                code.operand = AccessTools.Method(typeof(LaserAds), nameof(CanMeasure));
            }
            else if (code.operand is MethodInfo method && adapters.TryGetValue(method, out string adapter))
            {
                if (adapter == nameof(Intercept))
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code);
                code.opcode = OpCodes.Call;
                code.operand = AccessTools.Method(typeof(LaserAds), adapter);
            }
            yield return code;
        }
    }
}
