using System;
using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using HarmonyLib;
using RimWorld;
using SRA;
using Verse;
using Verse.AI;

namespace UFHIWeaponQA;

internal sealed partial class Trial
{
    private Thing caster, weapon, target;
    private CompApparelReloadable charges;
    private CompRefuelable fuel;
    private CompShield belt;
    private ThingDef expected;
    private Ability ability;
    private bool melee, coaxial, switched;
    private string carrier, binding;
    private IntVec3 origin, end;
    private int distance;
    private readonly List<Pawn> actors = new();
    private bool SupervisedMech => row.Scenario == "basic" && row.Kind == "mech" &&
        (row.DefName == "KT_Main_battlewalker_war_tramples" ||
         row.Owner == "KT_Main_battlewalker" && row.DefName is ("KT_Main_battlewalker_EMPlauncher" or "KT_Main_battlewalker_main_gun")
         || row.DefName == "UFC_BIO_CATGIRL_Laser" && row.Owner == "UFC_BCG_Ranger");
    private bool HostileMech => row.Scenario == "basic" && !SupervisedMech && (row.DefName == "KT_TerrorRoar_biocat"
        || row.Kind == "mech" && row.DefName is ("KT_BIO_CATGIRL_Grenadelauncher" or "KT_Main_battlewalker_machinegun"
            or "KT_Main_battlewalker_main_gun" or "UFC_BIO_CATGIRL_Laser"));
    private bool AreaTargets => row.Kind == "strike" || mount >= 0 || row.DefName.Contains("Airstrike")
        || row.DefName.Contains("BezierMissile");
    private bool meleeEmp, meleeSedative;
    private string toolEffects, laneEvidence, bindingEvidence;
    private bool Sedative => melee ? meleeSedative : row.DefName.Contains("Narcotic") || row.DefName.Contains("Tranquilizer")
        || row.Mode.EndsWith("_Narcotic");
    private bool Emp => melee ? meleeEmp : row.DefName.Contains("EMP") || expected?.projectile?.damageDef == DamageDefOf.EMP;

    private void ReadMeleeEffects()
    {
        var tool = Action.tool;
        var capacity = Action.maneuver.requiredCapacity;
        var main = Action.verbProps.meleeDamageDef;
        if (!tool.capacities.Contains(capacity) || main == null)
            throw new Unavailable("missing melee capacity or damage definition");
        var regular = tool.extraMeleeDamages ?? new List<ExtraDamage>();
        var surprise = tool.surpriseAttack?.extraMeleeDamages ?? new List<ExtraDamage>();
        var extras = regular.Concat(surprise)
            .Where(x => x.chance > 0 && x.amount > 0).ToArray();
        if (extras.Any(x => x.def == null)) throw new Unavailable("unresolved extra damage");
        // CE enumerates regular extras only. Exosuit.DoSweep constructs its
        // own Stun and Cut and never enumerates either Tool extra list.
        if (SwordSweep && (capacity.defName != "WG_HeavySweep" || Action.GetType().FullName != "Exosuit.Verb_MeleeSweep"))
            throw new Unavailable("unexpected fifth sword maneuver");
        var applied = SwordSweep ? Array.Empty<ExtraDamage>() :
            Action is Verb_MeleeAttackCE ? extras.Where(regular.Contains).ToArray() : extras;
        var damage = applied.Select(x => x.def).Prepend(main).ToArray();
        bool Anesthetic(HediffDef h) => h?.defName == "Anesthetic";
        meleeEmp = damage.Contains(DamageDefOf.EMP);
        meleeSedative = Anesthetic(tool.hediff) || damage.Any(d =>
            Anesthetic(d.hediff) || Anesthetic(d.hediffSkin) || Anesthetic(d.hediffSolid) ||
            d.additionalHediffs?.Any(x => Anesthetic(x.hediff)) == true ||
            d.additionalHediffsThisPart?.Any(Anesthetic) == true);
        toolEffects = $"capacity={capacity.defName} mainDmg={main.defName} " +
            $"extras={string.Join(",", extras.Select(x => $"{x.def.defName}/{x.amount}/{x.chance}"))} " +
            $"declaredEMP={extras.Any(x => x.def == DamageDefOf.EMP)} extraRoute={(SwordSweep ? "native-sweep" : Action is Verb_MeleeAttackCE ? "CE" : "native")} " +
            $"needEmp={meleeEmp} needAnesthetic={meleeSedative}";
    }
    private bool Jump => Action is Verb_Jump or Verb_CastAbilityJump || row.DefName.Contains("jump", StringComparison.OrdinalIgnoreCase)
        || row.DefName.Contains("dash", StringComparison.OrdinalIgnoreCase);

