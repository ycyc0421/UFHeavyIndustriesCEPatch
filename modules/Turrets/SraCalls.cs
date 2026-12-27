using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace UFHI.Turrets;

internal static class SraCalls
{
    // Validate the entire input before changing any shared instructions or labels.
    internal static CodeInstruction RequireSingle(List<CodeInstruction> code, MethodBase original,
        Type owner, string name, params Type[] parameters)
    {
        var method = AccessTools.DeclaredMethod(owner, name, parameters);
        string context = $"[UFHI.Turrets] {original.DeclaringType.FullName}.{original.Name} " +
            $"({original.Module.Name}, MVID {original.Module.ModuleVersionId})";
        if (method == null || !method.IsStatic)
            throw new MissingMethodException($"{context} cannot resolve static {owner.FullName}.{name}" +
                $"({string.Join(", ", Array.ConvertAll(parameters, p => p.Name))})");

        var calls = code.FindAll(instruction => instruction.opcode == OpCodes.Call && instruction.Calls(method));
        if (calls.Count != 1)
            throw new InvalidOperationException($"{context} expected exactly 1 call to " +
                $"{owner.FullName}.{name} in the incoming IL, found {calls.Count}");
        return calls[0];
    }
}
