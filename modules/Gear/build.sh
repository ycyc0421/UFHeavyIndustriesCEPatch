#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."

if [[ $# -gt 1 || ( $# -eq 1 && $1 != --check ) ]]; then
    echo "Usage: bash modules/Gear/build.sh [--check]" >&2
    exit 2
fi

compiler=${GEAR_CSC:-/usr/share/dotnet/sdk/10.0.116/Roslyn/bincore/csc.dll}
workshop=${RIMWORLD_WORKSHOP:-"$HOME/.local/share/Steam/steamapps/workshop/content/294100"}
sra=${GEAR_SRA:-"$workshop/3565275325/1.7/Assemblies/SRALib.dll"}
harmony=${GEAR_HARMONY:-"$workshop/2009463077/1.7/Assemblies/0Harmony.dll"}
stage=$(mktemp -d modules/Gear/.build.XXXXXXXX)
trap 'rm -rf "$stage"' EXIT
dotnet "$compiler" -nologo -noconfig -nostdlib -target:library -optimize+ -deterministic+ \
    -reference:game/System.Private.CoreLib.dll -reference:game/System.Runtime.dll \
    -reference:game/System.Reflection.Emit.ILGeneration.dll -reference:game/System.Reflection.Primitives.dll \
    -reference:game/System.Collections.dll -reference:game/UnityStubs.dll -reference:game/Waylith.UnityCompat.dll \
    -reference:game/mscorlib.dll -reference:game/netstandard.dll -reference:game/Assembly-CSharp.dll \
    -reference:upstream/UFHI/1.7/Assemblies/TurbojetBackpack.dll -reference:"$harmony" \
    -reference:upstream/CombatExtended/Assemblies/CombatExtended.dll -reference:"$sra" \
    -warnaserror+ -out:"$stage/UFHI.Gear.dll" \
    modules/Gear/Verb_MeleeAreaCE.cs modules/Gear/JetToolDamage.cs modules/Gear/ShieldParry.cs \
    modules/Gear/CompFrameMelee.cs modules/Gear/AreaArmor.cs modules/Gear/DragoonSweep.cs
if [[ ${1:-} == --check ]]; then
    sha256sum "$stage/UFHI.Gear.dll"
    exit 0
fi

mkdir -p mod/Assemblies
mv "$stage/UFHI.Gear.dll" mod/Assemblies/UFHI.Gear.dll