    private static T Require<T>(string name) where T : Def =>
        DefDatabase<T>.GetNamedSilentFail(name) ?? throw new Unavailable("missing " + typeof(T).Name + "=" + name);

    private static ThingWithComps Make(ThingDef def)
    {
        var thing = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
        thing.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
        return thing as ThingWithComps ?? throw new Unavailable("not equippable " + def.defName);
    }

    private bool Clear(IntVec3 c) => c.InBounds(map) && !c.Fogged(map) && !c.Roofed(map) &&
        c.Standable(map) && c.GetThingList(map).All(t => t is Filth or Plant);

    private void Lane(ThingDef building, VerbProperties props)
    {
        int min = (int)Math.Ceiling(props?.minRange ?? 0);
        int max = (int)Math.Floor(props?.range ?? 0);
        distance = melee ? 1 : Math.Max(min + 1, max > 0 ? Math.Min(7, max) : 7);
        if (row.IsLance) distance = 32;
        if (row.Mode.StartsWith("pulse")) distance = 30;
        if (row.Family == "flyover" && max >= 35) distance = 35;
        if (max > 0 && distance > max && min <= max) distance = max;
        if (coaxial)
        {
            var ext = building?.building?.turretGunDef?.GetModExtension<ModExtension_CoaxialWeapon>()
                ?? building?.GetModExtension<ModExtension_CoaxialWeapon>();
            if (ext?.projectile == null) throw new Unavailable("no coaxial extension");
            distance = Math.Max(12, (int)Math.Ceiling(ext.minRange) + 2);
            expected = ext.projectile;
        }
        if (row.Mode == "intercept") distance = 55;
        int tail = row.IsLance ? 54 : 4;
        if (distance + tail + 22 > map.Size.z)
            throw new Unavailable($"map too short minRange={min} height={map.Size.z}");
        var start = map.Center - IntVec3.North * ((distance + tail) / 2);
        // Translate only before spawning a turret. Keep range, direction, target
        // layout and the complete footprint/LOS requirements identical.
        int span = row.Kind == "turret" && building != null ? 50 : 0;
        int blockedEnds = 0, blockedBase = 0, blockedSight = 0;
        int depth = span == 0 ? 0 : row.DefName == "Gun_KT_Massdriver" ? 18 : 10;
        string obstruction = null;
        for (int j = 0; j <= depth * 2; ++j)
        for (int i = 0; i <= span * 2; ++i)
        {
            int dx = (i + 1) / 2 * (i % 2 == 0 ? -1 : 1);
            int dz = (j + 1) / 2 * (j % 2 == 0 ? -1 : 1);
            origin = start + new IntVec3(dx, 0, dz);
            end = origin + IntVec3.North * distance;
            if (!Clear(origin) || !Clear(end) || !Clear(end + IntVec3.East)) blockedEnds++;
            else if (building != null && !GenAdj.OccupiedRect(origin, Rot4.North, building.Size).All(Clear))
            {
                blockedBase++;
                var c = GenAdj.OccupiedRect(origin, Rot4.North, building.Size).First(p => !Clear(p));
                if (obstruction == null && c.InBounds(map))
                    obstruction = $"{Coord(c)}/{c.GetTerrain(map).defName}/fog{c.Fogged(map)}/roof{c.Roofed(map)}/stand{c.Standable(map)}/" +
                        string.Join(",", c.GetThingList(map).Select(t => t.def.defName).Take(4));
            }
            else if (!GenSight.LineOfSight(origin, end, map)) blockedSight++;
            else
            {
                if (building != null)
                    laneEvidence = $"lane={Coord(origin)}->{Coord(end)} size={building.Size} los=True rejects={blockedEnds}/{blockedBase}/{blockedSight} obstruction={obstruction}";
                return;
            }
        }
        throw new Unavailable($"fixed lane obstructed ends={blockedEnds} footprint={blockedBase} sight={blockedSight} first={obstruction}");
    }

