using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace UFHI.Shields;

// CE forwards ignoredThings unchanged to StartExplosionCE. Use a per-call
// copy to carry the decision, even for nested detonations sharing the same
// location, instigator or original list. BeforeStart restores the original.
internal sealed class FragmentBurst : List<Thing>
{
    private static Func<Map, IntVec3, Faction, bool> maySuppress;
    private List<(CompFragments comp, Vector3 pos, Map map, Thing source, float scale)> pending;
    internal List<Thing> Original { get; private set; }
    private bool suppressed;

    internal static void Install(Harmony harmony, Func<Map, IntVec3, Faction, bool> probe)
    {
        maySuppress = probe;
        void Patch(Type type, string name)
        {
            Startup.Install(type.Name + "." + name + " fragments", () =>
                harmony.Patch(AccessTools.DeclaredMethod(type, name),
                    transpiler: new HarmonyMethod(typeof(FragmentBurst), nameof(Pair))
                    {
                        after = new[] { "CombatExtended.HarmonyCE" }
                    }));
        }

        Patch(typeof(ProjectileCE), nameof(ProjectileCE.Impact));
        Patch(typeof(CompExplosiveCE), nameof(CompExplosiveCE.Explode));
        Patch(typeof(AmmoThing), "TryDetonate");
        Patch(typeof(ProjectileCE_BunkerBuster), nameof(ProjectileCE_BunkerBuster.Impact));
        Patch(typeof(CompExplosive), "Detonate");
        Patch(typeof(CompHunterDrone), "Detonate");
    }

    private static bool Eligible(CompFragments comp)
    {
        if (comp?.PropsCE.fragments is not { Count: > 0 } load)
            return false;
        // Never split or edit shared Def lists. Leave a mixed/bypass load intact.
        foreach (var item in load)
            if (item?.count > 0 && !Startup.AllowsAreaCheck(item.thingDef?.projectile?.damageDef))
                return false;
        return true;
    }

    private static DamageDef BlastType(object caller) => caller switch
    {
        ProjectileCE shot when shot.DamageDef != null && shot.traitExplosion is { radius: > 0 } trait =>
            trait.damageDef ?? shot.DamageDef,
        ProjectileCE shot when shot.def.projectile.explosionRadius > 0 => shot.DamageDef,
        CompExplosiveCE comp when comp.parent.def != null &&
            comp.props is CompProperties_ExplosiveCE { explosiveRadius: > 0 } props => props.explosiveDamageType,
        // CE only reaches the direct Throw branch with a detonateProjectile.
        AmmoThing ammo => ammo.AmmoDef?.detonateProjectile?.projectile?.damageDef,
        _ => null
    };

    private static void Defer(CompFragments comp, Vector3 pos, Map map, Thing source, float scale,
                              object caller, ref FragmentBurst burst)
    {
        var cell = pos.ToIntVec3();
        if (!Startup.AllowsAreaCheck(BlastType(caller)) || !Eligible(comp) ||
            map == null || !cell.InBounds(map) || !maySuppress(map, cell, source?.Faction))
        {
            comp.Throw(pos, map, source, scale);
            return;
        }
        burst ??= new FragmentBurst();
        burst.pending ??= new();
        burst.pending.Add((comp, pos, map, source, scale));
    }

    internal void Suppress()
    {
        suppressed = true;
        pending = null;
    }

    internal void Release()
    {
        var calls = pending;
        pending = null;
        if (calls != null)
            foreach (var call in calls)
                call.comp.Throw(call.pos, call.map, call.source, call.scale);
    }

    private static void Finish(FragmentBurst burst) => burst?.Release();

    private static FragmentBurst ForLateThrow(ThingWithComps parent)
    {
        if (!Eligible(parent?.TryGetComp<CompFragments>()))
            return null;
        // The two Detonate helpers only throw the first component. BunkerBuster
        // iterates every component, so its guard must be safe for the whole loop.
        if (parent is ProjectileCE_BunkerBuster)
            foreach (var comp in parent.AllComps)
                if (comp is CompFragments fragments && !Eligible(fragments))
                    return null;
        return new FragmentBurst();
    }

    private List<Thing> Attach(List<Thing> original)
    {
        Original = original;
        if (original != null)
            AddRange(original);
        return this;
    }

    private static bool SkipLateThrow(FragmentBurst burst) => burst?.suppressed == true;

