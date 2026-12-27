using CombatExtended;
using HarmonyLib;
using RimWorld;
using Verse;

namespace UFHI.Gear;

// CE reads armorCategory.armorRatingStat for a parrying shield. These pawn-only
// effects have no armor category. The weapon's primary strike still hits the shield.
[HarmonyPatch(typeof(ArmorUtilityCE), nameof(ArmorUtilityCE.ApplyParryDamage))]
internal static class ShieldParry
{
    private static bool Prefix(DamageInfo dinfo, Thing parryThing)
    {
        if (dinfo.Def.armorCategory != null || parryThing is not Apparel_Shield)
            return true;

        return (dinfo.Weapon?.defName, dinfo.Def.defName) switch
        {
            ("KT_Pknife", "BulletTranquilizer") => false,
            ("KT_ChainSword", "Stun") => false,
            ("UFC_Stunbaton", "Stun") => false,
            _ => true
        };
    }
}
