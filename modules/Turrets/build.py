"""Compile only the turret bridge against the local 1.7 reference assemblies."""
import os
from pathlib import Path
import subprocess

here = Path(__file__).resolve().parent
root = here.parents[1]
workshop = Path.home() / ".local/share/Steam/steamapps/workshop/content/294100"
sdks = subprocess.check_output(["dotnet", "--list-sdks"], text=True).splitlines()
version, location = next(line.split(" [") for line in sdks if line.startswith("10."))
compiler = Path(location.rstrip("]")) / version / "Roslyn/bincore/csc.dll"
references = [
    root / "game" / (name + ".dll")
    for name in (
        "System.Private.CoreLib", "System.Runtime", "System.Collections", "System.Linq",
        "System.Reflection.Emit", "System.Reflection.Emit.ILGeneration", "System.Reflection.Primitives",
        "mscorlib", "netstandard", "Assembly-CSharp", "UnityStubs",
        "Waylith.UnityCompat", "Waylith", "Brutal.Core.Maths",
    )
] + [
    root / "upstream/CombatExtended/Assemblies/CombatExtended.dll",
    root / "upstream/UFHI/1.7/Assemblies/KT_Weapon_Adjustment.dll",
    workshop / "2009463077/1.7/Assemblies/0Harmony.dll",
    workshop / "3565275325/1.7/Assemblies/SRALib.dll",
]
output = root / "mod/Assemblies/UFHI.Turrets.dll"
output.parent.mkdir(exist_ok=True)
temporary = here / output.name
subprocess.run([
    "dotnet", str(compiler), "-nologo", "-noconfig", "-nostdlib+", "-target:library",
    "-deterministic+", "-optimize+", "-out:" + str(temporary),
    *("-r:" + str(path) for path in references),
    *(str(path) for path in sorted(here.glob("*.cs"))),
], check=True, cwd=here, env={**os.environ, "DOTNET_CLI_TELEMETRY_OPTOUT": "1"})
temporary.replace(output)