    private Pawn PawnAt(IntVec3 cell, string kind = null, bool enemy = false)
    {
        var def = string.IsNullOrEmpty(kind) ? PawnKindDefOf.Colonist : Require<PawnKindDef>(kind);
        var faction = enemy ? Faction.OfAncientsHostile : Faction.OfPlayer;
        // A colony mech without an overseer is non-hostile to both sides.
        // Use a real hostile mech and an opposing colony fixture for hostile-only effects.
        if (HostileMech)
            faction = !enemy ? Faction.OfMechanoids : def.RaceProps.IsMechanoid ? Faction.OfAncients : Faction.OfPlayer;
        bool colonist = def == PawnKindDefOf.Colonist;
        // The Ranger's tag can generate either heavy weapon. Require the native
        // loadout before selecting a tool, without adding a replacement weapon.
        bool rangerMelee = !enemy && melee && kind == "UFC_BCG_Ranger" &&
            row.DefName is "UFC_BIO_CATGIRL_AC" or "UFC_BIO_CATGIRL_Laser";
        var request = new PawnGenerationRequest(def, faction,
            forceGenerateNewPawn: true, canGeneratePawnRelations: false,
            mustBeCapableOfViolence: colonist, allowAddictions: false, forceNoGear: colonist,
            validatorPostGear: p => rangerMelee ? p.equipment?.Primary?.def.defName == row.DefName :
                !colonist || (p.health.capacities.GetLevel(PawnCapacityDefOf.Sight) >= 1 &&
                p.health.capacities.GetLevel(PawnCapacityDefOf.Manipulation) >= 1),
            fixedBiologicalAge: colonist ? 26 : null, fixedChronologicalAge: colonist ? 26 : null,
            fixedGender: colonist ? Gender.Male : null, forceBaselinerChance: colonist ? 1 : 0);
        Pawn pawn;
        Rand.PushState(unchecked(seed + 1031 * (actors.Count + 1)));
        try { pawn = PawnGenerator.GeneratePawn(request); }
        finally { Rand.PopState(); }
        actors.Add(pawn);
        if (rangerMelee)
        {
            bindingEvidence += $" generatedPrimary={pawn.equipment?.Primary?.def.defName}";
            if (pawn.equipment?.Primary?.def.defName != row.DefName)
                throw new Unavailable("requested Ranger loadout not generated");
        }
        if (actors.Count == 1)
            fixture = $"{def.defName}/{pawn.gender}/{pawn.ageTracker.AgeBiologicalYears}";
        if (def == PawnKindDefOf.Colonist)
        {
            pawn.skills.GetSkill(SkillDefOf.Shooting).Level = 20;
            pawn.skills.GetSkill(SkillDefOf.Melee).Level = 20;
            if (pawn.health.capacities.GetLevel(PawnCapacityDefOf.Sight) < 1 ||
                pawn.health.capacities.GetLevel(PawnCapacityDefOf.Manipulation) < 1)
                throw new Unavailable("impaired colonist fixture");
            pawn.equipment.DestroyAllEquipment();
            pawn.apparel.DestroyAll();
            pawn.inventory.innerContainer.ClearAndDestroyContents();
        }
        GenSpawn.Spawn(pawn, cell, map);
        if (!enemy && !HostileMech && pawn.drafter != null) pawn.drafter.Drafted = true;
        // Wait_MaintainPosture can auto-swing a different tool during SetStance.
        // Melee starts immediately, before either pawn needs an AI wait job.
        if (pawn.jobs != null && !melee)
        {
            var wait = JobMaker.MakeJob(enemy || HostileMech ? JobDefOf.Wait : JobDefOf.Wait_MaintainPosture);
            if (row.Mode == "intercept" || row.Kind == "mech" || jetCombat)
                wait.canUseRangedWeapon = false;
            wait.expiryInterval = 24000;
            pawn.jobs.StartJob(wait, JobCondition.InterruptForced);
        }
        return pawn;
    }

