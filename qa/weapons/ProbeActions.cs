using System;
using System.Linq;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using Verse;

namespace UFHIWeaponQA;

internal sealed partial class Trial
{
    private bool? accepted, available, canHit, loadedAvailable;
    private bool empty, completed;
    private bool jumped;
    private TurbojetBackpack.CompAbility_Magazine abilityMagazine;
    private string mentalBefore, mentalAfter;
    private int before = -1, after = -1, cost, chargeBefore = -1, chargeAfter = -1;
    private int coaxBefore = -1, coaxAfter = -1, verbTicks, flightTicks, flyovers, flyers;
    private float beltBefore = -1, beltAfter = -1, fuelBefore = -1, fuelAfter = -1;
    private string ammoType, job, actorStart;
    private LocalTargetInfo aim;

    private void BindAbility(AbilityDef def)
    {
        if (row.Family == "flyover") mount = row.Mode == "cast" ? 0 : Index(row.Mode, "cast");
        else if (row.Mode != "cast") throw new Unavailable("unknown ability mode " + row.Mode);
        string owner = row.Owner;
        if (owner == "") throw new Unavailable("no declared ability carrier");
        carrier = owner;
        var kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(owner);
        var pawn = PawnAt(origin, kind?.defName);
        caster = pawn;
        if (kind == null)
        {
            var item = DefDatabase<ThingDef>.GetNamedSilentFail(owner);
            var implant = DefDatabase<HediffDef>.GetNamedSilentFail(owner);
            if (item?.IsApparel == true) weapon = Wear(pawn, item);
            else if (item?.IsWeapon == true) Equip(pawn, item);
            else if (implant != null) pawn.health.AddHediff(implant, pawn.health.hediffSet.GetBrain());
            else throw new Unavailable("no usable ability source " + owner);
        }
        if (row.DefName is "TurbojetJump_Ability" or "TurbojetDash_Ability")
        {
            var jet = weapon?.TryGetComp<TurbojetBackpack.CompTurbojetFlight>()
                ?? throw new Unavailable("no turbojet flight controller");
            var toggle = jet.CompGetWornGizmosExtra().OfType<Command_Toggle>().SingleOrDefault();
            if (!jet.IsCombatMode && toggle?.Disabled == false) toggle.toggleAction();
            if (!jet.IsCombatMode) throw new Unavailable("no combat mode");
            jetCombat = true;
            pawn.equipment.AddEquipment(Make(Require<ThingDef>("KT_ChainSword")));
        }
        ability = pawn.abilities?.GetAbility(def, true) ?? throw new Unavailable("owner has not granted ability");
        Action = ability.verb ?? throw new Unavailable("no ability verb");
        binding = "granted/" + def.defName;
        expected = Action.verbProps.defaultProjectile ??
            ability.CompOfType<CompAbilityEffect_LaunchProjectile>()?.Props.projectileDef;
        abilityMagazine = ability.CompOfType<TurbojetBackpack.CompAbility_Magazine>();
    }

