using System;
using RimWorld;
using SRA;
using TurbojetBackpack;
using Verse;
using static ToolProbe;

internal static class ShieldProbe
{
    // Direct component inputs isolate the ignoreShields branch from flight and armor.
    internal static void Barrier(Pawn pawn, string source)
    {
        var beam = ThingDef.Named("Bullet_KT_Pistol").projectile.damageDef;
        Check(beam.ignoreShields && !DamageDefOf.Bullet.ignoreShields, "Shield controls");
        var (name, capacity) = source switch
        {
            "KT_GALO" => ("KT_Galo_Hediff", 35),
            "KT_Drone_GALO" or "KT_Drone_Ghost" => ("KT_drone_Hediff", 20),
            "KT_BIO_CATGIRL_fabricor" or "KT_BIO_CATGIRL_logistics" => ("KT_BCG_Hediff", 80),
            "KT_AG_TANK" => ("KT_AG_TANK_Hediff", 480),
            "KT_Main_battlewalker" => ("KT_battlewalker_Hediff", 600),
            "KT_Backpack" => ("KT_Backpack_Hediff", 30),
            _ => throw new InvalidOperationException(source)
        };
        var hediff = pawn.health.hediffSet.GetFirstHediffOfDef(HediffDef.Named(name));
        var barrier = hediff.TryGetComp<HediffComp_SRABarrier>();
        Check(barrier?.CurrentBarrier == capacity, "Missing or uncharged " + name);
        foreach (var def in new[] { DamageDefOf.Bullet, beam })
        {
            var damage = new DamageInfo(def, 40f, 1f, 0f);
            float before = barrier.CurrentBarrier;
            Check(before > 0 && barrier.CanAbsorb, "Inactive SRA control");
            barrier.AbsorbDamage(ref damage);
            bool bypass = UFHICheck.Patched && def.ignoreShields;
            float after = barrier.CurrentBarrier;
            Log.Message($"QA shield {source} {def} input=40 left={damage.Amount} energy={before}/{after} hediff={name}");
            Check(bypass ? after == before && damage.Amount == 40 : after < before && damage.Amount == 0,
                "SRA " + def);
        }
    }

    internal static void Run(Pawn pawn)
    {
        var beam = ThingDef.Named("Bullet_KT_Pistol").projectile.damageDef;
        var backpack = (Apparel)ThingMaker.MakeThing(ThingDef.Named("KT_Backpack"));
        pawn.apparel.Wear(backpack);
        Barrier(pawn, "KT_Backpack");
        pawn.apparel.Remove(backpack);
        backpack.Destroy();
        pawn.drafter.Drafted = true;
        foreach (var name in new[] { "TurbojetBackpack", "TurbojetBackpack_Armed", "TurbojetBackpack_kindseal" })
        {
            var pack = (Apparel)ThingMaker.MakeThing(ThingDef.Named(name));
            pawn.apparel.Wear(pack);
            var shield = pack.TryGetComp<CompTurbojetShield>();
            shield.CompTick();
            foreach (var (def, amount) in new[] { (DamageDefOf.Bullet, 40), (beam, 40), (DamageDefOf.Bullet, 0) })
            {
                var damage = new DamageInfo(def, amount, 1f, 0f);
                float before = shield.Energy;
                Check(before > 0 && shield.State == ShieldState.Active, "Inactive " + name);
                shield.PostPreApplyDamage(ref damage, out bool absorbed);
                float after = shield.Energy;
                Log.Message($"QA shield {name} {def} input={amount} absorbed={absorbed} energy={before}/{after}");
                bool bypass = UFHICheck.Patched && (def.ignoreShields || amount == 0);
                Check(absorbed == !bypass && damage.Amount == amount &&
                    (bypass || amount == 0 ? after == before : after < before), name + "/" + def);
            }
            pawn.apparel.Remove(pack);
            pack.Destroy();
        }
        pawn.drafter.Drafted = false;
        Log.Message("QA shield complete");
    }
}