    private static Apparel Wear(Pawn pawn, ThingDef def)
    {
        if (Make(def) is not Apparel item) throw new Unavailable("not apparel " + def.defName);
        pawn.apparel.Wear(item);
        if (item.Wearer != pawn) throw new Unavailable("could not wear " + def.defName);
        return item;
    }

    private Thing Wall(IntVec3 position, Map arena = null)
    {
        var wall = ThingMaker.MakeThing(ThingDefOf.Wall,
            row.Scenario == "fragile" ? ThingDefOf.WoodLog : ThingDefOf.Steel);
        wall.SetFaction(HostileMech ? Faction.OfPlayer : Faction.OfAncientsHostile);
        if (row.Scenario == "fragile") wall.HitPoints = 1;
        GenSpawn.Spawn(wall, position, arena ?? map);
        Targets.Add(wall);
        return wall;
    }

    private bool heavyEmp;

    private void TargetsForAction()
    {
        if (heavyEmp && (!melee || !Emp)) throw new Unavailable("tool has no active EMP path");
        if (row.IsLance && row.Scenario is "bare" or "fragile")
        {
            var floor = Require<TerrainDef>("WoodPlankFloor");
            foreach (var cell in CellRect.CenteredOn(end, 7, 45))
            {
                if (!Clear(cell) || cell.GetFirstThing<Fire>(map) != null)
                    throw new Unavailable("occupied ignition lane");
                map.terrainGrid.SetTerrain(cell, floor);
            }
            bindingEvidence += $" cleanFloor={FireUtility.ChanceToStartFireIn(end, map)} " +
                $"groundFlag={Action.verbProps.beamSetsGroundOnFire}";
            if (FireUtility.ChanceToStartFireIn(end, map) <= 0) throw new Unavailable("nonflammable lane");
            if (row.Scenario == "bare") return;
        }
        if (row.IsLance && row.Scenario is ("basic" or "fragile"))
        {
            // A location keeps the beam alive when the first obstruction is destroyed.
            // Leave several fresh victims along the native custom trajectory.
            target = Wall(end);
            Wall(end - IntVec3.North * 6);
            Wall(end + IntVec3.North * 8);
            Wall(end + IntVec3.North * 21);
            if (row.Scenario == "fragile")
            {
                // Unprotected pawns exercise despawn. Real charged belts give
                // separate flammable pawns a chance to survive the first hit.
                foreach (int offset in new[] { 14, 17, 4, 11 })
                {
                    var pawn = PawnAt(end + IntVec3.North * offset, enemy: true);
                    Targets.Add(pawn);
                    if (offset is 4 or 11)
                        beamBelts.Add(Wear(pawn, Require<ThingDef>("Apparel_ShieldBelt")).TryGetComp<CompShield>()
                            ?? throw new Unavailable("beam control shield missing"));
                }
            }
            return;
        }
        if (Sedative || Emp || melee || ability != null || component != null ||
            row.Scenario == "basic" && row.DefName is ("UFC_GrenadeLauncher_FLAME" or "Gun_KTDOOMCANNON") || row.Scenario is "armor" or "shield" ||
            Action?.verbProps.targetParams is { canTargetBuildings: false, canTargetPawns: true })
        {
            string victimKind = null;
            if (Emp && row.Scenario == "basic")
            {
                // Survive the initial cut long enough to receive the actual extra EMP.
                // The grenade target uses a melee mech so retaliation does not run a CE ranged scan.
                victimKind = heavyEmp ? "Mech_Apocriton" : melee ? "Mech_Warqueen" :
                    row.DefName == "UFC_GrenadeLauncher_EMP" ? "Mech_Scyther" : "Mech_Lancer";
                bindingEvidence += $" empVictim={victimKind}";
            }
            if (SwordSweep && row.Scenario == "basic") victimKind = "Mech_CentipedeBlaster";
            var victim = PawnAt(end, victimKind, true);
            if (heavyEmp)
            {
                if (!victim.RaceProps.IsMechanoid || victim.HealthScale < 5f)
                    throw new Unavailable("missing superheavy mech target");
                bindingEvidence += $" heavyScale={victim.HealthScale} heavyHP={victim.health.hediffSet.GetPartHealth(victim.RaceProps.body.corePart)}";
            }
            target = victim;
            Targets.Add(victim);
            if (row.Scenario == "armor") Plate = Wear(victim, Require<ThingDef>("Apparel_PowerArmor"));
            if (row.Scenario == "shield")
            {
                belt = Wear(victim, Require<ThingDef>("Apparel_ShieldBelt")).TryGetComp<CompShield>();
                if (belt == null) throw new Unavailable("shield component absent");
            }
            string capacity = Action?.maneuver?.requiredCapacity?.defName;
            if (melee && (capacity?.Contains("AOE") == true || capacity == "WG_HeavySweep"))
            {
                var second = PawnAt(end + (SwordSweep ? IntVec3.North : IntVec3.East), enemy: true);
                Targets.Add(second);
                if (SwordDiagnostic && row.Scenario == "deflect")
                    foreach (var armored in new[] { victim, second })
                    {
                        Wear(armored, Require<ThingDef>("KT_SK_Powerarmor"));
                        Wear(armored, Require<ThingDef>("KT_SK_helmet"));
                    }
            }
        }
        else if ((HostileMech || SupervisedMech) && row.DefName is ("KT_BIO_CATGIRL_Grenadelauncher" or "KT_Main_battlewalker_main_gun"
            or "KT_Main_battlewalker_machinegun" or "UFC_BIO_CATGIRL_Laser"))
        {
            target = Make(Require<ThingDef>("SolarGenerator"));
            target.SetFaction(HostileMech ? Faction.OfPlayer : Faction.OfAncientsHostile);
            GenSpawn.Spawn(target, end, map, Rot4.North);
            Targets.Add(target);
        }
        else target = Wall(end);
        if (jetCombat && row.DefName == "TurbojetJump_Ability")
            foreach (var offset in new[] { IntVec3.North, IntVec3.South, IntVec3.East })
                Targets.Add(PawnAt(end + IntVec3.East + offset, enemy: true));
        if (row.Scenario == "basic" && row.DefName == "KT_TerrorRoar_biocat")
            foreach (var cell in GenRadial.RadialCellsAround(origin, 5, false).Where(c => c.DistanceTo(origin) > 3 && Clear(c)).Take(5))
                Targets.Add(PawnAt(cell, enemy: true));
        if (AreaTargets && row.Scenario == "basic")
        {
            Scatter(map, end, mount == 3 ? 72 : mount >= 0 ? 48 : 12, mount >= 0 ? 12 : 4);
            if (mount >= 0)
            {
                // A narrow strafing corridor and separate living targets for sector guns.
                for (int i = -45; i <= 45; i += 3)
                {
                    var c = end + IntVec3.East * i;
                    if (Clear(c)) Wall(c);
                }
            }
        }
        if (HostileMech || SupervisedMech)
        {
            bindingEvidence += $" actorFaction={caster.Faction?.def.defName} hostileTargets={Targets.Count(t => caster.HostileTo(t))}/{Targets.Count}";
            if (!caster.HostileTo(target)) throw new Unavailable("target not hostile to mech");
        }
        if (row.Scenario == "basic" && row.DefName == "Gun_KT_Firefigher")
        {
            var wood = ThingMaker.MakeThing(ThingDefOf.WoodLog);
            wood.stackCount = 25;
            GenSpawn.Spawn(wood, end + IntVec3.East, map);
            FireUtility.TryStartFireIn(end + IntVec3.East, map, 1f, null);
            fireTarget = (end + IntVec3.East).GetFirstThing<Fire>(map);
            if (fireTarget == null) throw new Unavailable("no test fire");
        }
    }