    private void Prepare()
    {
        string pack = row.Pack switch
        {
            "ufhi" => "kindseal.lol", "ufpc" => "kindseal.ufpc", "dragoon" => "kindseal.mobiledragoon",
            _ => throw new Unavailable("unknown pack " + row.Pack)
        };
        if (!ModsConfig.IsActive(pack)) throw new Unavailable("pack not loaded " + pack, "SKIP");
        if (row.Owner.StartsWith("UFC_") && !ModsConfig.IsActive("kindseal.ufpc"))
            throw new Unavailable("carrier requires UFPC", "SKIP");
        if (row.Scenario is not ("basic" or "empty" or "fragile" or "armor" or "shield")
            && !(row.IsLance && row.Scenario == "bare") && !Exposed && !SwordDiagnostic)
            throw new Unavailable("unsupported scenario");
        empty = row.Scenario == "empty";
        melee = row.Kind == "melee";
        coaxial = row.Mode == "coaxial";
        phase = "bind";
        if (row.Scenario != "basic" && (row.DefName is "SmokepopMech" or "KT_TerrorRoar_biocat" or "Gun_KT_Firefigher" ||
            row.Kind == "ability" && (row.DefName.Contains("Jump", StringComparison.OrdinalIgnoreCase) ||
            row.DefName.Contains("Dash", StringComparison.OrdinalIgnoreCase))))
            throw new Unavailable("movement or utility effect requires basic", "SKIP");
        if (row.Scenario == "fragile" && (melee || row.Kind == "ability" || Sedative || Emp))
            throw new Unavailable("requires a living target", "SKIP");
        if (melee && row.Scenario is "empty" or "shield")
            throw new Unavailable("no ranged magazine or belt interaction", "SKIP");
        if (row.Scenario != "basic" && !Exposed && (row.Kind == "strike" || row.Mode is "intercept" or "reflect" or "coaxial"
            or "ground" or "detonate" || row.Mode.StartsWith("pulse") || row.Family == "flyover"))
            throw new Unavailable("dedicated basic fixture only", "SKIP");
        if (row.Kind == "strike")
        {
            PrepareStrike();
            return;
        }
        if (row.Mode == "reflect")
        {
            PrepareNetwork();
            return;
        }
        if (row.Mode == "intercept")
        {
            PrepareDefense();
            return;
        }
        if (row.Kind == "ability")
        {
            if (row.DefName == "UFC_Mugirl_Charge")
                throw new Unavailable("optional Job_Charge needs its own job driver observation");
            var def = DefDatabase<AbilityDef>.GetNamedSilentFail(row.DefName);
            if (def == null) throw new Unavailable("no local AbilityDef; requires strike controller or DLC");
            Lane(null, def.verbProperties);
            BindAbility(def);
        }
        else
        {
            if (row.Kind is not ("melee" or "turret" or "mech" or "gear" or "ranged"))
                throw new Unavailable("unsupported kind " + row.Kind);
            var def = Require<ThingDef>(row.DefName);
            if (!string.Equals(def.modContentPack?.PackageIdPlayerFacing, pack, StringComparison.OrdinalIgnoreCase))
                throw new Unavailable("unexpected def pack " + def.modContentPack?.PackageIdPlayerFacing);
            var owner = row.Owner == "" ? null : DefDatabase<ThingDef>.GetNamedSilentFail(row.Owner);
            if (row.Mode == "detonate" || row.Mode == "ground" || row.Mode.StartsWith("pulse"))
            {
                PrepareComponent(def);
                return;
            }
            var building = owner?.building?.turretGunDef == null ? null : owner;
            if (row.Kind == "turret" && building == null && def.defName != "KT_JETPACK_TURRET_GUN")
                throw new Unavailable("missing turret host");
            int slot = row.Mode.StartsWith("verb") ? Index(row.Mode, "verb") : 0;
            Lane(building, melee ? null : def.Verbs.ElementAtOrDefault(slot));
            if (building != null) BindBuilding(def, building);
            else BindPawn(def, owner);
        }
        if (!coaxial)
        {
            if (Action == null || Action.Caster != caster) throw new Unavailable("verb not owned by caster");
            if (Action is Verb_LaunchProjectileCE ce) expected = ce.Projectile;
            if (row.DefName == "KTMD_Apparel_ShoulderCannon")
            {
                bindingEvidence += $" reloadOwner={Action.EquipmentSource == weapon} projectileClass={expected?.thingClass?.FullName}";
                bindingEvidence += $" burstXml={Action.verbProps.burstShotCount} burstLive={Read(Action, "ShotsPerBurst")}";
                if (Action.EquipmentSource != weapon || charges == null || Action is not Verb_LaunchProjectileStatic)
                    throw new Unavailable("missing worn shoulder cannon verb/reload binding");
                if (Action.verbProps.burstShotCount != 2 || !Equals(Read(Action, "ShotsPerBurst"), 1) ||
                    charges.MaxCharges != 4) Problem("shoulder XML/live burst or capacity changed");
                if (charges.RemainingCharges < charges.MaxCharges) ReloadShoulder();
            }
            if (row.DefName == "KT_Main_battlewalker_war_tramples")
                bindingEvidence += $" tail={Action.verbProps.soundCastTail?.defName ?? "none"}";
            if (Action is Verb_SRAShootBeam && !row.IsLance)
                throw new Unavailable("requires trajectory-specific lane");
            if (row.Scenario == "fragile" && (Emp ||
                Action.verbProps.targetParams is { canTargetBuildings: false, canTargetPawns: true }))
                throw new Unavailable("requires a living target", "SKIP");
            if (row.IsLance && Action is not Verb_SRAShootBeam)
                throw new InvalidOperationException("lance lost SRA verb");
            observers.Watch(Action, expected);
        }
        if (coaxial && (caster is not Building_TurretGunHasSpeed || row.Scenario != "basic"))
            throw new Unavailable("coaxial requires SRA turret/basic");
        if (caster is Building_Turret && row.Mode != "manual" && !coaxial)
        {
            AccessTools.Field(caster.GetType(), "holdFire")?.SetValue(caster, true);
            AccessTools.Field(caster.GetType(), "coaxialHoldFire")?.SetValue(caster, true);
        }
        PrepareFeed();
        phase = "target";
        TargetsForAction();
        bool location = row.IsLance || (!melee && Action?.verbProps.targetParams?.canTargetLocations == true
            && (ability != null || Action is Verb_LaunchProjectileStatic || Action is Verb_Jump));
        aim = location ? new LocalTargetInfo(end) : new LocalTargetInfo(target);
        if (ability != null && (!ability.def.targetRequired || !Action.verbProps.targetable) && Action.verbProps.targetParams.canTargetSelf)
            aim = new LocalTargetInfo(caster);
        if (Jump)
            aim = new LocalTargetInfo(end + IntVec3.East);
        beltBefore = belt?.Energy ?? -1;
        mentalBefore = (target as Pawn)?.MentalStateDef?.defName;
        actorStart = Coord(caster.Position);
    }

