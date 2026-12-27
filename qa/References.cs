// Offline .NET SDK helper. Inspect PE metadata without loading any game or mod assembly.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

var available = new Dictionary<string, Version>();
var methods = args.SelectMany(pair => pair.Split(' ')).ToHashSet();
bool factionRedirect = false, factionReader = false;
var readers = new Dictionary<string, bool> {
    ["UFHI.Arms.BackpackScan.ReturnedBy"] = false,
    ["UFHI.Turrets.LaserAds.ReturnedBy"] = false
};
var hooks = new HashSet<string>
{
    "UFHIMapProbe.CheckEmpty()", "UFHIMapProbe.magazine", "UFHIMapProbe.shooter",
    "UFHIMapProbe.Equip(gun)",
    "CombatExtended.Verb_MeleeAttackCE.DamageInfosToApply(target,isCrit)",
    "CombatExtended.CompTacticalManager.TryStartCastChecks(verb,castTarg,destTarg)",
    "CombatExtended.AI.CompReload.StartCastChecks(verb,castTarg,destTarg)",
    "KT_Setting.SimpleClass+Ado.Doing()",
    "SRA.Projectile_MultiExplosive.Impact(hitThing,blockedByShield)",
    "SRA.Projectile_MultiExplosive.Explode()",
    "SRA.Projectile_MultiExplosive.LaunchAdditionalBullets(properties)",
    "Verse.Explosion.StartExplosion(explosionSound,ignoredThings)",
    "SRA.ExplosionWithProcessing.StartExplosion(explosionSound,ignoredThings)",
    "SRA.Projectile_MultiExplosive.ExecuteExplosion(properties)",
    "CombatExtended.ProjectileCE_HeightFuse.armed",
    "CombatExtended.ProjectileCE_HeightFuse.HeightFuseAirBurst()",
    "CombatExtended.ProjectileCE.Impact(hitThing)",
    "CombatExtended.ProjectileCE.Launch(launcher,origin,shotAngle,shotRotation,shotHeight,shotSpeed,equipment,distance)",
    "CombatExtended.ProjectileCE.InterceptProjectile(interceptor,impactPosition,destroyCompletely)",
    "CombatExtended.CompFragments.Throw(pos,map,instigator,scaleFactor)",
    "CombatExtended.CompFragments.FragRoutine(pos,map,height,instigator,frag,fragSpeedFactor,fragShadowChance,fragAngleRange,fragXZAngleRange,minCollisionDistance,canTargetSelf)",
    "CombatExtended.ExplosionCE.StartExplosionCE(explosionSound,ignoredThings)",
    "DeflectorShields.ShieldNetwork.HitDome(point,rawDamage)",
    "TurbojetBackpack.CompInterceptorSystem.TryFindAndIntercept(pawn)",
    "TurbojetBackpack.CompInterceptorSystem.engagedTargets",
    "SRA.CompLaserADS.TryFindTarget_AntiAir()",
    "SRA.CompLaserADS.ProcessAntiAirTick()",
    "SRA.HediffComp_WeaponSwitcher.SwitchToWeapon(newWeaponDef)",
    "SRA.Verb_MeleeAttackDamage_AOE.TargetPawns()",
    "SRA.Verb_MeleeAttackDamage_AOE.GetNonMissChance(target)",
    "SRA.Verb_MeleeAttackDamage_AOE.CreateCombatLog(rulePackGetter,alwaysShow,target)",
    "Verse.Thing.TakeDamage(dinfo)",
    "CombatExtended.Verb_MeleeAttackCE.ApplyMeleeDamageToTarget(target)",
    "CombatExtended.ArmorUtilityCE.GetAfterArmorDamage(originalDinfo,pawn,hitPart,armorDeflected,armorReduced,shieldAbsorbed)",
    "CombatExtended.ArmorUtilityCE.GetDeflectDamageInfo(dinfo,hitPart,dmgAmount,penAmount,partialPen)",
    "CombatExtended.ArmorUtilityCE.TryPenetrateArmor(def,armorAmount,penAmount,dmgAmount,armor,partDensity)",
    "UFHI.Gear.Verb_MeleeAreaCE.ApplyMeleeDamageToTarget(target)",
    "SRA.HediffComp_SRABarrier.AbsorbDamage(dinfo,rippleHandled)",
    "TurbojetBackpack.CompTurbojetShield.PostPreApplyDamage(dinfo,absorbed)",
    "Verse.Projectile.Launch(launcher,origin,usedTarget,intendedTarget,hitFlags,preventFriendlyFire,equipment,targetCoverDef)",
    "RimWorld.CompApparelReloadable.UsedOnce()",
    "CombatExtended.CompAmmoUser.Notify_ShotFired(ammoConsumedPerShot)",
    "CombatExtended.ProjectileCE.CheckIntercept(interceptorThing,interceptorComp,withDebug)",
    "SRA.Verb_ShootWithOffset.TryCastShot()",
    "SRA.Verb_ShootWithOffset.GetRemoteArtilleryFuelComp()",
    "CombatExtended.StatWorker_AmmoConsumedPerShotCount.GetExplanationUnfinalized(req,numberSense)",
    "UFHI.Turrets.NativeShot.Available(__instance,__result)",
    "UFHI.Turrets.NativeShot.BeforeCastShot(__instance,__state)",
    "UFHI.Turrets.NativeShot.Fired(__instance,__state,__result,__runOriginal)",
    "UFHI.Turrets.NativeShot.RemoteFuel(__instance,__result)",
    "UFHI.Turrets.NativeShot.ShotgunCost(req,__result)",
    "SRA.Building_TurretGunHasSpeed.SpawnSetup(map,respawningAfterLoad)",
    "Verse.Verb_LaunchProjectile.Available()",
    "DeflectorShields.DeflectorShieldController.Enabled",
    "DeflectorShields.DeflectorShieldController.ReflectionEnabled",
    "DeflectorShields.DeflectorShieldController.BlastSuppressionEnabled",
    "DeflectorShields.DeflectorShieldController.Mode",
    "DeflectorShields.DeflectorShieldProjector.Order",
    "DeflectorShields.ShieldGrid.Group(d)",
    "DeflectorShields.ShieldGrid.Refresh(g,tick,rechargeDue)",
    "DeflectorShields.ShieldNetwork.get_Active()",
    "DeflectorShields.ShieldNetwork.energy",
    "DeflectorShields.ShieldNetwork.HitSurface(span,point,rawDamage,origin)",
    "DeflectorShields.ProjectileReflection.TryReturn(shot,controller,contact,rim)",
    "UFHI.Shields.ReturnFlight.Redirect(shot,plan,height,controllerId)"
};