    private Fire fireTarget;

    private void Scatter(Map arena, IntVec3 center, int radius, int step)
    {
        for (int x = -radius; x <= radius; x += step)
        for (int z = -radius; z <= radius; z += step)
        {
            var c = center + new IntVec3(x, 0, z);
            if (c == center || !c.InBounds(arena) || c.DistanceToEdge(arena) < 10 ||
                !c.Standable(arena) || c.Roofed(arena) || (arena == map && c.DistanceTo(origin) < 6)) continue;
            if (mount >= 0 && (x + z) % (step * 3) == 0)
                Targets.Add(PawnAt(c, enemy: true));
            else Wall(c, arena);
        }
    }

    private static string BaseForm(string name) => name switch
    {
        "KT_ChainSword_AOE" => "KT_ChainSword",
        "KT_SealRailgun" or "KT_SealScythe" => "KT_SealMG",
        "KT_HPLASMA_Grenade" => "KT_HPLASMA",
        _ when name.StartsWith("UFC_GrenadeLauncher_") => "UFC_GrenadeLauncher",
        _ => name
    };

    private void Equip(Pawn pawn, ThingDef gun)
    {
        if (pawn.equipment == null) throw new Unavailable("carrier lacks equipment tracker");
        var old = pawn.equipment.Primary;
        if (old?.def == gun)
        {
            weapon = old;
            binding = "generated";
            return;
        }
        var switcher = pawn.health.hediffSet.hediffs.Select(h => h.TryGetComp<HediffComp_WeaponSwitcher>())
            .FirstOrDefault(s => s != null && s.LinkedWeapons.Contains(gun) && s.LinkedWeapons.Contains(old?.def));
        if (old != null && switcher != null)
        {
            AccessTools.DeclaredMethod(typeof(HediffComp_WeaponSwitcher), "SwitchToWeapon")
                .Invoke(switcher, new object[] { gun });
            if (!old.Destroyed || pawn.equipment.Primary?.def != gun)
                throw new InvalidOperationException("SRA switch left wrong equipment");
            binding = old.def.defName + "->" + gun.defName;
            switched = true;
        }
        else
        {
            if (old != null) pawn.equipment.DestroyAllEquipment();
            pawn.equipment.AddEquipment(Make(gun));
            binding = "equipped";
        }
        weapon = pawn.equipment.Primary;
    }