    private static string Coord(IntVec3 cell) => $"{cell.x},{cell.z}";

    private AmmoSetDef ExpectedFeed()
    {
        if (!ModsConfig.IsActive("rimdev.ufhi.ce17") || ability != null) return null;
        string turret = row.Owner switch
        {
            "KTMACHINEGUN_Missile" => "KTMACHINEGUN",
            "KT_LARGEAUTOCANNON_origin" => "KT_LARGEAUTOCANNON",
            _ => row.Owner
        };
        return DefDatabase<AmmoSetDef>.GetNamedSilentFail("UFHICE_Set_" + row.DefName)
            ?? DefDatabase<AmmoSetDef>.GetNamedSilentFail("UFHI_Arms_" + row.DefName)
            ?? DefDatabase<AmmoSetDef>.GetNamedSilentFail("UFHI_AmmoSet_" + turret);
    }

    private void PrepareFeed()
    {
        Ammo = weapon?.TryGetComp<CompAmmoUser>();
        var required = ExpectedFeed();
        if (IsLaser && patched && required == null) Problem("missing laser ammunition set");
        if (required != null && (Ammo?.HasMagazine != true || Ammo.CurAmmoSet != required ||
            Ammo.UseAmmo != Controller.settings.EnableAmmoSystem ||
            caster is Building_Turret turret && Ammo.turret != turret))
            Problem("missing or incorrect CE feed " + required.defName);
        if (caster is Pawn pawn) pawn.TryGetComp<CompInventory>()?.UpdateInventory();
        if (Ammo?.HasMagazine == true)
        {
            Ammo.CurMagCount = 0;
            if (Ammo.Holder == null && Ammo.turret == null)
                throw new Unavailable("CE magazine without loader");
            while (Ammo.CurMagCount < Ammo.MagSize)
            {
                int previous = Ammo.CurMagCount;
                Thing supply = null;
                if (Ammo.UseAmmo)
                {
                    var ammoDef = Ammo.CurrentAmmo ?? Ammo.SelectedAmmo ?? throw new Unavailable("missing CE ammunition");
                    supply = ThingMaker.MakeThing(ammoDef);
                    supply.stackCount = Math.Min(ammoDef.stackLimit, Ammo.MagSize - previous);
                }
                Ammo.LoadAmmo(supply);
                if (Ammo.CurMagCount <= previous || ++loaded > 2048) throw new Unavailable("CE load stalled");
            }
            before = Ammo.CurMagCount;
            cost = Math.Max(1, Ammo.CurAmmoSet?.ammoConsumedPerShot ?? 1);
            ammoType = Ammo.CurrentAmmo?.defName ?? "none";
            if (before != Ammo.MagSize) throw new Unavailable("cannot fill magazine");
        }
        if (empty && (before <= 0 || melee || ability != null))
            throw new Unavailable("no ranged CE magazine for empty control", "SKIP");
        if (empty && Ammo.UseAmmo && Ammo.HasAmmo) throw new Unavailable("reserve ammo present");
        chargeBefore = ChargeCount;
        fuelBefore = fuel?.Fuel ?? -1;
        ImpactEffect = expected?.GetModExtension<Projectile_BeamWithEffect_Extension>()?.impactEffecter
            ?? expected?.GetModExtension<Projectile_BulletWithEffect_Extension>()?.impactEffecter;
    }

