using System;
using System.Linq;
using HarmonyLib;
using Verse;

// Deferred so Gear, Shields and Turrets have run their startup constructors.
internal static class LoadAudit
{
    internal static void Record()
    {
        try
        {
            Log.Message("QA packages " + string.Join(",", LoadedModManager.RunningModsListForReading
                .Select(m => m.PackageId.ToLowerInvariant())));
            var engine = typeof(Harmony).Assembly;
            Log.Message($"QA engine {engine.GetName().Name} version={engine.GetName().Version} mvid={engine.ManifestModule.ModuleVersionId}");
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var id = assembly.GetName();
                if (id.Name.StartsWith("UFHI.") || id.Name.StartsWith("UFHICE.") || assembly == typeof(LoadAudit).Assembly)
                    Log.Message($"QA dll {id.Name} version={id.Version} mvid={assembly.ManifestModule.ModuleVersionId}");
            }
            int count = 0;
            foreach (var method in Harmony.GetAllPatchedMethods().ToArray())
            {
                var info = Harmony.GetPatchInfo(method);
                if (info == null) continue;
                void RecordHook(Patch patch, string kind)
                {
                    if (!patch.owner.StartsWith("rimdev.ufhi.ce17.")) return;
                    var hook = patch.PatchMethod;
                    string original = method.DeclaringType?.FullName + "." + method.Name;
                    string signature = string.Join(",", method.GetParameters().Select(p => p.ParameterType.FullName));
                    Log.Message($"QA hook {patch.owner} {hook.Module.Assembly.GetName().Name} {kind} {original} via={hook.DeclaringType?.FullName}.{hook.Name} args=({signature})");
                    count++;
                }
                foreach (var patch in info.Prefixes) RecordHook(patch, "prefix");
                foreach (var patch in info.Postfixes) RecordHook(patch, "postfix");
                foreach (var patch in info.Transpilers) RecordHook(patch, "transpiler");
                foreach (var patch in info.Finalizers) RecordHook(patch, "finalizer");
            }
            Log.Message($"QA runtime complete hooks={count}");
        }
        catch (Exception ex)
        {
            Log.Error("QA failed runtime " + ex);
        }
    }
}