    private void AttachOverseer(Pawn mech, ThingDef selected)
    {
        var overseer = PawnAt(origin - IntVec3.North * 6);
        overseer.health.AddHediff(HediffDefOf.MechlinkImplant, overseer.health.hediffSet.GetBrain());
        Wear(overseer, Require<ThingDef>("Apparel_MechlordSuit"));
        if (overseer.mechanitor == null || mech.OverseerSubject == null)
            throw new Unavailable("missing mechanitor or subject");
        overseer.relations.AddDirectRelation(PawnRelationDefOf.Overseer, mech);
        overseer.mechanitor.Notify_BandwidthChanged();
        if (!mech.IsColonyMechPlayerControlled || !overseer.mechanitor.ControlledPawns.Contains(mech))
            throw new Unavailable("overseer control not established");
        var held = new List<string>();
        foreach (var turret in mech.AllComps.OfType<CompTurretGun>().Where(t => t.gun?.def != selected))
        {
            var toggle = turret.CompGetGizmosExtra().OfType<Command_Toggle>().SingleOrDefault();
            if (toggle?.isActive() == true && !toggle.Disabled) toggle.toggleAction();
            if (toggle?.isActive() != false) throw new Unavailable("secondary gun still active");
            held.Add(turret.Props.turretDef.defName);
        }
        bindingEvidence = $"overseen=True bandwidth={overseer.mechanitor.UsedBandwidth}/{overseer.mechanitor.TotalBandwidth} held={string.Join(",", held)}";
    }

