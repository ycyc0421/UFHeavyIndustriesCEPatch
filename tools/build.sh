#!/usr/bin/env bash
# NativeArms by default. Full builds delegate to the serial module dispatcher.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ ${1:-} == --all ]]; then
    [[ $# == 1 ]] || { echo "Usage: $0 --all" >&2; exit 2; }
    exec python3 -B tools/integrate.py build --full-mod
fi
workshop="$HOME/.local/share/Steam/steamapps/workshop/content/294100"
sdk=$(dotnet --list-sdks | awk '/^10\./ {gsub(/[][]/,"",$2); path=$2"/"$1} END {print path}')
[[ -f "$sdk/Roslyn/bincore/csc.dll" ]] || { echo '.NET SDK 10 required' >&2; exit 2; }
stage=$(mktemp -d .smoke.build.XXXXXXXX)
trap 'rm -rf -- "$stage"' EXIT
refs=(-r:game/{System.Private.CoreLib,System.Runtime,System.Collections,System.Linq,mscorlib,netstandard,Assembly-CSharp,UnityStubs}.dll
      -r:game/{System.Reflection.Emit.ILGeneration,System.Reflection.Emit.Lightweight,System.Reflection.Primitives}.dll
      -r:"$workshop/2009463077/1.7/Assemblies/0Harmony.dll"
      -r:"$workshop/3565275325/1.7/Assemblies/SRALib.dll"
      -r:upstream/UFHI/1.7/Assemblies/KT_Weapon_Adjustment.dll
      -r:upstream/CombatExtended/Assemblies/CombatExtended.dll)
compile() {
    dotnet "$sdk/Roslyn/bincore/csc.dll" -nologo -noconfig -nostdlib -target:library \
        -deterministic+ -optimize+ -warnaserror+ "${refs[@]}" "$@"
}
case ${1:-} in
    --probe)
        compile -out:"$stage/Check.dll" -r:game/System.Text.RegularExpressions.dll \
            tools/Probe.cs tools/MapProbe.cs tools/FamilyProbe.cs
        if [[ $# == 2 ]]; then
            install -m 644 "$stage/Check.dll" "$2/Check.dll"
        fi
        echo 'Native arms probe compiled'
        exit 0 ;;
    "") ;;
    *) echo "Usage: $0 [--probe [temporary-assemblies-directory] | --all]" >&2; exit 2 ;;
esac

dll=mod/Assemblies/UFHICE.NativeArms.dll
mkdir -p "$stage/mod/Assemblies"
compile -out:"$stage/$dll" -r:upstream/UFHI/1.7/Assemblies/ElectromagneticCannon.dll \
    Source/NativeArms/NativeArms.cs Source/NativeArms/Penetration.cs Source/NativeArms/Impacts.cs
python3 -B tools/native_arms.py "$stage"
python3 -B tools/check_lasers.py "$stage"
for file in "$dll" mod/Defs/UFHICE_NativeAmmo.xml mod/Patches/UFHICE_NativeArms.xml; do
    mkdir -p "$(dirname "$file")"
    mv -f "$stage/$file" "$file"
done
sha256sum "$dll"
