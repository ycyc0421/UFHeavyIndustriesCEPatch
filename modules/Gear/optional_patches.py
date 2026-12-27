"""Emit one candidate Gear patch on stdout. Never opens the installed mod."""
import argparse
import sys
from xml.etree import ElementTree as ET


def conditional(operations, path, operation):
    guard = ET.SubElement(operations, "li", Class="PatchOperationConditional")
    ET.SubElement(guard, "xpath").text = path
    match = ET.SubElement(guard, "match", Class="PatchOperation" + operation)
    ET.SubElement(match, "xpath").text = path
    return match


def set_class(operations, path, class_name):
    match = conditional(operations, path, "AttributeSet")
    ET.SubElement(match, "attribute").text = "Class"
    ET.SubElement(match, "value").text = class_name


def field(operations, path, operation, name, value):
    match = conditional(operations, path, operation)
    ET.SubElement(ET.SubElement(match, "value"), name).text = str(value)


def tools(operations, names, selector, sharp, blunt):
    defs = " or ".join(f'defName="{name}"' for name in names.split())
    path = f"Defs/ThingDef[{defs}]/tools/li[{selector}]"
    native = path + '[not(@Class) or @Class="Tool" or @Class="Verse.Tool"]'
    set_class(operations, native, "CombatExtended.ToolCE")
    for name, value in (("armorPenetrationSharp", sharp), ("armorPenetrationBlunt", blunt)):
        missing = path + f'[@Class="CombatExtended.ToolCE" and not({name})]'
        field(operations, missing, "Add", name, value)


def ufpc(operations):
    # Bind maneuvers independently of weapon availability. Respect custom verb classes.
    verbs = ('Defs/ManeuverDef[defName="UFC_Melee_AOE_III" or defName="UFC_Melee_SA_AOE" '
             'or defName="UFC_Melee_SA_AOE_BIG"][requiredCapacity=defName]/verb')
    original = 'verbClass="SRA.Verb_MeleeAttackDamage_AOE"'
    native = '[not(@Class) or @Class="VerbProperties" or @Class="Verse.VerbProperties"]'
    set_class(operations, verbs + f'[{original}]' + native, "CombatExtended.VerbPropertiesCE")
    field(operations, verbs + f'[@Class="CombatExtended.VerbPropertiesCE" and {original}]/verbClass',
          "Replace", "verbClass", "UFHI.Gear.Verb_MeleeAreaCE")

    tools(operations, "UFC_BIO_CATGIRL_sword", 'capacities/li="UFC_Melee_AOE_III"', 125, 80)
    tools(operations, "UFC_Shotgunaxe", 'capacities/li="KT_Melee_AOE_II"', 125, 80)
    tools(operations, "UFC_BIO_CATGIRL_sword UFC_Shotgunaxe", 'capacities/li="KT_Melee_AOE"', 125, 72)
    # Both black-axe tools use BIG. Identify the original profiles even if their order changes.
    for power, blunt in ((350, 95), (220, 80)):
        tools(operations, "UFC_Shotgunaxe_black",
              f'capacities/li="UFC_Melee_SA_AOE_BIG" and power={power}', 125, blunt)
    tools(operations, "UFC_BIO_Mugirl", 'capacities/li="UFC_Melee_AOE_III"', 375, 190)
    tools(operations, "UFC_BIO_Mugirl_Heavycannon", 'capacities/li="UFC_Melee_AOE_III"', 560, 270)
    tools(operations, "UFC_BIO_Mugirl_Heavycannon", 'capacities/li="KT_Melee_AOE"', 560, 245)
    tools(operations, "UFC_Revolver", 'capacities/li="Cut"', 60, 12)
    tools(operations, "UFC_Stunbaton", 'capacities/li="Blunt"', 0, 220)

    heavy = ("UFC_HMG UFC_GrenadeLauncher UFC_GrenadeLauncher_GAS UFC_GrenadeLauncher_EMP "
             "UFC_GrenadeLauncher_FLAME UFC_GrenadeLauncher_Narcotic")
    for names, stock, barrel in (
        ("UFC_SMG UFC_AR UFC_Flamethrower", 8, 5),
        ("UFC_Shotgun UFC_Railgun", 10, 6),
        (heavy, 12, 8),
        ("UFC_Missile", 5, 10),
        ("UFC_BIO_CATGIRL_AC UFC_BIO_CATGIRL_Laser", 45, 30),
    ):
        tools(operations, names, 'label="stock" and capacities/li="Blunt"', 0, stock)
        tools(operations, names, 'label="barrel" and capacities/li="Poke"', 0, barrel)


def dragoon(operations):
    tools(operations, "KTMD_25MMAC KTMD_ENERGYSword", 'capacities/li="KT_Melee_AOE_II"', 95, 48)
    tools(operations, "KTMD_25MMAC", 'capacities/li="Cut"', 42, 18)
    tools(operations, "KTMD_ENERGYSword", 'capacities/li="WG_HeavySweep"', 68, 34)
    sweep = ('Defs/ThingDef[defName="KTMD_ENERGYSword"]/comps/'
             'li[@Class="Exosuit.CompProperties_MeleeSweep" and damageDef="Cut"]/'
             'armorPenetration[number(.)=0.9]')
    field(operations, sweep, "Replace", "armorPenetration", 55)
    core = ('Defs/ThingDef[defName="KT_Apparel_PE2_Core" and @ParentName="DMS_ModuleApparelCore"]/'
            'comps[not(li/compClass="CompEquippable" or li/compClass="Verse.CompEquippable" '
            'or li/compClass="UFHI.Gear.CompFrameMelee")]')
    match = conditional(operations, core, "Add")
    entry = ET.SubElement(ET.SubElement(match, "value"), "li")
    ET.SubElement(entry, "compClass").text = "UFHI.Gear.CompFrameMelee"


def candidate(name):
    patch = ET.Element("Patch")
    root = ET.SubElement(patch, "Operation", Class="PatchOperationSequence")
    # DirectXmlToObject applies MayRequire when deserializing list entries.
    packages = "kindseal.ufpc" if name == "UFPC" else (
        "kindseal.mobiledragoon,aoba.deadmanswitch.mobiledragoon,aoba.exosuit.framework")
    gated = ET.SubElement(ET.SubElement(root, "operations"), "li",
                          Class="PatchOperationSequence", MayRequire=packages)
    build = ufpc if name == "UFPC" else dragoon
    build(ET.SubElement(gated, "operations"))
    return patch


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("name", choices=("UFPC", "Dragoon"))
    xml = candidate(parser.parse_args().name)
    ET.indent(xml, space="  ")
    ET.ElementTree(xml).write(sys.stdout.buffer, encoding="utf-8", xml_declaration=True)
    sys.stdout.buffer.write(b"\n")