    private void BindPawn(ThingDef def, ThingDef owner)
    {
        string kind = row.Owner == "" ? null : DefDatabase<PawnKindDef>.GetNamedSilentFail(row.Owner)?.defName;
        if (row.Owner != "" && kind == null && owner?.IsApparel != true)
            throw new Unavailable("unknown carrier " + row.Owner);
        var pawn = PawnAt(origin, kind);
        caster = pawn;
        carrier = pawn.kindDef.defName;
        if (SupervisedMech) AttachOverseer(pawn, def);
        if (def.race != null)
        {
            if (pawn.def != def) throw new Unavailable("pawn race mismatch");
            weapon = pawn;
            binding = "body";
            Select(pawn.verbTracker.AllVerbs);
            return;
        }
        if (def.IsApparel)
        {
            weapon = def.defName is Frame or "KTMD_Apparel_ShoulderCannon" ? WearDragoon(pawn, def) : Wear(pawn, def);
            charges = weapon.TryGetComp<CompApparelReloadable>();
            binding = "apparel";
            if (melee)
            {
                var availableMelee = pawn.meleeVerbs.GetUpdatedAvailableVerbsList(false).Select(entry => entry.verb).ToList();
                var bound = availableMelee
                    .Concat(pawn.apparel.AllApparelVerbs)
                    .Concat(weapon.TryGetComp<CompEquippable>()?.AllVerbs ?? Enumerable.Empty<Verb>())
                    .Where(v => v.Caster == pawn && def.tools.Contains(v.tool)).Distinct().ToList();
                bindingEvidence += $" worn={pawn.apparel.WornApparel.Contains((Apparel)weapon)} " +
                    $"comps={string.Join(",", ((ThingWithComps)weapon).AllComps.Select(c => c.GetType().Name))} " +
                    $"tools={string.Join(",", def.tools.Select(t => t.GetType().Name + "/" + t.linkedBodyPartsGroup?.defName + "/" + t.capacities.FirstOrDefault()?.defName))} " +
                    $"meleePool={availableMelee.Count} apparelVerbs={pawn.apparel.AllApparelVerbs.Count()} bound={bound.Count}";
                if (bound.Count == 0)
                    throw new Unavailable($"worn {def.defName} has {def.tools.Count} tools but no bound melee verbs " +
                        $"equippable={weapon.TryGetComp<CompEquippable>() != null} apparelOwner={weapon.TryGetComp<CompApparelVerbOwner>() != null}");
                Select(bound);
            }
            else
                Select(pawn.apparel.AllApparelVerbs.Where(v => v.EquipmentSource == weapon).ToList());
            return;
        }
        if (row.Pack == "dragoon")
        {
            if (owner?.IsApparel != true) throw new Unavailable("missing dragoon module");
            var module = WearDragoon(pawn, owner);
            var comp = module.AllComps.FirstOrDefault(c => c.GetType().FullName == "Exosuit.CompModuleWeapon");
            var actual = comp?.GetType().GetProperty("Weapon")?.GetValue(comp) as ThingWithComps;
            if (actual?.def != def)
                throw new Unavailable("module did not supply requested weapon");
            Call(Exo, "EquipModuleWeapon", pawn, comp);
            if (module.Wearer != pawn || pawn.equipment.Primary != actual)
                throw new Unavailable("native module did not equip generated weapon");
            weapon = actual;
            binding = "module/" + owner.defName;
        }
        else if (def.defName == "KT_JETPACK_TURRET_GUN")
        {
            if (owner?.IsApparel != true) throw new Unavailable("missing backpack");
            Wear(pawn, owner);
            weapon = pawn.health.hediffSet.hediffs.Select(h => h.TryGetComp<HediffComp_TopTurret>()?.gun)
                .FirstOrDefault(g => g?.def == def);
            binding = "top-turret";
        }
        else
        {
            weapon = pawn.AllComps.OfType<CompTurretGun>().Select(c => c.gun).FirstOrDefault(g => g?.def == def);
            if (weapon != null) binding = "mounted";
            else
            {
                if (pawn.AllComps.OfType<CompTurretGun>().Any(c => c.Props.turretDef == def))
                    throw new Unavailable("mounted gun not initialized");
                var initial = BaseForm(def.defName);
                var original = pawn.equipment?.Primary?.def;
                if (initial != def.defName) Equip(pawn, Require<ThingDef>(initial));
                Equip(pawn, def);
                if (initial != def.defName && !switched)
                    throw new Unavailable("no linked SRA switcher for " + initial);
                if (row.Family is "KT_BCG_Hediff" or "KT_battlewalker_Hediff" or "KT_AG_TANK_Hediff"
                    && original != def && !switched)
                    throw new Unavailable("mech switcher did not supply " + def.defName);
            }
        }
        if (weapon?.def != def) throw new Unavailable("carrier did not supply " + def.defName);
        if (melee && row.Pack == "ufpc" && kind != null && binding != "generated" && !switched)
            throw new Unavailable("mech did not natively supply requested melee weapon");
        var eq = weapon.TryGetComp<CompEquippable>() ?? throw new Unavailable("no CompEquippable");
        Select(eq.AllVerbs);
    }

