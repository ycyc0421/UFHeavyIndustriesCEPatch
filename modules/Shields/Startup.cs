using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace UFHI.Shields;

[StaticConstructorOnStartup]
internal static class Startup
{
    static Startup()
    {
        var harmony = new Harmony("rimdev.ufhi.ce17.shields");
        Install("Turbojet", () => Patch(harmony, "TurbojetBackpack.CompTurbojetShield",
            "PostPreApplyDamage", nameof(AllowTurbojet)));
        Install("SRA", () => Patch(harmony, "SRA.HediffComp_SRABarrier",
            "AbsorbDamage", nameof(AllowBarrier)));
        Install("Deflector", () =>
        {
            var grid = FindType("DeflectorShields.ShieldGrid");
            Type Resolve(string name) => grid.Assembly.GetType("DeflectorShields." + name, throwOnError: true);
            var bridge = typeof(DeflectorBridge<,,,,>).MakeGenericType(grid, Resolve("ShieldSpan"),
                Resolve("ShieldNetwork"), Resolve("DeflectorShieldController"), Resolve("RimEdge"));
            bridge.GetMethod("Register").Invoke(null, new object[] { harmony });
        });
    }

    private static Type FindType(string name) =>
        AccessTools.TypeByName(name) ?? throw new TypeLoadException(name);

    internal static void Install(string name, Action install)
    {
        try
        {
            install();
        }
        catch (Exception ex)
        {
            Log.Warning($"[UFHI.Shields] {name} bridge unavailable: {ex.GetBaseException().Message}");
        }
    }

    private static void Patch(Harmony harmony, string type, string method, string prefix)
    {
        // Both methods take (ref DamageInfo, ref/out bool). Never fall back to a base method.
        var signature = new[] { typeof(DamageInfo).MakeByRefType(), typeof(bool).MakeByRefType() };
        MethodInfo target = AccessTools.DeclaredMethod(FindType(type), method, signature)
            ?? throw new MissingMethodException(type, method);
        harmony.Patch(target, prefix: new HarmonyMethod(typeof(Startup), prefix));
    }

    // SRA and Turbojet have no native ignoreShields check. Limit this opt-in
    // to UFHI's three bypass definitions and Odyssey's own beam.
    internal static bool BypassesPersonalShield(DamageDef damage) =>
        damage is { ignoreShields: true, defName: "KT_Beamflashlight" or "KTBeamBypassShields"
            or "KT_Narcotic_gas" or "BeamBypassShields" };

    internal static bool AllowsAreaCheck(DamageDef damage) =>
        damage != null && (!damage.ignoreShields || BypassesPersonalShield(damage));

    private static bool AllowTurbojet(ThingComp __instance, ref DamageInfo __0, ref bool __1)
    {
        if (__instance.parent?.def?.defName is not
            ("TurbojetBackpack" or "TurbojetBackpack_Armed" or "TurbojetBackpack_kindseal"))
            return true;

        // An earlier SRA barrier may already have consumed all of this damage.
        if (__0.Amount > 0f && !BypassesPersonalShield(__0.Def))
            return true;

        __1 = false;
        return false;
    }

    private static bool AllowBarrier(HediffComp __instance, ref DamageInfo __0)
    {
        // Leave the ripple flag and the remaining damage for SRA's own ordered loop.
        return !BypassesPersonalShield(__0.Def) || __instance.parent?.def?.defName is not
            ("KT_Backpack_Hediff" or "KT_battlewalker_Hediff" or "KT_AG_TANK_Hediff"
             or "KT_BCG_Hediff" or "KT_Galo_Hediff" or "KT_drone_Hediff");
    }
}
