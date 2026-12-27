using System;
using System.IO;
using CombatExtended;
using Verse;

// Compiled only into the matrix probe. No legacy map fixtures run in this mode.
public sealed class MatrixMap : MapComponent
{
    static bool started;

    public MatrixMap(Map map) : base(map) { }

    public override void MapComponentUpdate()
    {
        if (started || Environment.GetEnvironmentVariable("UFHI_MATRIX_ROWS") == null || map != Find.CurrentMap || !GenCommandLine.CommandLineArgPassed("quicktest"))
            return;
        started = true;
        try
        {
            string path = Environment.GetEnvironmentVariable("UFHI_MATRIX_ROWS");
            if (path != "/matrix.tsv") throw new InvalidDataException("Missing isolated matrix input");
            var rows = File.ReadAllLines(path);
            if (rows.Length == 0 || Array.Exists(rows, line => line.Split('\t').Length != 8))
                throw new InvalidDataException("Invalid matrix rows");
            LoadAudit.Record();
            bool patched = ModsConfig.IsActive("rimdev.ufhi.ce17");
            Log.Message($"QA matrix begin rows={rows.Length} patched={patched} ammo={Controller.settings.EnableAmmoSystem}");
            WeaponMatrixProbe.Run(map);
        }
        catch (Exception error)
        {
            Log.Error("QA failed matrix " + error);
        }
    }
}