    private int ChargeCount => charges?.RemainingCharges ?? abilityMagazine?.Charges ??
        (ability?.UsesCharges == true ? ability.RemainingCharges : -1);

    private void Cast()
    {
        if (component != null)
        {
            CastComponent();
            return;
        }
        if (coaxial)
        {
            var turret = (Building_TurretGunHasSpeed)caster;
            if (turret.UsesIndependentCoaxialAmmo && turret.CoaxialAmmoCount == 0)
                turret.LoadCoaxialAmmo(ThingMaker.MakeThing(turret.CoaxialAmmoThingDef));
            coaxBefore = turret.CoaxialAmmoCount;
            turret.PrepareSustainedShootTarget(aim);
            phase = "coax";
            measuring = true;
            AccessTools.DeclaredMethod(typeof(Building_TurretGunHasSpeed), "TickCoaxialWeapon").Invoke(turret, null);
            coaxAfter = turret.CoaxialAmmoCount;
            AccessTools.Field(turret.GetType(), "holdFire")?.SetValue(turret, true);
            accepted = primaryShots > 0;
            return;
        }

        phase = "ready";
        if (ability != null && (!ability.CanCast || !ability.CanApplyOn(aim)))
            throw new Unavailable("ability cannot cast/apply");
        canHit = Action.CanHitTarget(aim);
        if (canHit != true) throw new Unavailable("no valid shot on fixture");
        if (empty)
        {
            loadedAvailable = Action.Available();
            if (loadedAvailable != true) throw new Unavailable("loaded control unavailable");
            Ammo.CurMagCount = 0;
            before = Ammo.CurMagCount;
            if (before != 0 || Ammo.CanBeFiredNow) throw new Unavailable("cannot establish dry control");
        }
        available = Action.Available();
        if (!empty && available != true) throw new Unavailable("verb unavailable");
        if (caster is Pawn pawn)
        {
            if (melee && !Action.IsStillUsableBy(pawn)) throw new Unavailable("melee tool unusable by carrier");
            pawn.stances.SetStance(new Stance_Mobile());
        }
        if (caster is Pawn actor && actor.skills != null)
            fixture += $"/S{actor.skills.GetSkill(SkillDefOf.Shooting).Level}/M{actor.skills.GetSkill(SkillDefOf.Melee).Level}" +
                $"/sight{actor.health.capacities.GetLevel(PawnCapacityDefOf.Sight):0.##}/manip{actor.health.capacities.GetLevel(PawnCapacityDefOf.Manipulation):0.##}";
        phase = "cast";
        measuring = true;
        if (row.Mode == "manual")
        {
            CastManual();
            return;
        }
        if (EquipmentSwing) Swing((Pawn)caster);
        else accepted = Action.TryStartCastOn(aim, surpriseAttack: melee);
        phase = "flight";
    }

    private bool IsLaser => !melee && row.DefName is ("KT_Pistol" or "KT_SMG" or "KT_HSMG" or "KT_AR");
}
