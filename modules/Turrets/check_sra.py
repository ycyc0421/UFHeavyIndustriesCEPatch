"""Inspect the two SRALib call sites used by Turrets without loading any assembly."""
from hashlib import sha256
from pathlib import Path
import re
import subprocess


WORKSHOP = Path.home() / ".local/share/Steam/steamapps/workshop/content/294100"
SRA = WORKSHOP / "3565275325/1.7/Assemblies/SRALib.dll"


def check_site(il, owner, name, parameters, expected_call):
    # Other SRA classes call the same vanilla helpers. Scope both the signature
    # and the instruction count to the named method on the declaring class.
    context = f"UFHI.Turrets SRA.{owner}.{name}"
    block, end, _ = il.partition(f"// end of class SRA.{owner}\n")
    if not end:
        raise ValueError(f"{context} declaring type missing")
    block = block.rsplit("\n.class ", 1)[-1]
    marker = f"// end of method {owner}::{name}\n"
    count = block.count(marker)
    if count != 1:
        raise ValueError(f"{context} expected 1 method, found {count}")

    method = block.partition(marker)[0].rsplit(".method ", 1)[-1]
    header, _, body = method.partition(") cil managed")
    signature = " ".join(header.split())
    # The argument positions matter to ldarg/ldarga, the parameter names do not.
    args = signature.partition(f"instance void {name} (")[2].strip()
    types = tuple(arg.rsplit(" ", 1)[0] for arg in args.split(", "))
    if types != parameters:
        raise ValueError(f"{context} expected instance void {name}({', '.join(parameters)}), found {signature})")

    calls = re.findall(r"^\s*(IL_\w+): (call\S* .+)$", body, re.MULTILINE)
    matches = [offset for offset, call in calls if call == expected_call]
    if len(matches) != 1:
        raise ValueError(f"{context} expected 1 '{expected_call}', found {len(matches)} at {matches}")
    print(f"{context} {matches[0]} {expected_call}")


def check_calls(il):
    il = il.replace("['Assembly-CSharp']", "")
    check_site(il, "Verb_SRAShootBeam", "TryApplyBeamFire", ("class Verse.Thing",),
               "call void RimWorld.FireUtility::TryAttachFire(class Verse.Thing, float32, class Verse.Thing)")
    check_site(il, "DamageWorker_AddInjury_NoDamageFactor", "ApplyDamageToPart",
               ("valuetype Verse.DamageInfo", "class Verse.Pawn", "class Verse.DamageWorker/DamageResult"),
               "call float32 Verse.ArmorUtility::GetPostArmorDamage(class Verse.Pawn, float32, float32, "
               "class Verse.BodyPartRecord, class Verse.DamageDef&, bool&, bool&)")


def check_sra():
    print(f"UFHI.Turrets {SRA} SHA-256 {sha256(SRA.read_bytes()).hexdigest()}", flush=True)
    il = subprocess.check_output(["ilspycmd", "--disable-updatecheck", "--ilcode", SRA], text=True)
    try:
        check_calls(il)
    except ValueError as error:
        raise SystemExit(str(error)) from error


if __name__ == "__main__":
    check_sra()
