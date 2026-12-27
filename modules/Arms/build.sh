#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
workshop=${RIMWORLD_WORKSHOP:-"$HOME/.local/share/Steam/steamapps/workshop/content/294100"}
sdk=$(dotnet --list-sdks | awk '/^10\./ {path=$2; gsub(/[][]/, "", path); print path "/" $1}' | sort -V | tail -1)
test -f "$sdk/Roslyn/bincore/csc.dll"
refs=()
for file in game/{System.Private.CoreLib,System.Runtime,System.Collections,mscorlib,netstandard}.dll \
    game/{System.Reflection.Emit.ILGeneration,System.Reflection.Primitives,System.Reflection.Emit.Lightweight}.dll \
    game/{Assembly-CSharp,UnityStubs,Waylith.UnityCompat}.dll \
    upstream/CombatExtended/Assemblies/CombatExtended.dll \
    upstream/UFHI/1.7/Assemblies/KT_Weapon_Adjustment.dll \
    upstream/UFHI/1.7/Assemblies/TurbojetBackpack.dll \
    "$workshop/2009463077/1.7/Assemblies/0Harmony.dll" \
    "$workshop/3565275325/1.7/Assemblies/SRALib.dll"; do
    refs+=("-reference:$file")
done
stage=$(mktemp -d modules/Arms/.build.XXXXXXXX)
trap 'rm -rf "$stage"' EXIT
dotnet "$sdk/Roslyn/bincore/csc.dll" -noconfig -nostdlib+ -nologo -target:library \
    -optimize+ -deterministic+ -warnaserror+ -out:"$stage/UFHI.Arms.dll" "${refs[@]}" \
    modules/Arms/Ammo.cs modules/Arms/Armor.cs modules/Arms/Settings.cs modules/Arms/Impacts.cs \
    modules/Arms/PointDefense.cs
mkdir -p mod/Assemblies
mv "$stage/UFHI.Arms.dll" mod/Assemblies/UFHI.Arms.dll
