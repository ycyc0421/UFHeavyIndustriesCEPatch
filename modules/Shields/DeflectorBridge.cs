using System;
using System.Reflection;
using CombatExtended;
using CombatExtended.Compatibility;
using CombatExtended.Lasers;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.Sound;
using Point = System.Numerics.Vector2;
using Vector3 = UnityEngine.Vector3;

namespace UFHI.Shields;

// UFPC uses UFHI's own IntegratedGenerator. The owning pack on the loaded
// ThingDef distinguishes the optional shield from unrelated users of the class.
internal static class ShieldControllers
{
    private const string Integrated = "IntegratedDeflectorShields.IntegratedGenerator";
    private const string Split = "DeflectorShields.DeflectorShieldController";

    internal static bool Supports(Thing building)
    {
        if (building?.def is not { } def || def.thingClass != building.GetType())
            return false;

        string owner = def.modContentPack?.PackageIdPlayerFacing;
        return (def.defName, def.thingClass.FullName) switch
        {
            ("KT_ATFieldGenerator", Integrated) or ("DeflectorShieldController", Split) =>
                string.Equals(owner, "KindSeal.LOL", StringComparison.OrdinalIgnoreCase),
            ("UFC_Shield_AT", Integrated) =>
                string.Equals(owner, "Kindseal.UFPC", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }
}

// UFHI's span and network types are internal. Bind their actual signatures once,
// so a miss on the per-tick path needs neither Invoke nor an object[] allocation.
internal sealed partial class DeflectorBridge<TGrid, TSpan, TNetwork, TController, TRim>
    where TGrid : MapComponent
    where TSpan : class
    where TNetwork : class
    where TController : Thing
    where TRim : struct
{
    private delegate bool Trace(TGrid grid, Faction source, Point start, Point end,
                                out TSpan span, out float fraction);

    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private readonly Trace trace = Bind<Trace>(typeof(TGrid), "TraceFrom");
    private readonly Func<TGrid, Point, Faction, int, TNetwork> overhead =
        Bind<Func<TGrid, Point, Faction, int, TNetwork>>(typeof(TGrid), "FindOverheadShield");
    private readonly Action<TNetwork, TSpan, Point, float, Point> hitSurface =
        Bind<Action<TNetwork, TSpan, Point, float, Point>>(typeof(TNetwork), "HitSurface");
    private readonly Action<TNetwork, Point, int> hitDome =
        Bind<Action<TNetwork, Point, int>>(typeof(TNetwork), "HitDome");
    private readonly FieldInfo networkField = Field(typeof(TSpan), "Network", typeof(TNetwork));
    private readonly FieldInfo consoleField = Field(typeof(TNetwork), "Console", typeof(TController));
    private readonly FieldInfo rimField = Field(typeof(TSpan), "Rim", typeof(TRim));
    private readonly FieldInfo reflectionEnabled = Field(typeof(TController), "ReflectionEnabled", typeof(bool));
    private readonly Func<Projectile, TController, Point, TRim?, bool> tryReturn =
        Bind<Func<Projectile, TController, Point, TRim?, bool>>(
            typeof(TGrid).Assembly.GetType("DeflectorShields.ProjectileReflection", throwOnError: true),
            "TryReturn", BindingFlags.Static);
    private readonly Func<SoundDef, DamageDef, SoundDef> blastSound =
        Bind<Func<SoundDef, DamageDef, SoundDef>>(
            typeof(TGrid).Assembly.GetType("DeflectorShields.ExplosionSuppression", throwOnError: true),
            "ResolveBlastSound", BindingFlags.Static);

    private static T Bind<T>(Type type, string name, BindingFlags scope = BindingFlags.Instance) where T : Delegate =>
        (type.GetMethod(name, scope | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(type.FullName, name))
            .CreateDelegate<T>();

    private static FieldInfo Field(Type type, string name, Type expected)
    {
        var field = type.GetField(name, Members);
        if (field == null || !expected.IsAssignableFrom(field.FieldType))
            throw new MissingFieldException(type.FullName, name);
        return field;
    }

    public static void Register(Harmony harmony)
    {
        var bridge = new DeflectorBridge<TGrid, TSpan, TNetwork, TController, TRim>();
        Startup.Install("ExplosionCE", () => bridge.RegisterExplosions(harmony));
        ReturnFlight.Install(harmony);
        Startup.Install("LaserBeamCE", () => bridge.RegisterBeams(harmony));
        Startup.Install("HeightFuse", () => SpecialShots.InstallFuse(harmony, bridge.CheckDome));
        BlockerRegistry.RegisterCheckForCollisionBetweenCallback(bridge.CheckSegment);
        BlockerRegistry.RegisterImpactSomethingCallback(bridge.CheckLanding);
    }

    private static bool Eligible(ProjectileCE shot, bool overhead)
    {
        if (!shot.Spawned || shot.landed || shot.Destroyed ||
            shot.def.projectile is not ProjectilePropertiesCE { isInstant: false } props ||
            props.flyOverhead != overhead ||
            shot is ProjectileCE_Explosive { ticksToDetonation: > 0 })
            return false;

        return ReturnFlight.IsStandardRound(shot) ||
            (!overhead && shot.GetType() == typeof(ProjectileCE_Bursting)) ||
            (overhead && SpecialShots.FuseInstalled && shot.GetType() == typeof(ProjectileCE_HeightFuse));
    }

    private TController Controller(TNetwork network)
    {
        if (network != null && consoleField.GetValue(network) is TController console &&
            ShieldControllers.Supports(console))
            return console;
        return null;
    }

    private static bool TryShieldDamage(ProjectileCE shot, out float total)
    {
        // CE's primary explosion uses the projectile's damage. Count it once.
        // CompExplosiveCE.Explode is a separate payload, even on a shell with a primary blast.
        var explosive = shot.TryGetComp<CompExplosiveCE>()?.props as CompProperties_ExplosiveCE;
        total = 0f;
        var blastType = explosive is { explosiveRadius: > 0 } ? explosive.explosiveDamageType : null;
        if (!Startup.AllowsAreaCheck(shot.DamageDef ?? blastType))
            return false;

        if (shot.DamageDef is { harmsHealth: true })
            total = shot.DamageAmount;
        if (blastType is { harmsHealth: true } && Startup.AllowsAreaCheck(blastType))
        {
            float amount = explosive.damageAmountBase;
            if (amount < 0f)
                amount = blastType.defaultDamage;
            total += amount < 0f ? 1f : amount;
        }

        // Price CE secondary hits by expectation without rolling the returning
        // projectile's effects or perturbing UFHI's scatter RNG.
        if (shot.Props.secondaryDamage is { } entries)
        {
            foreach (var entry in entries)
                if (entry is { def.harmsHealth: true, amount: > 0 } && Startup.AllowsAreaCheck(entry.def))
                    total += entry.amount * Math.Clamp(entry.chance, 0f, 1f);
        }

        // Impact delegates the entire fragment load to CompExplosiveCE when present.
        // Count each component once, independently of the number of explosions.
        foreach (var comp in shot.AllComps)
            if (comp is CompFragments fragments && fragments.PropsCE.fragments is { } load)
                foreach (var fragment in load)
                    if (fragment is { count: > 0 } &&
                        fragment.thingDef?.projectile is { damageDef.harmsHealth: true } props &&
                        Startup.AllowsAreaCheck(props.damageDef))
                        total += (float)fragment.count * Math.Max(0, props.GetDamageAmount(null));

        return float.IsFinite(total) && total < int.MaxValue;
    }

    private bool ResolveHit(ProjectileCE shot, TNetwork network, TSpan span, Vector3 contact,
                            Vector3 muzzle = default)
    {
        var controller = Controller(network);
        if (controller == null || !ReturnFlight.SafeToAbsorb(shot) || !TryShieldDamage(shot, out var damage))
            return false;

        var flight = ReturnFlight.For(shot);
        if (!flight.BeginHit())
            return true;

        var point = new Point(contact.x, contact.z);
        if (span == null)
            hitDome(network, point, (int)MathF.Round(damage));
        else
            hitSurface(network, span, point, damage, new Point(shot.origin.x, shot.origin.y));

        if (!shot.Spawned || shot.Destroyed)
            return true;

        if (shot is LaserBeamCE beam)
            SpecialShots.DrawToContact(beam, muzzle, contact);

        // UFHI pays and plays the impact before it attempts a return.
        if (!shot.landed && (bool)reflectionEnabled.GetValue(controller) && flight.CanReturn(shot))
        {
            var plan = new ReturnPlan(shot);
            TRim? rim = span == null ? null : (TRim)rimField.GetValue(span);
            if (tryReturn(plan, controller, point, rim) &&
                flight.Redirect(shot, plan, contact.y, controller))
                return true;
        }

        Absorb(shot, controller, contact);
        return true;
    }

    private void Absorb(ProjectileCE shot, Thing controller, Vector3 contact)
    {
        var props = shot.def.projectile;
        SoundDef sound = null;
        if (props.flyOverhead && (shot is ProjectileCE_Explosive || props.explosionRadius > 0f ||
            !props.soundExplode.NullOrUndefined()))
            sound = blastSound(props.soundExplode, shot.DamageDef);

        // ProjectileCE_Explosive.Tick continues after base.Tick, even on destruction.
        if (shot is ProjectileCE_Explosive shell)
            shell.ticksToDetonation = 0;
        // As in UFHI's overhead interception, prevent a vanilla CompExplosive
        // from detonating in PostDestroy even when CE skips Impact.
        foreach (var comp in shot.AllComps)
        {
            if (comp is not CompExplosive explosive)
                continue;
            explosive.destroyedThroughDetonation = true;
            if (props.flyOverhead && sound == null && explosive.Props.doSoundEffects)
                sound = blastSound(explosive.Props.explosionSound, explosive.Props.explosiveDamageType);
        }
        sound?.PlayOneShot(new TargetInfo(contact.ToIntVec3(), shot.Map));
        shot.InterceptProjectile(controller, contact, destroyCompletely: true);
    }

    private bool CheckSegment(ProjectileCE shot, Vector3 from, Vector3 to)
    {
        // CE also probes a line to a candidate's center. Only use actual flight.
        if (!Eligible(shot, overhead: false) || !from.Equals(shot.LastPos) || !to.Equals(shot.ExactPosition))
            return false;

        var grid = shot.Map.GetComponent<TGrid>();
        if (grid == null || !trace(grid, shot.LauncherFaction, new Point(from.x, from.z),
            new Point(to.x, to.z), out var span, out float fraction))
            return false;

        var network = (TNetwork)networkField.GetValue(span);
        return ResolveHit(shot, network, span, Vector3.Lerp(from, to, fraction));
    }

    private bool CheckLanding(ProjectileCE shot, Thing launcher)
    {
        if (!Eligible(shot, overhead: true))
            return false;

        // Armed height fuses refine their burst position inside HeightFuseAirBurst.
        if (shot is ProjectileCE_HeightFuse fuse && SpecialShots.WillBurst(fuse))
            return false;

        return CheckDome(shot);
    }

    private bool CheckDome(ProjectileCE shot)
    {
        var grid = shot.Map.GetComponent<TGrid>();
        if (grid == null)
            return false;

        var center = new Point(shot.Position.x + 0.5f, shot.Position.z + 0.5f);
        int exempt = ReturnFlight.LastReflector(shot, shot.launcher as TController);
        var network = overhead(grid, center, shot.LauncherFaction, exempt);
        return network != null && ResolveHit(shot, network, null, new Vector3(center.X, 0f, center.Y));
    }
}