    private void BindBuilding(ThingDef def, ThingDef owner)
    {
        if (owner.building?.turretGunDef != def) throw new Unavailable("turretGunDef mismatch");
        var turret = SpawnBuilding(owner) as Building_Turret ?? throw new Unavailable("unsupported building class");
        if (turret is Building_TurretGunHasSpeed sra)
        {
            if (!sra.Active) throw new Unavailable("SRA turret inactive");
            sra.curAngle = 0;
        }
        weapon = turret.AttackVerb?.EquipmentSource;
        if (weapon?.def != def) throw new Unavailable("turret did not create " + def.defName);
        binding = coaxial ? "coaxial" : "turret";
        if (coaxial) return;
        Select(weapon.TryGetComp<CompEquippable>().AllVerbs);
        if (Action != turret.AttackVerb) throw new Unavailable("unbound secondary turret verb");
    }

    private void Select(System.Collections.Generic.List<Verb> verbs)
    {
        if (melee)
        {
            string[] parts = row.Mode.Split('.');
            int i = Index(parts[0], "tool");
            var tools = weapon.def.tools;
            if (tools == null || i >= tools.Count || parts.Length > 2) throw new Unavailable("tool index absent");
            var tool = tools[i];
            string capacity = parts.Length == 2 ? parts[1] : tool.capacities?.FirstOrDefault()?.defName;
            if (row.Family != capacity && DefDatabase<ToolCapacityDef>.GetNamedSilentFail(row.Family) != null)
                throw new Unavailable($"catalog capacity={row.Family} live={capacity}");
            var actual = verbs.Where(v => v.tool == tool && v.maneuver?.requiredCapacity?.defName == capacity).ToList();
            if (capacity == null || actual.Count != 1)
                throw new Unavailable($"tool capacity={capacity} maneuvers={actual.Count}");
            Action = actual[0];
            if (!Action.verbProps.IsMeleeAttack) throw new Unavailable("not melee");
            binding += "/" + Action.maneuver?.requiredCapacity?.defName;
            ReadMeleeEffects();
            return;
        }
        bool alt = row.Mode.StartsWith("alt");
        int index = alt || row.Mode == "manual" ? 0 : Index(row.Mode, "verb");
        if (index >= weapon.def.Verbs.Count) throw new Unavailable("verb index absent");
        var props = weapon.def.Verbs[index];
        Action = verbs.SingleOrDefault(v => v.tool == null && v.verbProps == props)
            ?? throw new Unavailable("verb property is not bound");
        if (alt)
        {
            var offset = Action as Verb_ShootWithOffset ?? throw new Unavailable("no SRA selector");
            var modes = offset.MultiProjectileProps?.alternativeProjectiles;
            int slot = Index(row.Mode, "alt");
            if (modes == null || slot >= modes.Count) throw new Unavailable("alternative projectile absent");
            var mode = modes[slot];
            var menu = (FloatMenuOption)AccessTools.DeclaredMethod(typeof(Verb_ShootWithOffset),
                "CreateProjectileSelectionOption").Invoke(offset, new object[] { mode.projectile, mode });
            menu.action();
            if (offset.SelectedProjectile != mode.projectile) throw new InvalidOperationException("SRA selection failed");
            switched = true;
            expected = mode.projectile;
        }
        else expected = props.defaultProjectile;
    }

    private static int Index(string name, string prefix)
    {
        if (!name.StartsWith(prefix) || !int.TryParse(name.Substring(prefix.Length), out int n) || n < 1)
            throw new Unavailable("unknown mode " + name);
        return n - 1;
    }
}