void Inspect(string path, string stage = null)
{
    using var stream = File.OpenRead(path);
    using var pe = new PEReader(stream);
    var reader = pe.GetMetadataReader();
    var assembly = reader.GetAssemblyDefinition();
    string name = reader.GetString(assembly.Name);
    if (stage == null)
    {
        if (!name.StartsWith("UFHI.") && !name.StartsWith("UFHICE."))
            available.Add(name, assembly.Version);
    }
    else
    {
        foreach (var handle in reader.AssemblyReferences)
        {
            var reference = reader.GetAssemblyReference(handle);
            var target = reader.GetString(reference.Name);
            if (!available.TryGetValue(target, out var version) || version != reference.Version)
                throw new InvalidDataException($"{stage} unresolved {target} {reference.Version}");
            Console.WriteLine($"{stage} {target} {version}");
        }
    }
    if (stage == "load") return;
    string FullName(TypeDefinition type)
    {
        var parent = type.GetDeclaringType();
        string name = reader.GetString(type.Name);
        if (!parent.IsNil) return FullName(reader.GetTypeDefinition(parent)) + "+" + name;
        return (reader.GetString(type.Namespace) + "." + name).TrimStart('.');
    }
    foreach (var handle in reader.TypeDefinitions)
    {
        var type = reader.GetTypeDefinition(handle);
        string full = FullName(type);
        if (!hooks.Concat(methods).Concat(readers.Keys).Any(key => key.StartsWith(full + ".", StringComparison.Ordinal))) continue;
        foreach (var field in type.GetFields())
        {
            string id = full + "." + reader.GetString(reader.GetFieldDefinition(field).Name);
            if (readers.ContainsKey(id)) readers[id] = true;
            if (hooks.Remove(id)) Console.WriteLine("field " + id);
        }
        foreach (var method in type.GetMethods())
        {
            var member = reader.GetMethodDefinition(method);
            methods.Remove(full + "." + reader.GetString(member.Name));
            var parameters = member.GetParameters().Select(p => reader.GetParameter(p))
                .Where(p => p.SequenceNumber > 0).Select(p => reader.GetString(p.Name));
            string id = $"{full}.{reader.GetString(member.Name)}({string.Join(",", parameters)})";
            if (id == "UFHI.Shields.ReturnFlight.Redirect(shot,plan,height,controller)")
            {
                hooks.Remove("UFHI.Shields.ReturnFlight.Redirect(shot,plan,height,controllerId)");
                Console.WriteLine("method " + id);
                factionRedirect = true;
            }
            if (id == "UFHI.Shields.ReturnFlight.ReturnedBy(shot,observer)") factionReader = true;
            if (hooks.Remove(id)) Console.WriteLine("method " + id);
        }
    }
}

foreach (string file in Directory.GetFiles("/refs", "*.dll").OrderBy(f => f)) Inspect(file);
foreach (string stage in new[] { "load", "map" }) Inspect($"/work/{stage}/probe/Assemblies/Check.dll", stage);
if (hooks.Count != 0) throw new InvalidDataException("Missing hooks " + string.Join(" ", hooks));
if (methods.Count != 0) throw new InvalidDataException("Missing methods " + string.Join(" ", methods));
if (factionRedirect != factionReader) throw new InvalidDataException("Inconsistent reflector API");
Console.WriteLine("return-api UFHI.Shields.ReturnFlight.ReturnedBy " + factionReader);
foreach (var reader in readers) Console.WriteLine($"return-api {reader.Key} {reader.Value}");
foreach (var pair in args) Console.WriteLine("metadata pair " + pair);