    private static IEnumerable<CodeInstruction> Pair(IEnumerable<CodeInstruction> instructions,
                                                     ILGenerator generator, MethodBase original)
    {
        var code = new List<CodeInstruction>(instructions);
        var explode = AccessTools.DeclaredMethod(typeof(GenExplosionCE), nameof(GenExplosionCE.DoExplosion));
        var thrower = AccessTools.DeclaredMethod(typeof(CompFragments), nameof(CompFragments.Throw));
        var owner = original.DeclaringType;
        bool adapter = owner == typeof(CompExplosive) || owner == typeof(CompHunterDrone);
        bool late = adapter || owner == typeof(ProjectileCE_BunkerBuster);
        if (adapter)
        {
            var helper = owner == typeof(CompExplosive)
                ? typeof(CombatExtended.HarmonyCE.Harmony_CompExplosive_Detonate_Transpiler)
                : typeof(CombatExtended.HarmonyCE.Harmony_CompHunterDrone_Transpiler);
            thrower = AccessTools.DeclaredMethod(helper, "ThrowFragments");
        }

        int blast = code.FindIndex(c => c.Calls(explode));
        int fragments = code.FindIndex(c => c.Calls(thrower));
        if (blast < 0 || fragments < 0 || (fragments > blast) != late ||
            code.FindLastIndex(c => c.Calls(explode)) != blast ||
            code.FindLastIndex(c => c.Calls(thrower)) != fragments)
        {
            Log.Warning($"[UFHI.Shields] No unique CE fragment/explosion pair in {original}");
            return code;
        }

        var burst = generator.DeclareLocal(typeof(FragmentBurst));
        var launch = code[fragments];
        var detonate = code[blast];
        if (late)
        {
            // Keep CE's actual helper call. Skip only this call on confirmed suppression.
            var run = generator.DefineLabel();
            var done = generator.DefineLabel();
            var guard = new List<CodeInstruction>
            {
                new CodeInstruction(OpCodes.Ldloc, burst).MoveLabelsFrom(launch),
                CodeInstruction.Call(typeof(FragmentBurst), nameof(SkipLateThrow)),
                new CodeInstruction(OpCodes.Brfalse, run)
            };
            int args = thrower.GetParameters().Length + (thrower.IsStatic ? 0 : 1);
            for (int i = 0; i < args; i++)
                guard.Add(new CodeInstruction(OpCodes.Pop));
            guard.Add(new CodeInstruction(OpCodes.Br, done));
            launch.labels.Add(run);
            code[fragments + 1].labels.Add(done);
            code.InsertRange(fragments, guard);
        }
        else
        {
            code.InsertRange(fragments, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(launch),
                new CodeInstruction(OpCodes.Ldloca, burst)
            });
            launch.opcode = OpCodes.Call;
            launch.operand = AccessTools.DeclaredMethod(typeof(FragmentBurst), nameof(Defer));
            // A skipped DoExplosion/StartExplosionCE must still deliver the original load.
            code.InsertRange(code.IndexOf(detonate) + 1, new[]
            {
                new CodeInstruction(OpCodes.Ldloc, burst),
                CodeInstruction.Call(typeof(FragmentBurst), nameof(Finish))
            });
        }

        var bind = new List<CodeInstruction>();
        if (late)
        {
            bind.Add(new CodeInstruction(OpCodes.Ldarg_0));
            if (adapter)
                bind.Add(CodeInstruction.LoadField(typeof(ThingComp), nameof(ThingComp.parent)));
            bind.Add(CodeInstruction.Call(typeof(FragmentBurst), nameof(ForLateThrow)));
            bind.Add(new CodeInstruction(OpCodes.Stloc, burst));
        }
        var unchanged = generator.DefineLabel();
        bind.Add(new CodeInstruction(OpCodes.Ldloc, burst));
        bind.Add(new CodeInstruction(OpCodes.Brfalse, unchanged));
        bind.AddRange(BindArguments(generator, explode, burst));
        bind[0].MoveLabelsFrom(detonate);
        detonate.labels.Add(unchanged);
        code.InsertRange(code.IndexOf(detonate), bind);
        return code;
    }

    // Preserve every already-evaluated argument above ignoredThings on the
    // IL stack. Use the real signature, independent of caller local numbers.
    private static IEnumerable<CodeInstruction> BindArguments(ILGenerator generator, MethodInfo explode,
                                                              LocalBuilder burst)
    {
        var parameters = explode.GetParameters();
        int index = Array.FindIndex(parameters, p => p.Name == "ignoredThings" && p.ParameterType == typeof(List<Thing>));
        if (index < 0)
            throw new MissingMethodException("GenExplosionCE.DoExplosion ignoredThings");
        var tail = new Stack<LocalBuilder>();
        for (int i = parameters.Length - 1; i >= index; i--)
        {
            var local = generator.DeclareLocal(parameters[i].ParameterType);
            tail.Push(local);
            yield return new CodeInstruction(OpCodes.Stloc, local);
        }
        yield return new CodeInstruction(OpCodes.Ldloc, burst);
        yield return new CodeInstruction(OpCodes.Ldloc, tail.Pop());
        yield return CodeInstruction.Call(typeof(FragmentBurst), nameof(Attach));
        foreach (var local in tail)
            yield return new CodeInstruction(OpCodes.Ldloc, local);
    }
}
